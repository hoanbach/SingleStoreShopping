using Supermarket.Core.DTOs;

namespace Supermarket.Core.Interfaces;

/// <summary>
/// Hợp đồng truy cập bảng hạ tầng dbo.OutboxMessages cho cơ chế claim/publish/retry/dead-letter.
/// </summary>
public interface IOutboxRepository
{
    /// <summary>
    /// Claim nguyên tử một lô bản ghi đến hạn (Processing hết lease và Pending đến hạn) thỏa thứ tự aggregate.
    /// Khi utcNow là null, SQL Server dùng SYSUTCDATETIME() để tránh lệch đồng hồ giữa nhiều ứng dụng.
    /// </summary>
    Task<IReadOnlyList<OutboxMessageDto>> ClaimBatchAsync(
        int batchSize,
        TimeSpan leaseDuration,
        DateTime? utcNow = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Đánh dấu Published khi bản ghi đang Processing và khớp LockToken.
    /// Khi publishedAtUtc là null, SQL Server dùng SYSUTCDATETIME().
    /// </summary>
    Task<bool> MarkPublishedAsync(
        long outboxMessageId,
        Guid lockToken,
        DateTime? publishedAtUtc = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Chuyển bản ghi về Pending với thời điểm thử lại tiếp theo khi đang Processing và khớp LockToken.
    /// </summary>
    Task<bool> ScheduleRetryAsync(
        long outboxMessageId,
        Guid lockToken,
        DateTime nextAttemptAtUtc,
        string lastError,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Chuyển bản ghi sang DeadLetter (lỗi permanent) khi đang Processing và khớp LockToken.
    /// </summary>
    Task<bool> MarkDeadLetterAsync(
        long outboxMessageId,
        Guid lockToken,
        string lastError,
        CancellationToken cancellationToken = default);
}
