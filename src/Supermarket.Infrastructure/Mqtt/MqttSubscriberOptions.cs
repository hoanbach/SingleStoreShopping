using Supermarket.Core.Events;

namespace Supermarket.Infrastructure.Mqtt;

/// <summary>
/// Cấu hình MQTT Subscriber riêng cho Admin (tách biệt credential với Publisher, không fallback sang Publisher).
/// </summary>
public sealed record MqttSubscriberOptions
{
    public const string EnvironmentVar = "SUPERMARKET_MQTT_ENVIRONMENT";
    public const string HostVar = "SUPERMARKET_MQTT_HOST";
    public const string PortVar = "SUPERMARKET_MQTT_PORT";
    public const string UsernameVar = "SUPERMARKET_MQTT_SUBSCRIBER_USERNAME";
    public const string PasswordVar = "SUPERMARKET_MQTT_SUBSCRIBER_PASSWORD";
    public const string UseTlsVar = "SUPERMARKET_MQTT_USE_TLS";
    public const string AllowUntrustedCertVar = "SUPERMARKET_MQTT_ALLOW_UNTRUSTED_CERT";

    public string Environment { get; init; } = "development";
    public string? Host { get; init; }
    public int Port { get; init; } = 1883;
    public string? Username { get; init; }
    public string? Password { get; init; }
    public bool UseTls { get; init; }
    public bool AllowUntrustedServerCertificate { get; init; }
    public string ClientIdPrefix { get; init; } = "singlestore-admin-sub";
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan ReconnectBaseDelay { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan ReconnectMaxDelay { get; init; } = TimeSpan.FromSeconds(30);
    public double ReconnectJitterRatio { get; init; } = 0.2d;

    /// <summary>
    /// Khi thiếu Host, subscriber ở trạng thái Disabled/Standby, không làm ảnh hưởng ứng dụng.
    /// </summary>
    public bool Enabled => !string.IsNullOrWhiteSpace(Host);

    public void Validate()
    {
        OrderEventTopics.ValidateEnvironment(Environment);
        if (Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(Port), "MQTT Port phải nằm trong khoảng 1..65535.");
        if (string.IsNullOrWhiteSpace(ClientIdPrefix))
            throw new ArgumentException("ClientIdPrefix không được rỗng.", nameof(ClientIdPrefix));
        if (ConnectTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ConnectTimeout), "ConnectTimeout phải lớn hơn 0.");
        if (ReconnectBaseDelay <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ReconnectBaseDelay), "ReconnectBaseDelay phải lớn hơn 0.");
        if (ReconnectMaxDelay < ReconnectBaseDelay)
            throw new ArgumentOutOfRangeException(nameof(ReconnectMaxDelay), "ReconnectMaxDelay phải >= ReconnectBaseDelay.");
        if (double.IsNaN(ReconnectJitterRatio) || ReconnectJitterRatio < 0d || ReconnectJitterRatio > 1d)
            throw new ArgumentOutOfRangeException(nameof(ReconnectJitterRatio), "ReconnectJitterRatio phải nằm trong [0, 1].");
        if (!string.IsNullOrEmpty(Password) && string.IsNullOrWhiteSpace(Username))
            throw new ArgumentException("Có cấu hình mật khẩu Subscriber MQTT nhưng thiếu Username.", nameof(Username));
    }

    public static MqttSubscriberOptions FromEnvironment(Func<string, string?>? getEnv = null)
    {
        getEnv ??= System.Environment.GetEnvironmentVariable;
        var rawEnv = getEnv(EnvironmentVar);
        var env = string.IsNullOrWhiteSpace(rawEnv) ? "development" : rawEnv.Trim();

        var host = getEnv(HostVar)?.Trim();
        var useTls = ParseBool(getEnv(UseTlsVar), defaultValue: false);
        var allowUntrusted = ParseBool(getEnv(AllowUntrustedCertVar), defaultValue: false);
        var defaultPort = useTls ? 8883 : 1883;
        var rawPort = getEnv(PortVar)?.Trim();
        var port = string.IsNullOrEmpty(rawPort)
            ? defaultPort
            : int.TryParse(rawPort, out var parsed)
                ? parsed
                : throw new ArgumentException($"Giá trị {PortVar} không phải số nguyên hợp lệ.");

        // Chỉ đọc SUPERMARKET_MQTT_SUBSCRIBER_USERNAME/PASSWORD; tuyệt đối không fallback sang Publisher.
        var options = new MqttSubscriberOptions
        {
            Environment = env,
            Host = string.IsNullOrWhiteSpace(host) ? null : host,
            Port = port,
            Username = getEnv(UsernameVar)?.Trim(),
            Password = getEnv(PasswordVar),
            UseTls = useTls,
            AllowUntrustedServerCertificate = allowUntrusted
        };
        options.Validate();
        return options;
    }

    private static bool ParseBool(string? value, bool defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value))
            return defaultValue;
        return bool.TryParse(value.Trim(), out var parsed)
            ? parsed
            : throw new ArgumentException($"Giá trị boolean '{value}' không hợp lệ.");
    }
}
