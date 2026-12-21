using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Events;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Mqtt;
using Supermarket.Infrastructure.Outbox;

namespace Supermarket.Tests.Outbox;

public sealed class OutboxDispatcherTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void MqttPublisherOptionsReadsEnvironmentAndValidatesConstraints()
    {
        var disabled = MqttPublisherOptions.FromEnvironment(_ => null);
        Xunit.Assert.False(disabled.Enabled);
        Xunit.Assert.Equal("development", disabled.Environment);
        Xunit.Assert.Equal(1883, disabled.Port);

        var env = new Dictionary<string, string?>
        {
            [MqttPublisherOptions.EnvironmentVar] = "staging",
            [MqttPublisherOptions.HostVar] = "broker.local",
            [MqttPublisherOptions.UseTlsVar] = "true",
            [MqttPublisherOptions.UsernameVar] = "pub-user",
            [MqttPublisherOptions.PasswordVar] = "pub-pass"
        };
        var enabled = MqttPublisherOptions.FromEnvironment(k => env.GetValueOrDefault(k));
        Xunit.Assert.True(enabled.Enabled);
        Xunit.Assert.Equal("staging", enabled.Environment);
        Xunit.Assert.Equal("broker.local", enabled.Host);
        Xunit.Assert.Equal(8883, enabled.Port);
        Xunit.Assert.True(enabled.UseTls);
        Xunit.Assert.Equal("pub-user", enabled.Username);

        Xunit.Assert.Throws<ArgumentException>(() =>
            new MqttPublisherOptions { Host = "localhost", Password = "secret" }.Validate());
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MqttPublisherOptions { Host = "localhost", Port = 70000 }.Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new MqttPublisherOptions { Host = "localhost", Environment = "INVALID" }.Validate());
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RunOncePublishesClaimedMessageAsIsAndMarksPublishedWithExactLockToken()
    {
        var lockToken = Guid.NewGuid();
        var msg = CreateValidMessage(101, lockToken, attemptCount: 1);
        var repo = new FakeOutboxRepository([msg]);
        var pub = new FakeMqttOrderPublisher();
        var dispatcher = CreateDispatcher(repo, pub);

        var published = await dispatcher.RunOnceAsync(Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(1, published);
        var sent = Xunit.Assert.Single(pub.Published);
        Xunit.Assert.Equal(msg.Topic, sent.Topic);
        Xunit.Assert.Equal(msg.Payload, sent.Payload);
        Xunit.Assert.Equal([(101L, lockToken)], repo.PublishedMarks);
        Xunit.Assert.Empty(repo.RetryMarks);
        Xunit.Assert.Empty(repo.DeadLetterMarks);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RunOnceDoesNotPublishWhenNoMessagesAreClaimed()
    {
        var repo = new FakeOutboxRepository([]);
        var pub = new FakeMqttOrderPublisher();
        var dispatcher = CreateDispatcher(repo, pub);

        var published = await dispatcher.RunOnceAsync(Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(0, published);
        Xunit.Assert.Empty(pub.Published);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RunOnceSchedulesRetryOnBrokerFailureAndReleasesRemainingBatch()
    {
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var m1 = CreateValidMessage(1, t1, attemptCount: 2);
        var m2 = CreateValidMessage(2, t2, attemptCount: 1);
        var repo = new FakeOutboxRepository([m1, m2]);
        var pub = new FakeMqttOrderPublisher { FailureToThrow = new TimeoutException("Broker offline") };
        var dispatcher = CreateDispatcher(repo, pub);

        var published = await dispatcher.RunOnceAsync(Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(0, published);
        Xunit.Assert.Empty(repo.PublishedMarks);
        Xunit.Assert.Empty(repo.DeadLetterMarks);
        // Cả message gặp lỗi lẫn message còn lại trong batch đều được trả về Pending (ScheduleRetry).
        Xunit.Assert.Equal(2, repo.RetryMarks.Count);
        Xunit.Assert.Equal(1L, repo.RetryMarks[0].Id);
        Xunit.Assert.Equal(t1, repo.RetryMarks[0].LockToken);
        Xunit.Assert.True(repo.RetryMarks[0].NextAttemptAtUtc > SampleUtc);
        Xunit.Assert.Equal(2L, repo.RetryMarks[1].Id);
        Xunit.Assert.Equal(t2, repo.RetryMarks[1].LockToken);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RunOnceMarksDeadLetterOnCorruptPayloadOrUnauthorizedTopicWithoutPublishing()
    {
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var badPayload = CreateValidMessage(10, t1, attemptCount: 1) with { Payload = "{corrupt" };
        var badTopic = CreateValidMessage(11, t2, attemptCount: 1) with { Topic = "singlestore/development/v1/customer/1/orders" };
        var repo = new FakeOutboxRepository([badPayload, badTopic]);
        var pub = new FakeMqttOrderPublisher();
        var dispatcher = CreateDispatcher(repo, pub);

        var published = await dispatcher.RunOnceAsync(Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(0, published);
        Xunit.Assert.Empty(pub.Published);
        Xunit.Assert.Equal(2, repo.DeadLetterMarks.Count);
        Xunit.Assert.Equal(10L, repo.DeadLetterMarks[0].Id);
        Xunit.Assert.Equal(11L, repo.DeadLetterMarks[1].Id);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task RunOnceHandlesStaleLockTokenGracefullyWithoutThrowing()
    {
        var msg = CreateValidMessage(50, Guid.NewGuid(), attemptCount: 1);
        var repo = new FakeOutboxRepository([msg]) { MarkPublishedResult = false };
        var pub = new FakeMqttOrderPublisher();
        var dispatcher = CreateDispatcher(repo, pub);

        var published = await dispatcher.RunOnceAsync(Xunit.TestContext.Current.CancellationToken);

        Xunit.Assert.Equal(0, published);
        Xunit.Assert.Single(pub.Published);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task StartAndStopManageBackgroundLoopAndDisconnectCleanly()
    {
        var repo = new FakeOutboxRepository([]);
        var pub = new FakeMqttOrderPublisher();
        var dispatcher = CreateDispatcher(repo, pub);

        dispatcher.Start();
        Xunit.Assert.True(dispatcher.IsRunning);
        // Gọi Start lần 2 phải idempotent.
        dispatcher.Start();

        await dispatcher.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.False(dispatcher.IsRunning);
        Xunit.Assert.True(pub.Disconnected);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void StartIsNoOpWhenMqttHostIsNotConfigured()
    {
        var repo = new FakeOutboxRepository([]);
        var pub = new FakeMqttOrderPublisher();
        var disabledOptions = new MqttPublisherOptions { Environment = "development", Host = null };
        var dispatcher = new OutboxDispatcher(repo, pub, new OutboxRetryPolicy(), disabledOptions, new OutboxDispatcherOptions(), () => SampleUtc);

        dispatcher.Start();
        Xunit.Assert.False(dispatcher.IsRunning);
    }

    private static OutboxDispatcher CreateDispatcher(FakeOutboxRepository repo, FakeMqttOrderPublisher pub) =>
        new(
            repo,
            pub,
            new OutboxRetryPolicy(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30), jitterRatio: 0d),
            new MqttPublisherOptions { Environment = "development", Host = "localhost" },
            new OutboxDispatcherOptions { BatchSize = 10, PollInterval = TimeSpan.FromMilliseconds(50), LeaseDuration = TimeSpan.FromSeconds(30), ErrorBackoff = TimeSpan.FromSeconds(1) },
            () => SampleUtc);

    private static OutboxMessageDto CreateValidMessage(long id, Guid lockToken, int attemptCount)
    {
        var envelope = IntegrationEventEnvelope.CreateOrderCreated(
            new OrderCreatedEvent((int)id, nameof(OrderStatus.Pending), 50000m, 2, SampleUtc));
        var json = OutboxJsonSerializer.Serialize(envelope);
        return new OutboxMessageDto(
            id,
            envelope.EventId,
            envelope.EventType,
            envelope.SchemaVersion,
            envelope.AggregateType,
            envelope.AggregateId,
            OrderEventTopics.BuildOrderCreatedTopic("development"),
            json,
            OutboxMessageStatus.Processing,
            SampleUtc,
            SampleUtc,
            null,
            attemptCount,
            SampleUtc,
            lockToken,
            SampleUtc.AddSeconds(30),
            null);
    }

    private sealed class FakeMqttOrderPublisher : IMqttOrderPublisher
    {
        public List<(string Topic, string Payload)> Published { get; } = [];
        public Exception? FailureToThrow { get; init; }
        public bool Disconnected { get; private set; }

        public Task PublishAsync(string topic, string payloadJson, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FailureToThrow is not null)
                throw FailureToThrow;
            Published.Add((topic, payloadJson));
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            Disconnected = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeOutboxRepository(IReadOnlyList<OutboxMessageDto> batch) : IOutboxRepository
    {
        public bool MarkPublishedResult { get; init; } = true;
        public List<(long Id, Guid LockToken)> PublishedMarks { get; } = [];
        public List<(long Id, Guid LockToken, DateTime NextAttemptAtUtc, string Error)> RetryMarks { get; } = [];
        public List<(long Id, Guid LockToken, string Error)> DeadLetterMarks { get; } = [];

        public Task<IReadOnlyList<OutboxMessageDto>> ClaimBatchAsync(int batchSize, TimeSpan leaseDuration, DateTime? utcNow = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(batch);

        public Task<bool> MarkPublishedAsync(long outboxMessageId, Guid lockToken, DateTime? publishedAtUtc = null, CancellationToken cancellationToken = default)
        {
            PublishedMarks.Add((outboxMessageId, lockToken));
            return Task.FromResult(MarkPublishedResult);
        }

        public Task<bool> ScheduleRetryAsync(long outboxMessageId, Guid lockToken, DateTime nextAttemptAtUtc, string lastError, CancellationToken cancellationToken = default)
        {
            RetryMarks.Add((outboxMessageId, lockToken, nextAttemptAtUtc, lastError));
            return Task.FromResult(true);
        }

        public Task<bool> MarkDeadLetterAsync(long outboxMessageId, Guid lockToken, string lastError, CancellationToken cancellationToken = default)
        {
            DeadLetterMarks.Add((outboxMessageId, lockToken, lastError));
            return Task.FromResult(true);
        }
    }
}
