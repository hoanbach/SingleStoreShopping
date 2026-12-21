using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using MQTTnet.Server;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Infrastructure.Mqtt;

namespace Supermarket.Tests.Outbox;

/// <summary>
/// Kiểm thử M11.4.1 cho MqttNetAdminOrderSubscriber (validation unit + in-process MQTTnet.Server).
/// </summary>
public sealed class MqttNetAdminOrderSubscriberTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void TryAcceptMessageValidatesTopicJsonSchemaVersionAndDeduplicatesEventId()
    {
        var options = new MqttSubscriberOptions { Environment = "staging", Host = "127.0.0.1" };
        using var subscriber = new MqttNetAdminOrderSubscriber(options);

        var createdTopic = OrderEventTopics.BuildOrderCreatedTopic("staging");
        var wrongEnvTopic = OrderEventTopics.BuildOrderCreatedTopic("development");
        var validEnvelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(10, nameof(OrderStatus.Pending), 50000m, 2, SampleUtc));
        var validJson = OutboxJsonSerializer.Serialize(validEnvelope);

        // Sai topic/environment -> bỏ qua.
        Xunit.Assert.False(subscriber.TryAcceptMessage(wrongEnvTopic, validJson, out _));
        // JSON hỏng -> bỏ qua.
        Xunit.Assert.False(subscriber.TryAcceptMessage(createdTopic, "{invalid", out _));
        // SchemaVersion không hỗ trợ (2) -> bỏ qua.
        var badVersionJson = validJson.Replace("\"schemaVersion\":1", "\"schemaVersion\":2");
        Xunit.Assert.False(subscriber.TryAcceptMessage(createdTopic, badVersionJson, out _));

        // Hợp lệ lần 1 -> chấp nhận; lần 2 trùng EventId -> bỏ qua.
        Xunit.Assert.True(subscriber.TryAcceptMessage(createdTopic, validJson, out var parsed));
        Xunit.Assert.Equal(validEnvelope.EventId, parsed!.EventId);
        Xunit.Assert.False(subscriber.TryAcceptMessage(createdTopic, validJson, out _));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void StartIsNoOpWhenMqttHostIsNotConfigured()
    {
        using var subscriber = new MqttNetAdminOrderSubscriber(new MqttSubscriberOptions { Host = null });
        subscriber.Start();
        Xunit.Assert.False(subscriber.IsRunning);
        Xunit.Assert.False(subscriber.IsConnected);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ConnectsMqtt5SubscribesTwoAdminTopicsReceivesEventsAndFiltersInvalidOrDuplicateAsync()
    {
        var port = GetFreeTcpPort();
        var subscribedTopics = new ConcurrentBag<(string Topic, MqttQualityOfServiceLevel Qos)>();
        var protocolVersions = new ConcurrentBag<MqttProtocolVersion>();
        var twoSubscribed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var broker = await StartBrokerAsync(port, "sub-admin", "sub-secret", subscribedTopics, protocolVersions, () =>
        {
            if (subscribedTopics.Count >= 2) twoSubscribed.TrySetResult();
        });

        var options = new MqttSubscriberOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            Username = "sub-admin",
            Password = "sub-secret",
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(500)
        };
        await using var subscriber = new MqttNetAdminOrderSubscriber(options);

        var received = new ConcurrentQueue<IntegrationEventEnvelope>();
        var twoEventsReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriber.EventReceived += env =>
        {
            received.Enqueue(env);
            if (received.Count >= 2) twoEventsReceived.TrySetResult();
        };

        subscriber.Start();
        await twoSubscribed.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        // Xác minh kết nối MQTT 5.0 và subscribe đúng 2 topic Admin với QoS 1.
        Xunit.Assert.Contains(MqttProtocolVersion.V500, protocolVersions);
        var topics = subscribedTopics.ToArray();
        Xunit.Assert.Equal(2, topics.Length);
        Xunit.Assert.All(topics, t => Xunit.Assert.Equal(MqttQualityOfServiceLevel.AtLeastOnce, t.Qos));
        Xunit.Assert.Contains(topics, t => t.Topic == OrderEventTopics.BuildOrderCreatedTopic("development"));
        Xunit.Assert.Contains(topics, t => t.Topic == OrderEventTopics.BuildOrderStatusChangedTopic("development"));

        var createdEnv = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(301, nameof(OrderStatus.Pending), 90000m, 3, SampleUtc));
        var statusEnv = IntegrationEventEnvelope.CreateOrderStatusChanged(
            new OrderStatusChangedEvent(301, nameof(OrderStatus.Pending), nameof(OrderStatus.Confirmed), SampleUtc.AddSeconds(1)));
        var createdJson = OutboxJsonSerializer.Serialize(createdEnv);
        var statusJson = OutboxJsonSerializer.Serialize(statusEnv);
        var createdTopic = OrderEventTopics.BuildOrderCreatedTopic("development");
        var statusTopic = OrderEventTopics.BuildOrderStatusChangedTopic("development");

        // Gửi: (1) JSON hỏng, (2) SchemaVersion=99, (3) OrderCreated hợp lệ, (4) OrderCreated trùng EventId, (5) OrderStatusChanged hợp lệ.
        await InjectPublishAsync(broker, createdTopic, "{corrupt-json");
        await InjectPublishAsync(broker, createdTopic, createdJson.Replace("\"schemaVersion\":1", "\"schemaVersion\":99"));
        await InjectPublishAsync(broker, createdTopic, createdJson);
        await InjectPublishAsync(broker, createdTopic, createdJson);
        await InjectPublishAsync(broker, statusTopic, statusJson);

        await twoEventsReceived.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);

        var items = received.ToArray();
        Xunit.Assert.Equal(2, items.Length);
        Xunit.Assert.Equal(createdEnv.EventId, items[0].EventId);
        Xunit.Assert.Equal(statusEnv.EventId, items[1].EventId);

        await subscriber.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.False(subscriber.IsRunning);
        Xunit.Assert.False(subscriber.IsConnected);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RejectsWrongCredentialsWithoutCrashingAsync()
    {
        var port = GetFreeTcpPort();
        var rejected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var broker = await StartBrokerAsync(port, "sub-admin", "right-pass", new(), new(), null, () => rejected.TrySetResult());

        var options = new MqttSubscriberOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            Username = "sub-admin",
            Password = "wrong-pass",
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(200)
        };
        await using var subscriber = new MqttNetAdminOrderSubscriber(options);

        subscriber.Start();
        await rejected.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.False(subscriber.IsConnected);
        await subscriber.StopAsync(Xunit.TestContext.Current.CancellationToken);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ReconnectsResubscribesAndRaisesReconnectedAfterBrokerRestartAsync()
    {
        var port = GetFreeTcpPort();
        var subCount1 = new ConcurrentBag<(string, MqttQualityOfServiceLevel)>();
        var firstSubReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker1 = await StartBrokerAsync(port, null, null, subCount1, new(), () =>
        {
            if (subCount1.Count >= 2) firstSubReady.TrySetResult();
        });

        var options = new MqttSubscriberOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(250),
            ReconnectJitterRatio = 0d
        };
        await using var subscriber = new MqttNetAdminOrderSubscriber(options);

        var reconnectedSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var postReconnectEvent = new TaskCompletionSource<IntegrationEventEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriber.Reconnected += () => reconnectedSignal.TrySetResult();
        subscriber.EventReceived += env => postReconnectEvent.TrySetResult(env);

        subscriber.Start();
        await firstSubReady.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        // Dừng broker1 -> subscriber mất kết nối.
        await broker1.StopAsync();
        broker1.Dispose();

        // Khởi động lại broker2 trên cùng port -> subscriber phải tự reconnect, re-subscribe và phát Reconnected.
        var subCount2 = new ConcurrentBag<(string, MqttQualityOfServiceLevel)>();
        using var broker2 = await StartBrokerAsync(port, null, null, subCount2, new(), null);

        await reconnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(2, subCount2.Count);

        var afterRestartEnv = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(404, nameof(OrderStatus.Pending), 33000m, 1, SampleUtc));
        await InjectPublishAsync(broker2, OrderEventTopics.BuildOrderCreatedTopic("development"), OutboxJsonSerializer.Serialize(afterRestartEnv));

        var received = await postReconnectEvent.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(afterRestartEnv.EventId, received.EventId);

        await subscriber.StopAsync(Xunit.TestContext.Current.CancellationToken);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RapidStopFollowedByStartDoesNotDisconnectNewSessionClientAsync()
    {
        var port = GetFreeTcpPort();
        var subCount = new ConcurrentBag<(string, MqttQualityOfServiceLevel)>();
        var firstSubReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondSubReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var broker = await StartBrokerAsync(port, null, null, subCount, new(), () =>
        {
            if (subCount.Count >= 2) firstSubReady.TrySetResult();
            if (subCount.Count >= 4) secondSubReady.TrySetResult();
        });

        var options = new MqttSubscriberOptions
        {
            Environment = "development",
            Host = "127.0.0.1",
            Port = port,
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(250)
        };
        await using var subscriber = new MqttNetAdminOrderSubscriber(options);

        var receivedAfterRelogin = new TaskCompletionSource<IntegrationEventEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriber.EventReceived += env => receivedAfterRelogin.TrySetResult(env);

        // Phiên 1 kết nối thành công.
        subscriber.Start();
        await firstSubReady.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        // Logout -> Login lại ngay lập tức (StopAsync chạy song song với Start của phiên mới).
        var stopTask = subscriber.StopAsync(Xunit.TestContext.Current.CancellationToken);
        subscriber.Start();
        await stopTask;
        await secondSubReady.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        // Phiên mới vẫn giữ kết nối ổn định (không bị StopAsync phiên cũ ngắt nhầm) và nhận được event.
        Xunit.Assert.True(subscriber.IsConnected);
        var env = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent(505, nameof(OrderStatus.Pending), 45000m, 2, SampleUtc));
        await InjectPublishAsync(broker, OrderEventTopics.BuildOrderCreatedTopic("development"), OutboxJsonSerializer.Serialize(env));

        var received = await receivedAfterRelogin.Task.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(env.EventId, received.EventId);
        await subscriber.StopAsync(Xunit.TestContext.Current.CancellationToken);
    }

    private static Task InjectPublishAsync(MqttServer broker, string topic, string payload)
    {
        var msg = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        return broker.InjectApplicationMessage(new InjectedMqttApplicationMessage(msg) { SenderClientId = "test-publisher" });
    }

    private static async Task<MqttServer> StartBrokerAsync(
        int port,
        string? requiredUsername,
        string? requiredPassword,
        ConcurrentBag<(string Topic, MqttQualityOfServiceLevel Qos)> subscribedTopics,
        ConcurrentBag<MqttProtocolVersion> protocolVersions,
        Action? onSubscribed,
        Action? onRejected = null)
    {
        var serverOptions = new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointPort(port)
            .Build();

        var server = new MqttServerFactory().CreateMqttServer(serverOptions);
        server.ValidatingConnectionAsync += args =>
        {
            protocolVersions.Add(args.ProtocolVersion);
            if (!string.IsNullOrEmpty(requiredUsername) &&
                (args.UserName != requiredUsername || args.Password != requiredPassword))
            {
                args.ReasonCode = MqttConnectReasonCode.BadUserNameOrPassword;
                onRejected?.Invoke();
            }
            return Task.CompletedTask;
        };
        server.ClientSubscribedTopicAsync += args =>
        {
            subscribedTopics.Add((args.TopicFilter.Topic, args.TopicFilter.QualityOfServiceLevel));
            onSubscribed?.Invoke();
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
