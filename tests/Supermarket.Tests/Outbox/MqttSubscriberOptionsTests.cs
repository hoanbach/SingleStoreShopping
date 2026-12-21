using Supermarket.Infrastructure.Mqtt;

namespace Supermarket.Tests.Outbox;

public sealed class MqttSubscriberOptionsTests
{
    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void FromEnvironmentUsesDedicatedSubscriberCredentialsWithoutPublisherFallback()
    {
        var disabled = MqttSubscriberOptions.FromEnvironment(_ => null);
        Xunit.Assert.False(disabled.Enabled);
        Xunit.Assert.Equal("development", disabled.Environment);
        Xunit.Assert.Equal(1883, disabled.Port);
        Xunit.Assert.Null(disabled.Username);
        Xunit.Assert.Null(disabled.Password);

        // Có Publisher credentials nhưng thiếu Subscriber credentials -> tuyệt đối không fallback sang Publisher.
        var publisherOnlyEnv = new Dictionary<string, string?>
        {
            [MqttSubscriberOptions.HostVar] = "broker.local",
            [MqttPublisherOptions.UsernameVar] = "pub-user",
            [MqttPublisherOptions.PasswordVar] = "pub-pass"
        };
        var noFallback = MqttSubscriberOptions.FromEnvironment(k => publisherOnlyEnv.GetValueOrDefault(k));
        Xunit.Assert.True(noFallback.Enabled);
        Xunit.Assert.Null(noFallback.Username);
        Xunit.Assert.Null(noFallback.Password);

        // Có Subscriber credentials riêng -> đọc đúng credential riêng.
        var subEnv = new Dictionary<string, string?>
        {
            [MqttSubscriberOptions.EnvironmentVar] = "staging",
            [MqttSubscriberOptions.HostVar] = "broker.local",
            [MqttSubscriberOptions.UseTlsVar] = "true",
            [MqttSubscriberOptions.UsernameVar] = "sub-admin",
            [MqttSubscriberOptions.PasswordVar] = "sub-secret"
        };
        var enabled = MqttSubscriberOptions.FromEnvironment(k => subEnv.GetValueOrDefault(k));
        Xunit.Assert.Equal("staging", enabled.Environment);
        Xunit.Assert.Equal(8883, enabled.Port);
        Xunit.Assert.True(enabled.UseTls);
        Xunit.Assert.Equal("sub-admin", enabled.Username);
        Xunit.Assert.Equal("sub-secret", enabled.Password);
    }

    [Xunit.Fact]
    [Xunit.Trait("Category", "Unit")]
    public void ValidateRejectsInvalidOptions()
    {
        Xunit.Assert.Throws<ArgumentException>(() =>
            new MqttSubscriberOptions { Host = "localhost", Password = "only-password" }.Validate());
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MqttSubscriberOptions { Host = "localhost", Port = 0 }.Validate());
        Xunit.Assert.Throws<ArgumentException>(() =>
            new MqttSubscriberOptions { Host = "localhost", Environment = "BAD_ENV" }.Validate());
        Xunit.Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MqttSubscriberOptions { Host = "localhost", ReconnectBaseDelay = TimeSpan.FromSeconds(10), ReconnectMaxDelay = TimeSpan.FromSeconds(5) }.Validate());
    }
}
