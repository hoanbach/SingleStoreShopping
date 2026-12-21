using System.Text;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using Supermarket.Core.Interfaces;

namespace Supermarket.Infrastructure.Mqtt;

/// <summary>
/// Publisher MQTT 5.0 (QoS 1, Retain = false, CleanStart = true, SessionExpiry = 0) gửi nguyên JSON envelope từ Outbox.
/// Tự động kết nối lại khi broker gián đoạn và chỉ hoàn tất khi nhận PUBACK hợp lệ.
/// </summary>
public sealed class MqttNetOrderPublisher : IMqttOrderPublisher, IDisposable, IAsyncDisposable
{
    private readonly MqttPublisherOptions _options;
    private readonly MqttClientFactory _clientFactory = new();
    private IMqttClient _client;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public MqttNetOrderPublisher(MqttPublisherOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _client = _clientFactory.CreateMqttClient();
    }

    public async Task PublishAsync(string topic, string payloadJson, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(topic))
            throw new ArgumentException("MQTT topic không được rỗng.", nameof(topic));
        if (string.IsNullOrWhiteSpace(payloadJson))
            throw new ArgumentException("MQTT payload JSON không được rỗng.", nameof(payloadJson));
        if (!_options.Enabled)
            throw new InvalidOperationException("MQTT Publisher chưa được cấu hình Host.");

        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);

            // Gửi nguyên chuỗi JSON envelope từ Outbox, không serialize thêm lần thứ hai.
            var message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(Encoding.UTF8.GetBytes(payloadJson))
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .WithRetainFlag(false)
                .Build();

            using var publishCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            publishCts.CancelAfter(_options.PublishTimeout);

            var result = await _client.PublishAsync(message, publishCts.Token).ConfigureAwait(false);
            // Trong MQTT 5.0, Success (0x00) và NoMatchingSubscribers (0x10) đều xác nhận broker đã nhận PUBACK QoS 1.
            if (result.ReasonCode is not (MqttClientPublishReasonCode.Success or MqttClientPublishReasonCode.NoMatchingSubscribers))
            {
                throw new InvalidOperationException(
                    $"MQTT broker từ chối publish QoS 1 (ReasonCode={result.ReasonCode}).");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_client.IsConnected)
            {
                await _client.DisconnectAsync(
                    new MqttClientDisconnectOptionsBuilder().Build(),
                    cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client.IsConnected)
            return;

        // Tạo client mới khi reconnect để tránh trạng thái "connect/disconnect is pending" của MQTTnet sau khi broker ngắt đột ngột.
        var previousClient = _client;
        _client = _clientFactory.CreateMqttClient();
        try { previousClient.Dispose(); } catch { }

        var clientId = $"{_options.ClientIdPrefix}-{Guid.NewGuid():N}";
        if (clientId.Length > 64)
            clientId = clientId[..64];

        var builder = new MqttClientOptionsBuilder()
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .WithTcpServer(_options.Host!, _options.Port)
            .WithClientId(clientId)
            .WithCleanSession(true)
            .WithSessionExpiryInterval(0)
            .WithTimeout(_options.ConnectTimeout);

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            builder.WithCredentials(_options.Username, _options.Password);
        }

        if (_options.UseTls)
        {
            builder.WithTlsOptions(tls =>
            {
                tls.UseTls(true);
                if (_options.AllowUntrustedServerCertificate)
                {
                    tls.WithCertificateValidationHandler(_ => true);
                }
            });
        }

        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connectCts.CancelAfter(_options.ConnectTimeout);

        var connectResult = await _client.ConnectAsync(builder.Build(), connectCts.Token).ConfigureAwait(false);
        if (connectResult.ResultCode != MqttClientConnectResultCode.Success)
        {
            throw new InvalidOperationException(
                $"Kết nối MQTT broker thất bại (ResultCode={connectResult.ResultCode}).");
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            if (_client.IsConnected)
            {
                Task.Run(async () =>
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), cts.Token)
                        .ConfigureAwait(false);
                }).GetAwaiter().GetResult();
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng khi giải phóng tài nguyên.
        }
        finally
        {
            _client.Dispose();
            _gate.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            if (_client.IsConnected)
            {
                await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), cts.Token)
                    .ConfigureAwait(false);
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng khi giải phóng tài nguyên.
        }
        finally
        {
            _client.Dispose();
            _gate.Dispose();
        }
    }
}
