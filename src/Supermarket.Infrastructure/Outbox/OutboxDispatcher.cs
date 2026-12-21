using System.Text.Json;
using Supermarket.Core.DTOs;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Mqtt;

namespace Supermarket.Infrastructure.Outbox;

/// <summary>
/// Vòng lặp nền claim bản ghi từ dbo.OutboxMessages, publish lên MQTT (QoS 1) và cập nhật trạng thái theo LockToken.
/// Không bao giờ chặn UI thread và không làm ảnh hưởng giao dịch SQL nghiệp vụ đã commit.
/// </summary>
public sealed class OutboxDispatcher : IOutboxDispatcher, IDisposable, IAsyncDisposable
{
    private readonly IOutboxRepository _repository;
    private readonly IMqttOrderPublisher _publisher;
    private readonly OutboxRetryPolicy _retryPolicy;
    private readonly MqttPublisherOptions _mqttOptions;
    private readonly OutboxDispatcherOptions _options;
    private readonly Func<DateTime> _utcNow;
    private readonly object _lifecycleGate = new();
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private bool _disposed;

    public bool IsRunning
    {
        get
        {
            lock (_lifecycleGate)
            {
                return _loopTask is { IsCompleted: false };
            }
        }
    }

    public OutboxDispatcher(
        IOutboxRepository repository,
        IMqttOrderPublisher publisher,
        OutboxRetryPolicy retryPolicy,
        MqttPublisherOptions mqttOptions,
        OutboxDispatcherOptions options,
        Func<DateTime>? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(retryPolicy);
        ArgumentNullException.ThrowIfNull(mqttOptions);
        ArgumentNullException.ThrowIfNull(options);
        mqttOptions.Validate();
        options.Validate();

        _repository = repository;
        _publisher = publisher;
        _retryPolicy = retryPolicy;
        _mqttOptions = mqttOptions;
        _options = options;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public void Start()
    {
        lock (_lifecycleGate)
        {
            if (_disposed || !_mqttOptions.Enabled || _loopTask is { IsCompleted: false })
                return;

            _loopCts = new CancellationTokenSource();
            var token = _loopCts.Token;
            _loopTask = Task.Run(() => RunLoopAsync(token), CancellationToken.None);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleGate)
        {
            cts = _loopCts;
            loopTask = _loopTask;
            _loopCts = null;
            _loopTask = null;
        }

        if (cts is not null)
        {
            try { await cts.CancelAsync().ConfigureAwait(false); } catch { }
        }

        if (loopTask is not null)
        {
            try
            {
                await loopTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Hủy vòng lặp là trạng thái dừng mong đợi.
            }
        }

        cts?.Dispose();

        try
        {
            await _publisher.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Không để lỗi ngắt kết nối MQTT làm treo quá trình đóng ứng dụng.
        }
    }

    public async Task<int> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_mqttOptions.Enabled)
            return 0;

        var batch = await _repository
            .ClaimBatchAsync(_options.BatchSize, _options.LeaseDuration, utcNow: null, cancellationToken)
            .ConfigureAwait(false);
        if (batch.Count == 0)
            return 0;

        var publishedCount = 0;
        for (var i = 0; i < batch.Count; i++)
        {
            var message = batch[i];
            if (message.LockToken is not Guid lockToken || lockToken == Guid.Empty)
                continue;

            // Kiểm tra hợp lệ dữ liệu trước khi gửi; lỗi dữ liệu là permanent -> DeadLetter.
            if (!TryValidateMessage(message, out var validationError))
            {
                await SafeMarkDeadLetterAsync(message.OutboxMessageId, lockToken, validationError!, cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            try
            {
                await _publisher.PublishAsync(message.Topic, message.Payload, cancellationToken).ConfigureAwait(false);
                // Chỉ đánh dấu Published sau khi broker xác nhận QoS 1 (PUBACK) thành công.
                var marked = await _repository
                    .MarkPublishedAsync(message.OutboxMessageId, lockToken, publishedAtUtc: null, cancellationToken)
                    .ConfigureAwait(false);
                if (marked)
                    publishedCount++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Giải phóng an toàn các bản ghi còn lại trong batch để không bị kẹt lease khi dừng ứng dụng.
                await ReleaseRemainingBatchAsync(batch, i, "Dispatcher stopped before publish completed.")
                    .ConfigureAwait(false);
                throw;
            }
            catch (Exception ex)
            {
                // Lỗi tạm thời (broker offline/disconnect/timeout): schedule retry theo exponential backoff, không tự DeadLetter.
                var nextAttemptAtUtc = _retryPolicy.ComputeNextAttemptAtUtc(_utcNow(), Math.Max(1, message.AttemptCount));
                var errorMessage = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : $"{ex.GetType().Name}: {ex.Message}";
                await SafeScheduleRetryAsync(message.OutboxMessageId, lockToken, nextAttemptAtUtc, errorMessage)
                    .ConfigureAwait(false);

                // Giải phóng các bản ghi còn lại trong batch ngay khi publisher gặp sự cố kết nối.
                await ReleaseRemainingBatchAsync(batch, i + 1, $"Deferred after broker failure: {ex.GetType().Name}")
                    .ConfigureAwait(false);
                break;
            }
        }

        return publishedCount;
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.PollInterval);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var processed = await RunOnceAsync(cancellationToken).ConfigureAwait(false);
                // Nếu vừa xử lý đủ một lô đầy, tiếp tục ngay thay vì đợi hết PollInterval.
                if (processed >= _options.BatchSize && !cancellationToken.IsCancellationRequested)
                    continue;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // Lỗi SQL/MQTT tạm thời không được phép làm sập luồng nền hoặc UI WPF.
                try { await Task.Delay(_options.ErrorBackoff, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                continue;
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private bool TryValidateMessage(OutboxMessageDto message, out string? error)
    {
        if (!OrderEventTopics.IsAllowedAdminTopic(message.Topic, _mqttOptions.Environment))
        {
            error = $"Topic '{message.Topic}' không khớp environment '{_mqttOptions.Environment}' hoặc ngoài danh sách Admin cho phép.";
            return false;
        }

        try
        {
            var envelope = OutboxJsonSerializer.Deserialize(message.Payload);
            if (envelope.EventId != message.EventId)
            {
                error = "EventId trong payload JSON không khớp với cột EventId của OutboxMessages.";
                return false;
            }
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            error = $"Payload Outbox không hợp lệ (permanent): {ex.Message}";
            return false;
        }
    }

    private async Task ReleaseRemainingBatchAsync(IReadOnlyList<OutboxMessageDto> batch, int startIndex, string reason)
    {
        var retryAtUtc = _utcNow().Add(_options.ErrorBackoff);
        for (var j = startIndex; j < batch.Count; j++)
        {
            var remaining = batch[j];
            if (remaining.LockToken is Guid token && token != Guid.Empty)
            {
                await SafeScheduleRetryAsync(remaining.OutboxMessageId, token, retryAtUtc, reason).ConfigureAwait(false);
            }
        }
    }

    private async Task SafeScheduleRetryAsync(long id, Guid lockToken, DateTime nextAttemptAtUtc, string error)
    {
        try
        {
            await _repository.ScheduleRetryAsync(id, lockToken, nextAttemptAtUtc, error, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch
        {
            // Nếu SQL lỗi lúc trả lease, lease sẽ tự hết hạn theo LockedUntilUtc.
        }
    }

    private async Task SafeMarkDeadLetterAsync(long id, Guid lockToken, string error, CancellationToken ct)
    {
        try
        {
            await _repository.MarkDeadLetterAsync(id, lockToken, error, ct).ConfigureAwait(false);
        }
        catch
        {
            // Giữ ổn định vòng lặp nếu SQL tạm gián đoạn.
        }
    }

    public void Dispose()
    {
        lock (_lifecycleGate)
        {
            if (_disposed) return;
            _disposed = true;
        }

        // Chạy StopAsync trên thread pool để tránh deadlock nếu Dispose được gọi từ WPF Dispatcher thread.
        try
        {
            Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await StopAsync(timeout.Token).ConfigureAwait(false);
            }).GetAwaiter().GetResult();
        }
        catch
        {
            // Bảo đảm Dispose luôn hoàn tất an toàn.
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_lifecycleGate)
        {
            if (_disposed) return;
            _disposed = true;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await StopAsync(timeout.Token).ConfigureAwait(false);
    }
}
