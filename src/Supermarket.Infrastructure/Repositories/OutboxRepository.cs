using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Supermarket.Core.DTOs;
using Supermarket.Core.Enums;
using Supermarket.Core.Interfaces;
using Supermarket.Infrastructure.Data;

namespace Supermarket.Infrastructure.Repositories;

/// <summary>
/// Quản lý claim batch, lease, publish, retry và dead-letter trên bảng hạ tầng dbo.OutboxMessages.
/// </summary>
public sealed partial class OutboxRepository : IOutboxRepository
{
    public const int MaxLastErrorLength = 2000;

    // Ưu tiên claim lại các bản ghi Processing đã hết lease theo đúng thứ tự key của IX_OutboxMessages_DispatchExpiredLease.
    // Tách bước chọn ID vào @Ids (chỉ đọc covering filtered index) rồi UPDATE theo INNER LOOP JOIN + FORCESEEK
    // để loại bỏ hoàn toàn Sort/Halloween Protection trước TOP và tránh khóa quá nhiều dòng khi nhiều dispatcher chạy song song.
    private const string ClaimExpiredLeaseSql = """
        DECLARE @EffectiveUtcNow DATETIME2(3) = COALESCE(@UtcNow, CAST(SYSUTCDATETIME() AS DATETIME2(3)));
        DECLARE @LockedUntilUtc DATETIME2(3) = DATEADD(MILLISECOND, @LeaseMs, @EffectiveUtcNow);
        DECLARE @Ids TABLE (OutboxMessageId BIGINT NOT NULL PRIMARY KEY);

        INSERT INTO @Ids (OutboxMessageId)
        SELECT TOP (@BatchSize) o.OutboxMessageId
        FROM dbo.OutboxMessages AS o WITH (INDEX(IX_OutboxMessages_DispatchExpiredLease), FORCESEEK, UPDLOCK, READPAST, ROWLOCK)
        WHERE o.Status = N'Processing'
          AND o.LockedUntilUtc <= @EffectiveUtcNow
          AND NOT EXISTS
          (
              -- Không gắn READPAST vào prev để tuyệt đối không bỏ qua sự kiện trước đang bị khóa.
              SELECT 1
              FROM dbo.OutboxMessages AS prev WITH (READCOMMITTEDLOCK)
              WHERE prev.AggregateType = o.AggregateType
                AND prev.AggregateId = o.AggregateId
                AND prev.OutboxMessageId < o.OutboxMessageId
                AND prev.Status <> N'Published'
          )
        ORDER BY o.LockedUntilUtc ASC, o.OutboxMessageId ASC;

        UPDATE o
        SET
            Status = N'Processing',
            AttemptCount = AttemptCount + 1,
            LockToken = NEWID(),
            LockedUntilUtc = @LockedUntilUtc
        OUTPUT
            INSERTED.OutboxMessageId,
            INSERTED.EventId,
            INSERTED.EventType,
            INSERTED.SchemaVersion,
            INSERTED.AggregateType,
            INSERTED.AggregateId,
            INSERTED.Topic,
            INSERTED.Payload,
            INSERTED.Status,
            INSERTED.OccurredAtUtc,
            INSERTED.CreatedAtUtc,
            INSERTED.PublishedAtUtc,
            INSERTED.AttemptCount,
            INSERTED.NextAttemptAtUtc,
            INSERTED.LockToken,
            INSERTED.LockedUntilUtc,
            INSERTED.LastError
        FROM @Ids AS c
        INNER LOOP JOIN dbo.OutboxMessages AS o WITH (FORCESEEK, ROWLOCK)
            ON o.OutboxMessageId = c.OutboxMessageId;
        """;

    // Claim các bản ghi Pending đến hạn theo đúng thứ tự key của IX_OutboxMessages_DispatchPending (không Sort trước TOP).
    private const string ClaimPendingSql = """
        DECLARE @EffectiveUtcNow DATETIME2(3) = COALESCE(@UtcNow, CAST(SYSUTCDATETIME() AS DATETIME2(3)));
        DECLARE @LockedUntilUtc DATETIME2(3) = DATEADD(MILLISECOND, @LeaseMs, @EffectiveUtcNow);
        DECLARE @Ids TABLE (OutboxMessageId BIGINT NOT NULL PRIMARY KEY);

        INSERT INTO @Ids (OutboxMessageId)
        SELECT TOP (@BatchSize) o.OutboxMessageId
        FROM dbo.OutboxMessages AS o WITH (INDEX(IX_OutboxMessages_DispatchPending), FORCESEEK, UPDLOCK, READPAST, ROWLOCK)
        WHERE o.Status = N'Pending'
          AND o.NextAttemptAtUtc <= @EffectiveUtcNow
          AND NOT EXISTS
          (
              -- Chỉ claim khi không còn sự kiện trước đó cùng aggregate chưa Published (kể cả DeadLetter).
              SELECT 1
              FROM dbo.OutboxMessages AS prev WITH (READCOMMITTEDLOCK)
              WHERE prev.AggregateType = o.AggregateType
                AND prev.AggregateId = o.AggregateId
                AND prev.OutboxMessageId < o.OutboxMessageId
                AND prev.Status <> N'Published'
          )
        ORDER BY o.NextAttemptAtUtc ASC, o.OutboxMessageId ASC;

        UPDATE o
        SET
            Status = N'Processing',
            AttemptCount = AttemptCount + 1,
            LockToken = NEWID(),
            LockedUntilUtc = @LockedUntilUtc
        OUTPUT
            INSERTED.OutboxMessageId,
            INSERTED.EventId,
            INSERTED.EventType,
            INSERTED.SchemaVersion,
            INSERTED.AggregateType,
            INSERTED.AggregateId,
            INSERTED.Topic,
            INSERTED.Payload,
            INSERTED.Status,
            INSERTED.OccurredAtUtc,
            INSERTED.CreatedAtUtc,
            INSERTED.PublishedAtUtc,
            INSERTED.AttemptCount,
            INSERTED.NextAttemptAtUtc,
            INSERTED.LockToken,
            INSERTED.LockedUntilUtc,
            INSERTED.LastError
        FROM @Ids AS c
        INNER LOOP JOIN dbo.OutboxMessages AS o WITH (FORCESEEK, ROWLOCK)
            ON o.OutboxMessageId = c.OutboxMessageId;
        """;

    private const string MarkPublishedSql = """
        DECLARE @EffectivePublishedAtUtc DATETIME2(3) = COALESCE(@PublishedAtUtc, CAST(SYSUTCDATETIME() AS DATETIME2(3)));

        UPDATE dbo.OutboxMessages
        SET
            Status = N'Published',
            PublishedAtUtc = @EffectivePublishedAtUtc,
            LockToken = NULL,
            LockedUntilUtc = NULL,
            LastError = NULL
        WHERE OutboxMessageId = @OutboxMessageId
          AND Status = N'Processing'
          AND LockToken = @LockToken;
        """;

    private const string ScheduleRetrySql = """
        UPDATE dbo.OutboxMessages
        SET
            Status = N'Pending',
            NextAttemptAtUtc = @NextAttemptAtUtc,
            LockToken = NULL,
            LockedUntilUtc = NULL,
            LastError = @LastError
        WHERE OutboxMessageId = @OutboxMessageId
          AND Status = N'Processing'
          AND LockToken = @LockToken;
        """;

    private const string MarkDeadLetterSql = """
        UPDATE dbo.OutboxMessages
        SET
            Status = N'DeadLetter',
            LockToken = NULL,
            LockedUntilUtc = NULL,
            LastError = @LastError
        WHERE OutboxMessageId = @OutboxMessageId
          AND Status = N'Processing'
          AND LockToken = @LockToken;
        """;

    [GeneratedRegex(@"(?i)\b(Password|Pwd|Secret|ClientSecret|AccessKey|ApiKey|Api-Key|Token|Authorization|User\s*Id|Uid)\s*([:=])\s*([^;\r\n""']+)", RegexOptions.CultureInvariant)]
    private static partial Regex SecretKeyValuePattern();

    [GeneratedRegex(@"(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenPattern();

    [GeneratedRegex(@"://[^/\s:@]+:[^/\s@]+@", RegexOptions.CultureInvariant)]
    private static partial Regex UriCredentialsPattern();

    private readonly Func<SqlConnectionFactory> _factory;

    public OutboxRepository(Func<SqlConnectionFactory> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    public async Task<IReadOnlyList<OutboxMessageDto>> ClaimBatchAsync(
        int batchSize,
        TimeSpan leaseDuration,
        DateTime? utcNow = null,
        CancellationToken cancellationToken = default)
    {
        if (batchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(batchSize), "BatchSize phải lớn hơn 0.");
        if (leaseDuration <= TimeSpan.Zero || leaseDuration.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), "LeaseDuration phải lớn hơn 0 và nằm trong phạm vi millisecond hợp lệ.");
        if (utcNow.HasValue)
            EnsureUtc(utcNow.Value, nameof(utcNow));

        var leaseMs = Math.Max(1, (int)Math.Ceiling(leaseDuration.TotalMilliseconds));

        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        // Một giao dịch ngắn ReadCommitted bọc cả hai pha claim (Processing hết lease -> Pending đến hạn).
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken).ConfigureAwait(false);

        try
        {
            var claimed = new List<OutboxMessageDto>(batchSize);

            await ExecuteClaimStepAsync(connection, transaction, ClaimExpiredLeaseSql, batchSize, leaseMs, utcNow, claimed, cancellationToken)
                .ConfigureAwait(false);

            var remaining = batchSize - claimed.Count;
            if (remaining > 0)
            {
                await ExecuteClaimStepAsync(connection, transaction, ClaimPendingSql, remaining, leaseMs, utcNow, claimed, cancellationToken)
                    .ConfigureAwait(false);
            }

            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            return claimed.AsReadOnly();
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // Giữ nguyên ngoại lệ gốc khi rollback gặp lỗi kết nối.
            }

            throw;
        }
    }

    public async Task<bool> MarkPublishedAsync(
        long outboxMessageId,
        Guid lockToken,
        DateTime? publishedAtUtc = null,
        CancellationToken cancellationToken = default)
    {
        ValidateLeaseIdentity(outboxMessageId, lockToken);
        if (publishedAtUtc.HasValue)
            EnsureUtc(publishedAtUtc.Value, nameof(publishedAtUtc));

        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = MarkPublishedSql;
        command.Parameters.Add("@OutboxMessageId", SqlDbType.BigInt).Value = outboxMessageId;
        command.Parameters.Add("@LockToken", SqlDbType.UniqueIdentifier).Value = lockToken;
        AddNullableUtcDateTime2(command, "@PublishedAtUtc", publishedAtUtc);

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> ScheduleRetryAsync(
        long outboxMessageId,
        Guid lockToken,
        DateTime nextAttemptAtUtc,
        string lastError,
        CancellationToken cancellationToken = default)
    {
        ValidateLeaseIdentity(outboxMessageId, lockToken);
        EnsureUtc(nextAttemptAtUtc, nameof(nextAttemptAtUtc));
        var sanitizedError = SanitizeError(lastError);

        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = ScheduleRetrySql;
        command.Parameters.Add("@OutboxMessageId", SqlDbType.BigInt).Value = outboxMessageId;
        command.Parameters.Add("@LockToken", SqlDbType.UniqueIdentifier).Value = lockToken;
        AddUtcDateTime2(command, "@NextAttemptAtUtc", nextAttemptAtUtc);
        command.Parameters.Add("@LastError", SqlDbType.NVarChar, MaxLastErrorLength).Value = sanitizedError;

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> MarkDeadLetterAsync(
        long outboxMessageId,
        Guid lockToken,
        string lastError,
        CancellationToken cancellationToken = default)
    {
        ValidateLeaseIdentity(outboxMessageId, lockToken);
        var sanitizedError = SanitizeError(lastError);

        await using var connection = await _factory().OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = MarkDeadLetterSql;
        command.Parameters.Add("@OutboxMessageId", SqlDbType.BigInt).Value = outboxMessageId;
        command.Parameters.Add("@LockToken", SqlDbType.UniqueIdentifier).Value = lockToken;
        command.Parameters.Add("@LastError", SqlDbType.NVarChar, MaxLastErrorLength).Value = sanitizedError;

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <summary>
    /// Loại bỏ mật khẩu, token và thông tin xác thực trước khi lưu LastError; giữ nguyên thông tin chẩn đoán và cắt ở 2000 ký tự.
    /// </summary>
    internal static string SanitizeError(string? lastError)
    {
        if (string.IsNullOrWhiteSpace(lastError))
            throw new ArgumentException("LastError không được rỗng khi ghi nhận lỗi Outbox.", nameof(lastError));

        var sanitized = lastError.Trim();
        sanitized = UriCredentialsPattern().Replace(sanitized, "://[REDACTED]@");
        sanitized = BearerTokenPattern().Replace(sanitized, "Bearer [REDACTED]");
        sanitized = SecretKeyValuePattern().Replace(sanitized, "$1$2[REDACTED]");

        return sanitized.Length <= MaxLastErrorLength
            ? sanitized
            : sanitized[..MaxLastErrorLength];
    }

    private static async Task ExecuteClaimStepAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        int batchSize,
        int leaseMs,
        DateTime? utcNow,
        List<OutboxMessageDto> target,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.Add("@BatchSize", SqlDbType.Int).Value = batchSize;
        command.Parameters.Add("@LeaseMs", SqlDbType.Int).Value = leaseMs;
        AddNullableUtcDateTime2(command, "@UtcNow", utcNow);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            target.Add(ReadMessage(reader));
        }
    }

    private static void ValidateLeaseIdentity(long outboxMessageId, Guid lockToken)
    {
        if (outboxMessageId <= 0)
            throw new ArgumentOutOfRangeException(nameof(outboxMessageId), "OutboxMessageId phải lớn hơn 0.");
        if (lockToken == Guid.Empty)
            throw new ArgumentException("LockToken không được là Guid.Empty.", nameof(lockToken));
    }

    private static void EnsureUtc(DateTime value, string paramName)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Giá trị thời gian phải ở múi giờ UTC.", paramName);
    }

    private static void AddUtcDateTime2(SqlCommand command, string name, DateTime value)
    {
        var param = command.Parameters.Add(name, SqlDbType.DateTime2);
        param.Scale = 3;
        param.Value = value;
    }

    private static void AddNullableUtcDateTime2(SqlCommand command, string name, DateTime? value)
    {
        var param = command.Parameters.Add(name, SqlDbType.DateTime2);
        param.Scale = 3;
        param.Value = value.HasValue ? value.Value : DBNull.Value;
    }

    private static OutboxMessageDto ReadMessage(SqlDataReader reader) => new(
        OutboxMessageId: reader.GetInt64(0),
        EventId: reader.GetGuid(1),
        EventType: reader.GetString(2),
        SchemaVersion: reader.GetInt32(3),
        AggregateType: reader.GetString(4),
        AggregateId: reader.GetInt32(5),
        Topic: reader.GetString(6),
        Payload: reader.GetString(7),
        Status: ParseStatus(reader.GetString(8)),
        OccurredAtUtc: DateTime.SpecifyKind(reader.GetDateTime(9), DateTimeKind.Utc),
        CreatedAtUtc: DateTime.SpecifyKind(reader.GetDateTime(10), DateTimeKind.Utc),
        PublishedAtUtc: reader.IsDBNull(11) ? null : DateTime.SpecifyKind(reader.GetDateTime(11), DateTimeKind.Utc),
        AttemptCount: reader.GetInt32(12),
        NextAttemptAtUtc: DateTime.SpecifyKind(reader.GetDateTime(13), DateTimeKind.Utc),
        LockToken: reader.IsDBNull(14) ? null : reader.GetGuid(14),
        LockedUntilUtc: reader.IsDBNull(15) ? null : DateTime.SpecifyKind(reader.GetDateTime(15), DateTimeKind.Utc),
        LastError: reader.IsDBNull(16) ? null : reader.GetString(16));

    private static OutboxMessageStatus ParseStatus(string status) => status switch
    {
        "Pending" => OutboxMessageStatus.Pending,
        "Processing" => OutboxMessageStatus.Processing,
        "Published" => OutboxMessageStatus.Published,
        "DeadLetter" => OutboxMessageStatus.DeadLetter,
        _ => throw new InvalidOperationException($"Trạng thái Outbox '{status}' không hợp lệ.")
    };
}
