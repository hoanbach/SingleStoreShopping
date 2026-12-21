using System.Text;
using System.Text.Json;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;

namespace Supermarket.Infrastructure.Mqtt;

/// <summary>
/// Admin MQTT 5.0 Subscriber độc lập với Publisher M11.3: subscribe đúng 2 topic Admin (QoS 1),
/// validate envelope, deduplicate EventId trong RAM và tự động reconnect có exponential backoff + jitter.
/// </summary>
public sealed class MqttNetAdminOrderSubscriber : IAdminOrderEventSubscriber, IDisposable, IAsyncDisposable
{
    private readonly MqttSubscriberOptions _options;
    private readonly EventIdDeduplicator _deduplicator;
    private readonly OutboxRetryPolicy _reconnectPolicy;
    private readonly MqttClientFactory _clientFactory = new();
    private readonly object _lifecycleGate = new();
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private IMqttClient? _activeClient;
    private int _disposed;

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

    public bool IsConnected
    {
        get
        {
            lock (_lifecycleGate)
            {
                return _activeClient is { IsConnected: true };
            }
        }
    }

    public event Action<IntegrationEventEnvelope>? EventReceived;
    public event Action? Reconnected;

    public MqttNetAdminOrderSubscriber(MqttSubscriberOptions options, EventIdDeduplicator? deduplicator = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _deduplicator = deduplicator ?? new EventIdDeduplicator();
        _reconnectPolicy = new OutboxRetryPolicy(
            options.ReconnectBaseDelay,
            options.ReconnectMaxDelay,
            options.ReconnectJitterRatio);
    }

    public void Start()
    {
        lock (_lifecycleGate)
        {
            if (Volatile.Read(ref _disposed) != 0 || !_options.Enabled || _loopTask is { IsCompleted: false })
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
    }

    /// <summary>
    /// Kiểm tra và phân tích một message MQTT thô (tách riêng để hỗ trợ unit test không cần broker).
    /// </summary>
    internal bool TryAcceptMessage(string? topic, string? payloadJson, out IntegrationEventEnvelope? envelope)
    {
        envelope = null;
        if (!OrderEventTopics.IsAllowedAdminTopic(topic, _options.Environment))
            return false;
        if (string.IsNullOrWhiteSpace(payloadJson))
            return false;

        try
        {
            var parsed = OutboxJsonSerializer.Deserialize(payloadJson);
            if (!_deduplicator.TryMarkSeen(parsed.EventId))
                return false;

            envelope = parsed;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // Bỏ qua JSON sai, SchemaVersion không hỗ trợ hoặc payload không hợp lệ mà không làm sập subscriber.
            return false;
        }
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        var hasConnectedOnce = false;
        var attempt = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            IMqttClient? client = null;
            try
            {
                client = _clientFactory.CreateMqttClient();
                var disconnectedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                client.ApplicationMessageReceivedAsync += args =>
                {
                    HandleIncomingMessage(args);
                    return Task.CompletedTask;
                };
                client.DisconnectedAsync += _ =>
                {
                    disconnectedSignal.TrySetResult();
                    return Task.CompletedTask;
                };

                SetActiveClient(client);

                var clientId = $"{_options.ClientIdPrefix}-{Guid.NewGuid():N}";
                if (clientId.Length > 64)
                    clientId = clientId[..64];

                var connectBuilder = new MqttClientOptionsBuilder()
                    .WithProtocolVersion(MqttProtocolVersion.V500)
                    .WithTcpServer(_options.Host!, _options.Port)
                    .WithClientId(clientId)
                    .WithCleanSession(true)
                    .WithSessionExpiryInterval(0)
                    .WithTimeout(_options.ConnectTimeout);

                if (!string.IsNullOrWhiteSpace(_options.Username))
                {
                    connectBuilder.WithCredentials(_options.Username, _options.Password);
                }

                if (_options.UseTls)
                {
                    connectBuilder.WithTlsOptions(tls =>
                    {
                        tls.UseTls(true);
                        if (_options.AllowUntrustedServerCertificate)
                        {
                            tls.WithCertificateValidationHandler(_ => true);
                        }
                    });
                }

                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    connectCts.CancelAfter(_options.ConnectTimeout);
                    var connectResult = await client.ConnectAsync(connectBuilder.Build(), connectCts.Token).ConfigureAwait(false);
                    if (connectResult.ResultCode != MqttClientConnectResultCode.Success)
                        throw new InvalidOperationException($"Kết nối MQTT Subscriber thất bại (ResultCode={connectResult.ResultCode}).");
                }

                // Subscribe đúng hai topic Admin ở QoS 1 (AtLeastOnce), không dùng wildcard.
                var subscribeOptions = new MqttClientSubscribeOptionsBuilder()
                    .WithTopicFilter(f => f
                        .WithTopic(OrderEventTopics.BuildOrderCreatedTopic(_options.Environment))
                        .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce))
                    .WithTopicFilter(f => f
                        .WithTopic(OrderEventTopics.BuildOrderStatusChangedTopic(_options.Environment))
                        .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce))
                    .Build();

                using (var subCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    subCts.CancelAfter(_options.ConnectTimeout);
                    await client.SubscribeAsync(subscribeOptions, subCts.Token).ConfigureAwait(false);
                }

                attempt = 0;
                if (hasConnectedOnce)
                {
                    // Khi reconnect thành công, thông báo để Admin reload dữ liệu từ SQL.
                    SafeInvokeReconnected();
                }
                else
                {
                    hasConnectedOnce = true;
                }

                // Chờ cho đến khi broker ngắt kết nối hoặc subscriber được yêu cầu dừng.
                await disconnectedSignal.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // Broker offline / sai auth / lỗi mạng tạm thời: không crash ứng dụng, sẽ backoff và thử lại.
            }
            finally
            {
                if (client is not null)
                {
                    await DisposeClientSafeAsync(client).ConfigureAwait(false);
                    ClearActiveClientIfSame(client);
                }
            }

            if (cancellationToken.IsCancellationRequested)
                break;

            attempt++;
            var delay = _reconnectPolicy.ComputeDelay(attempt);
            try
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void HandleIncomingMessage(MqttApplicationMessageReceivedEventArgs args)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        try
        {
            var topic = args.ApplicationMessage.Topic;
            var payload = Encoding.UTF8.GetString(args.ApplicationMessage.Payload);
            if (!TryAcceptMessage(topic, payload, out var envelope) || envelope is null)
                return;

            var handler = EventReceived;
            if (handler is null)
                return;

            foreach (var subscriber in handler.GetInvocationList())
            {
                try
                {
                    ((Action<IntegrationEventEnvelope>)subscriber)(envelope);
                }
                catch
                {
                    // Lỗi ở consumer không được làm rớt kết nối MQTT Subscriber.
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi giải mã/chuyển đổi UTF-8 bất thường để giữ ổn định kết nối.
        }
    }

    private void SafeInvokeReconnected()
    {
        var handler = Reconnected;
        if (handler is null)
            return;

        foreach (var subscriber in handler.GetInvocationList())
        {
            try
            {
                ((Action)subscriber)();
            }
            catch
            {
                // Bỏ qua lỗi handler để không làm ngắt vòng reconnect.
            }
        }
    }

    private void SetActiveClient(IMqttClient client)
    {
        lock (_lifecycleGate)
        {
            _activeClient = client;
        }
    }

    private void ClearActiveClientIfSame(IMqttClient client)
    {
        lock (_lifecycleGate)
        {
            if (ReferenceEquals(_activeClient, client))
                _activeClient = null;
        }
    }

    private static async Task DisposeClientSafeAsync(IMqttClient client, CancellationToken cancellationToken = default)
    {
        try
        {
            if (client.IsConnected)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(2));
                await client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), cts.Token)
                    .ConfigureAwait(false);
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng khi ngắt kết nối.
        }
        finally
        {
            try { client.Dispose(); } catch { }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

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
            // Bảo đảm Dispose luôn hoàn tất an toàn cho ServiceProvider.Dispose().
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await StopAsync(timeout.Token).ConfigureAwait(false);
    }
}
