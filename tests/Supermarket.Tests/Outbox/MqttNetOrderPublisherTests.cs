using System.Net;
using System.Net.Sockets;
using System.Text;
using MQTTnet;
using MQTTnet.Protocol;
using MQTTnet.Server;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Infrastructure.Mqtt;

namespace Supermarket.Tests.Outbox;

/// <summary>
/// Kiểm thử M11.3.B cho MqttNetOrderPublisher bằng in-process MQTTnet.Server (MQTT 5.0, QoS 1, Retain = false).
/// </summary>
public sealed class MqttNetOrderPublisherTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 14, 0, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task PublishesExactJsonEnvelopeWithQos1RetainFalseAndValidCredentialsAsync()
    {
        var port = GetFreeTcpPort();
        var received = new List<InterceptingPublishEventArgs>();
        using var broker = await StartBrokerAsync(port, "pub-admin", "pub-secret", received);

        var options = new MqttPublisherOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            Username = "pub-admin",
            Password = "pub-secret"
        };
        await using var publisher = new MqttNetOrderPublisher(options);

        var envelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(123, nameof(OrderStatus.Pending), 85000m, 3, SampleUtc));
        var json = OutboxJsonSerializer.Serialize(envelope);
        var topic = OrderEventTopics.BuildOrderCreatedTopic("development");

        await publisher.PublishAsync(topic, json, Xunit.TestContext.Current.CancellationToken);

        var captured = Xunit.Assert.Single(received);
        Xunit.Assert.Equal(topic, captured.ApplicationMessage.Topic);
        Xunit.Assert.Equal(MqttQualityOfServiceLevel.AtLeastOnce, captured.ApplicationMessage.QualityOfServiceLevel);
        Xunit.Assert.False(captured.ApplicationMessage.Retain);
        var receivedJson = Encoding.UTF8.GetString(captured.ApplicationMessage.Payload);
        Xunit.Assert.Equal(json, receivedJson);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RejectsInvalidCredentialsWithoutPublishingAsync()
    {
        var port = GetFreeTcpPort();
        var received = new List<InterceptingPublishEventArgs>();
        using var broker = await StartBrokerAsync(port, "pub-admin", "correct-pass", received);

        var options = new MqttPublisherOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            Username = "pub-admin",
            Password = "wrong-pass"
        };
        await using var publisher = new MqttNetOrderPublisher(options);

        var envelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(124, nameof(OrderStatus.Pending), 10000m, 1, SampleUtc));
        var json = OutboxJsonSerializer.Serialize(envelope);
        var topic = OrderEventTopics.BuildOrderCreatedTopic("development");

        await Xunit.Assert.ThrowsAnyAsync<Exception>(() =>
            publisher.PublishAsync(topic, json, Xunit.TestContext.Current.CancellationToken));
        Xunit.Assert.Empty(received);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ReconnectsAutomaticallyAfterBrokerRestartAndRespectsCancellationAsync()
    {
        var port = GetFreeTcpPort();
        var received = new List<InterceptingPublishEventArgs>();
        var broker1 = await StartBrokerAsync(port, null, null, received);

        var options = new MqttPublisherOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            ConnectTimeout = TimeSpan.FromSeconds(2),
            PublishTimeout = TimeSpan.FromSeconds(2)
        };
        await using var publisher = new MqttNetOrderPublisher(options);

        var topic = OrderEventTopics.BuildOrderCreatedTopic("development");
        var json1 = OutboxJsonSerializer.Serialize(IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(201, nameof(OrderStatus.Pending), 15000m, 1, SampleUtc)));
        var json2 = OutboxJsonSerializer.Serialize(IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(202, nameof(OrderStatus.Pending), 25000m, 2, SampleUtc)));

        // Lần 1: thành công.
        await publisher.PublishAsync(topic, json1, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Single(received);

        // Ngắt broker -> publish thất bại tạm thời.
        await broker1.StopAsync();
        broker1.Dispose();
        await Xunit.Assert.ThrowsAnyAsync<Exception>(() =>
            publisher.PublishAsync(topic, json2, Xunit.TestContext.Current.CancellationToken));

        // Khởi động lại broker trên cùng port -> publisher tự reconnect và gửi thành công.
        using var broker2 = await StartBrokerAsync(port, null, null, received);
        await publisher.PublishAsync(topic, json2, Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(2, received.Count);

        // CancellationToken đã hủy phải ném OperationCanceledException ngay lập tức.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            publisher.PublishAsync(topic, json2, cts.Token));
    }

    private static async Task<MqttServer> StartBrokerAsync(
        int port,
        string? requiredUsername,
        string? requiredPassword,
        List<InterceptingPublishEventArgs> received)
    {
        var serverOptions = new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointPort(port)
            .Build();

        var server = new MqttServerFactory().CreateMqttServer(serverOptions);
        if (!string.IsNullOrEmpty(requiredUsername))
        {
            server.ValidatingConnectionAsync += args =>
            {
                if (args.UserName != requiredUsername || args.Password != requiredPassword)
                {
                    args.ReasonCode = MqttConnectReasonCode.BadUserNameOrPassword;
                }
                return Task.CompletedTask;
            };
        }

        server.InterceptingPublishAsync += args =>
        {
            lock (received)
            {
                received.Add(args);
            }
            return Task.CompletedTask;
        };

        await server.StartAsync();
        return server;
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
