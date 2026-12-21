using Supermarket.Core.Events;

namespace Supermarket.Infrastructure.Mqtt;

/// <summary>
/// Cấu hình kết nối MQTT Publisher đọc từ biến môi trường local (không hardcode credentials).
/// </summary>
public sealed record MqttPublisherOptions
{
    public const string EnvironmentVar = "SUPERMARKET_MQTT_ENVIRONMENT";
    public const string HostVar = "SUPERMARKET_MQTT_HOST";
    public const string PortVar = "SUPERMARKET_MQTT_PORT";
    public const string UsernameVar = "SUPERMARKET_MQTT_PUBLISHER_USERNAME";
    public const string PasswordVar = "SUPERMARKET_MQTT_PUBLISHER_PASSWORD";
    public const string UseTlsVar = "SUPERMARKET_MQTT_USE_TLS";
    public const string AllowUntrustedCertVar = "SUPERMARKET_MQTT_ALLOW_UNTRUSTED_CERT";

    public string Environment { get; init; } = "development";
    public string? Host { get; init; }
    public int Port { get; init; } = 1883;
    public string? Username { get; init; }
    public string? Password { get; init; }
    public bool UseTls { get; init; }
    public bool AllowUntrustedServerCertificate { get; init; }
    public string ClientIdPrefix { get; init; } = "singlestore-admin-pub";
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan PublishTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Chỉ bật dispatcher khi có cấu hình Host; khi thiếu Host ứng dụng vẫn hoạt động bình thường với SQL.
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
        if (PublishTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(PublishTimeout), "PublishTimeout phải lớn hơn 0.");
        if (!string.IsNullOrEmpty(Password) && string.IsNullOrWhiteSpace(Username))
            throw new ArgumentException("Có cấu hình mật khẩu MQTT nhưng thiếu Username.", nameof(Username));
    }

    public static MqttPublisherOptions FromEnvironment(Func<string, string?>? getEnv = null)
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

        var options = new MqttPublisherOptions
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
