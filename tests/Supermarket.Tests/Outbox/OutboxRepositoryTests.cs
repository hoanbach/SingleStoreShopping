using Microsoft.Extensions.DependencyInjection;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Mqtt;
using Supermarket.Infrastructure.Outbox;
using Supermarket.Infrastructure.Repositories;
using Supermarket.WPF;
using Supermarket.WPF.Navigation;
using Supermarket.WPF.ViewModels;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.Tests.Outbox;

public sealed class OutboxRepositoryTests
{
    private static readonly DateTime SampleUtc = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SampleLocal = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Local);

    private static OutboxRepository CreateUnreachableRepository() =>
        new(() => throw new InvalidOperationException("Unit test không được mở kết nối SQL."));

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ConstructorRejectsNullFactory()
    {
        Xunit.Assert.Throws<ArgumentNullException>(() => new OutboxRepository(null!));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task ClaimBatchValidatesArgumentsBeforeOpeningSql()
    {
        var repository = CreateUnreachableRepository();
        var ct = Xunit.TestContext.Current.CancellationToken;

        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.ClaimBatchAsync(0, TimeSpan.FromSeconds(30), SampleUtc, ct));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.ClaimBatchAsync(5, TimeSpan.Zero, SampleUtc, ct));
        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.ClaimBatchAsync(5, TimeSpan.FromDays(30), SampleUtc, ct));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ClaimBatchAsync(5, TimeSpan.FromSeconds(30), SampleLocal, ct));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task StateMutationsValidateIdentityLockTokenUtcAndErrorBeforeOpeningSql()
    {
        var repository = CreateUnreachableRepository();
        var token = Guid.NewGuid();
        var ct = Xunit.TestContext.Current.CancellationToken;

        await Xunit.Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.MarkPublishedAsync(0, token, SampleUtc, ct));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.MarkPublishedAsync(1, Guid.Empty, SampleUtc, ct));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.MarkPublishedAsync(1, token, SampleLocal, ct));

        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ScheduleRetryAsync(1, token, SampleLocal, "Broker timeout", ct));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ScheduleRetryAsync(1, token, SampleUtc, "   ", ct));

        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.MarkDeadLetterAsync(1, Guid.Empty, "Permanent error", ct));
        await Xunit.Assert.ThrowsAsync<ArgumentException>(() =>
            repository.MarkDeadLetterAsync(1, token, "", ct));
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void SanitizeErrorCapsLengthAndRedactsSecretsWhileKeepingDiagnostics()
    {
        var longError = new string('x', 2500);
        Xunit.Assert.Equal(OutboxRepository.MaxLastErrorLength, OutboxRepository.SanitizeError($"  {longError}  ").Length);

        var raw = "MQTT publish failed (ReasonCode=NotAuthorized) using mqtt://admin:SuperSecret123@broker.local:1883; " +
                  "Password=MyDbPass!; Pwd=AnotherPass; Token=abc.def.ghi; Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.sig";
        var sanitized = OutboxRepository.SanitizeError(raw);

        Xunit.Assert.Contains("MQTT publish failed (ReasonCode=NotAuthorized)", sanitized);
        Xunit.Assert.DoesNotContain("SuperSecret123", sanitized);
        Xunit.Assert.DoesNotContain("MyDbPass!", sanitized);
        Xunit.Assert.DoesNotContain("AnotherPass", sanitized);
        Xunit.Assert.DoesNotContain("abc.def.ghi", sanitized);
        Xunit.Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", sanitized);
        Xunit.Assert.Contains("[REDACTED]", sanitized);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void WpfCompositionRootRegistersOutboxServicesAndOrderRepositoryWithoutOpeningSql()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Xunit.Assert.NotNull(provider.GetRequiredService<OutboxSqlWriter>());
        Xunit.Assert.IsType<OutboxRepository>(provider.GetRequiredService<IOutboxRepository>());
        Xunit.Assert.IsType<OrderRepository>(provider.GetRequiredService<IOrderRepository>());
        Xunit.Assert.IsType<MqttNetOrderPublisher>(provider.GetRequiredService<IMqttOrderPublisher>());
        var dispatcher = provider.GetRequiredService<IOutboxDispatcher>();
        Xunit.Assert.IsType<OutboxDispatcher>(dispatcher);
        var subscriber = provider.GetRequiredService<IAdminOrderEventSubscriber>();
        Xunit.Assert.IsType<MqttNetAdminOrderSubscriber>(subscriber);
        // Ở màn hình Login chưa đăng nhập Admin, dispatcher và subscriber không được tự khởi chạy.
        Xunit.Assert.False(dispatcher.IsRunning);
        Xunit.Assert.False(subscriber.IsRunning);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public async Task AdminShellStartsOutboxDispatcherAndSubscriberOnEnterAndStopsOnLogoutAsync()
    {
        var services = new ServiceCollection();
        App.ConfigureServices(services);
        var spy = new SpyOutboxDispatcher();
        var subSpy = new SpyAdminOrderEventSubscriber();
        services.AddSingleton<IOutboxDispatcher>(spy);
        services.AddSingleton<IAdminOrderEventSubscriber>(subSpy);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        var session = provider.GetRequiredService<IUserSession>();
        var nav = provider.GetRequiredService<INavigationService>();
        using var mainVm = provider.GetRequiredService<MainViewModel>();

        // Tại Login chưa start.
        Xunit.Assert.Equal(0, spy.StartCount);
        Xunit.Assert.Equal(0, subSpy.StartCount);

        // Vào AdminShell -> Start được gọi đúng 1 lần cho cả Dispatcher và Subscriber.
        session.SetUser(new SessionUser(1, "admin01", "Admin", UserRole.Admin));
        nav.EnterSession();
        Xunit.Assert.IsType<AdminShellViewModel>(mainVm.CurrentViewModel);
        Xunit.Assert.Equal(1, spy.StartCount);
        Xunit.Assert.Equal(1, subSpy.StartCount);

        // Đăng xuất / quay về Login -> StopAsync được gọi sạch cho cả hai.
        session.Clear();
        nav.ResetToLogin();
        await spy.StoppedSignal.Task.WaitAsync(TimeSpan.FromSeconds(3), Xunit.TestContext.Current.CancellationToken);
        await subSpy.StoppedSignal.Task.WaitAsync(TimeSpan.FromSeconds(3), Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(1, spy.StopCount);
        Xunit.Assert.Equal(1, subSpy.StopCount);
    }

    private sealed class SpyAdminOrderEventSubscriber : IAdminOrderEventSubscriber
    {
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public bool IsRunning => StartCount > StopCount;
        public bool IsConnected => false;
        public event Action<Supermarket.Core.Events.IntegrationEventEnvelope>? EventReceived { add { } remove { } }
        public event Action? Reconnected { add { } remove { } }
        public TaskCompletionSource StoppedSignal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Start() => StartCount++;

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            StoppedSignal.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class SpyOutboxDispatcher : IOutboxDispatcher
    {
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public bool IsRunning => StartCount > StopCount;
        public TaskCompletionSource StoppedSignal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Start() => StartCount++;

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            StoppedSignal.TrySetResult();
            return Task.CompletedTask;
        }

        public Task<int> RunOnceAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
