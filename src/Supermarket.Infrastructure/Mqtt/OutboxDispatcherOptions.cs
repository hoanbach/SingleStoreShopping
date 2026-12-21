namespace Supermarket.Infrastructure.Mqtt;

/// <summary>
/// Cấu hình chu kỳ poll, kích thước lô và thời hạn lease của OutboxDispatcher.
/// </summary>
public sealed record OutboxDispatcherOptions
{
    public int BatchSize { get; init; } = 20;
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan ErrorBackoff { get; init; } = TimeSpan.FromSeconds(5);

    public void Validate()
    {
        if (BatchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(BatchSize), "BatchSize phải lớn hơn 0.");
        if (PollInterval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(PollInterval), "PollInterval phải lớn hơn 0.");
        if (LeaseDuration <= TimeSpan.Zero || LeaseDuration.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(LeaseDuration), "LeaseDuration không hợp lệ.");
        if (ErrorBackoff <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ErrorBackoff), "ErrorBackoff phải lớn hơn 0.");
    }
}
