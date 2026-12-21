using Supermarket.Core.Enums;

namespace Supermarket.Core.Events;

/// <summary>
/// Chính sách tính delay retry theo exponential backoff có jitter và giới hạn trễ tối đa.
/// Không tự đặt ngưỡng MaxAttempts chuyển DeadLetter khi chưa có phê duyệt chính sách riêng.
/// </summary>
public sealed class OutboxRetryPolicy
{
    public TimeSpan BaseDelay { get; }
    public TimeSpan MaxDelay { get; }
    public double JitterRatio { get; }

    public OutboxRetryPolicy(TimeSpan? baseDelay = null, TimeSpan? maxDelay = null, double jitterRatio = 0.2d)
    {
        BaseDelay = baseDelay ?? TimeSpan.FromSeconds(2);
        MaxDelay = maxDelay ?? TimeSpan.FromMinutes(5);
        JitterRatio = jitterRatio;

        if (BaseDelay <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(baseDelay), "BaseDelay phải lớn hơn 0.");
        if (MaxDelay < BaseDelay)
            throw new ArgumentOutOfRangeException(nameof(maxDelay), "MaxDelay phải lớn hơn hoặc bằng BaseDelay.");
        if (double.IsNaN(JitterRatio) || JitterRatio < 0d || JitterRatio > 1d)
            throw new ArgumentOutOfRangeException(nameof(jitterRatio), "JitterRatio phải nằm trong đoạn [0, 1].");
    }

    public TimeSpan ComputeDelay(int attemptCount, Func<double>? randomUnitDouble = null)
    {
        if (attemptCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(attemptCount), "AttemptCount phải lớn hơn 0.");

        // Giới hạn số mũ để tránh tràn số double khi attemptCount lớn.
        var exponent = Math.Min(attemptCount - 1, 30);
        var rawMs = BaseDelay.TotalMilliseconds * Math.Pow(2d, exponent);
        var cappedMs = Math.Min(rawMs, MaxDelay.TotalMilliseconds);

        if (JitterRatio == 0d)
            return TimeSpan.FromMilliseconds(cappedMs);

        var sample = (randomUnitDouble ?? Random.Shared.NextDouble)();
        if (double.IsNaN(sample) || sample < 0d || sample > 1d)
            throw new ArgumentOutOfRangeException(nameof(randomUnitDouble), "Giá trị ngẫu nhiên jitter phải nằm trong [0, 1].");

        // Jitter đối xứng trong [-JitterRatio, +JitterRatio], vẫn bị chặn bởi MaxDelay và > 0.
        var multiplier = 1d + ((sample * 2d) - 1d) * JitterRatio;
        var jitteredMs = Math.Clamp(cappedMs * multiplier, BaseDelay.TotalMilliseconds * (1d - JitterRatio), MaxDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(Math.Max(1d, jitteredMs));
    }

    public DateTime ComputeNextAttemptAtUtc(DateTime utcNow, int attemptCount, Func<double>? randomUnitDouble = null)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Thời điểm tính retry phải ở múi giờ UTC.", nameof(utcNow));

        return utcNow.Add(ComputeDelay(attemptCount, randomUnitDouble));
    }

    /// <summary>
    /// Kiểm tra hợp lệ chuyển trạng thái Outbox theo máy trạng thái M11.
    /// </summary>
    public static bool CanTransition(OutboxMessageStatus current, OutboxMessageStatus next) => (current, next) switch
    {
        (OutboxMessageStatus.Pending, OutboxMessageStatus.Processing) => true,
        // Cho phép claim lại một bản ghi Processing khi lease đã hết hạn.
        (OutboxMessageStatus.Processing, OutboxMessageStatus.Processing) => true,
        (OutboxMessageStatus.Processing, OutboxMessageStatus.Published) => true,
        (OutboxMessageStatus.Processing, OutboxMessageStatus.Pending) => true,
        (OutboxMessageStatus.Processing, OutboxMessageStatus.DeadLetter) => true,
        _ => false
    };
}
