-- M11.1 (Remediation Round 1): Tạo bảng hạ tầng dbo.OutboxMessages trên SingleStoreSupermarket_Test.
-- Script chạy lại an toàn nếu schema đã khớp hoàn toàn; dừng bằng THROW và rollback nếu tồn tại đối tượng sai định nghĩa.
-- KHÔNG chạy trên database chính hoặc khi chưa có phê duyệt cụ thể của chủ dự án.
USE [SingleStoreSupermarket_Test];
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRY
    -- Guard nằm cùng batch với DDL để ngăn chạy nhầm database khác.
    IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'SingleStoreSupermarket_Test'
        THROW 51101, N'M11.1 Outbox DDL chỉ được chạy trên SingleStoreSupermarket_Test.', 1;

    BEGIN TRAN;

    IF OBJECT_ID(N'dbo.OutboxMessages', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.OutboxMessages
        (
            OutboxMessageId BIGINT IDENTITY(1,1) NOT NULL,
            EventId UNIQUEIDENTIFIER NOT NULL,
            EventType NVARCHAR(100) NOT NULL,
            SchemaVersion INT NOT NULL,
            AggregateType NVARCHAR(100) NOT NULL,
            AggregateId INT NOT NULL,
            Topic NVARCHAR(250) NOT NULL,
            Payload NVARCHAR(MAX) NOT NULL,
            Status NVARCHAR(20) NOT NULL,
            OccurredAtUtc DATETIME2(3) NOT NULL,
            CreatedAtUtc DATETIME2(3) NOT NULL,
            PublishedAtUtc DATETIME2(3) NULL,
            AttemptCount INT NOT NULL,
            NextAttemptAtUtc DATETIME2(3) NOT NULL,
            LockToken UNIQUEIDENTIFIER NULL,
            LockedUntilUtc DATETIME2(3) NULL,
            LastError NVARCHAR(2000) NULL,

            CONSTRAINT PK_OutboxMessages PRIMARY KEY CLUSTERED (OutboxMessageId),
            CONSTRAINT UQ_OutboxMessages_EventId UNIQUE (EventId),
            CONSTRAINT CK_OutboxMessages_Status CHECK (Status IN (N'Pending', N'Processing', N'Published', N'DeadLetter')),
            CONSTRAINT CK_OutboxMessages_AttemptCount_NonNegative CHECK (AttemptCount >= 0),
            CONSTRAINT CK_OutboxMessages_SchemaVersion_Positive CHECK (SchemaVersion > 0),
            CONSTRAINT CK_OutboxMessages_AggregateId_Positive CHECK (AggregateId > 0),
            CONSTRAINT CK_OutboxMessages_EventId_NotEmpty CHECK (EventId <> '00000000-0000-0000-0000-000000000000'),
            CONSTRAINT CK_OutboxMessages_PublishedAtUtc CHECK (
                (Status = N'Published' AND PublishedAtUtc IS NOT NULL)
                OR (Status <> N'Published' AND PublishedAtUtc IS NULL)
            ),
            CONSTRAINT CK_OutboxMessages_LeaseConsistency CHECK (
                (Status = N'Processing' AND LockToken IS NOT NULL AND LockedUntilUtc IS NOT NULL AND PublishedAtUtc IS NULL)
                OR (Status IN (N'Pending', N'DeadLetter') AND LockToken IS NULL AND LockedUntilUtc IS NULL AND PublishedAtUtc IS NULL)
                OR (Status = N'Published' AND PublishedAtUtc IS NOT NULL AND LockToken IS NULL AND LockedUntilUtc IS NULL)
            ),
            CONSTRAINT CK_OutboxMessages_Payload_IsJson CHECK (ISJSON(Payload) = 1)
        );

        -- Filtered index cho Pending đến hạn: không INCLUDE Payload NVARCHAR(MAX), khớp ORDER BY (NextAttemptAtUtc, OutboxMessageId).
        CREATE NONCLUSTERED INDEX IX_OutboxMessages_DispatchPending
            ON dbo.OutboxMessages (NextAttemptAtUtc ASC, OutboxMessageId ASC)
            INCLUDE (AggregateType, AggregateId)
            WHERE (Status = N'Pending');

        -- Filtered index cho Processing hết lease: không INCLUDE Payload NVARCHAR(MAX), khớp ORDER BY (LockedUntilUtc, OutboxMessageId).
        CREATE NONCLUSTERED INDEX IX_OutboxMessages_DispatchExpiredLease
            ON dbo.OutboxMessages (LockedUntilUtc ASC, OutboxMessageId ASC)
            INCLUDE (AggregateType, AggregateId)
            WHERE (Status = N'Processing');

        -- Covering index kiểm tra thứ tự sự kiện trước đó cùng aggregate (kể cả DeadLetter).
        CREATE NONCLUSTERED INDEX IX_OutboxMessages_AggregateOrdering
            ON dbo.OutboxMessages (AggregateType ASC, AggregateId ASC, OutboxMessageId ASC)
            INCLUDE (Status);
    END;

    -- Xác minh chặt chẽ toàn bộ định nghĩa bảng, khóa, ràng buộc và index (kể cả khi bảng đã tồn tại trước đó).
    DECLARE @TableId INT = OBJECT_ID(N'dbo.OutboxMessages', N'U');
    IF @TableId IS NULL
        THROW 51102, N'Không tìm thấy bảng dbo.OutboxMessages sau bước khởi tạo.', 1;

    DECLARE @ExpectedColumns TABLE
    (
        ColumnName SYSNAME NOT NULL,
        SqlType SYSNAME NOT NULL,
        MaxLength SMALLINT NOT NULL,
        Scale TINYINT NOT NULL,
        IsNullable BIT NOT NULL,
        IsIdentity BIT NOT NULL
    );

    INSERT INTO @ExpectedColumns (ColumnName, SqlType, MaxLength, Scale, IsNullable, IsIdentity)
    VALUES
        (N'OutboxMessageId', N'bigint', 8, 0, 0, 1),
        (N'EventId', N'uniqueidentifier', 16, 0, 0, 0),
        (N'EventType', N'nvarchar', 200, 0, 0, 0),
        (N'SchemaVersion', N'int', 4, 0, 0, 0),
        (N'AggregateType', N'nvarchar', 200, 0, 0, 0),
        (N'AggregateId', N'int', 4, 0, 0, 0),
        (N'Topic', N'nvarchar', 500, 0, 0, 0),
        (N'Payload', N'nvarchar', -1, 0, 0, 0),
        (N'Status', N'nvarchar', 40, 0, 0, 0),
        (N'OccurredAtUtc', N'datetime2', 7, 3, 0, 0),
        (N'CreatedAtUtc', N'datetime2', 7, 3, 0, 0),
        (N'PublishedAtUtc', N'datetime2', 7, 3, 1, 0),
        (N'AttemptCount', N'int', 4, 0, 0, 0),
        (N'NextAttemptAtUtc', N'datetime2', 7, 3, 0, 0),
        (N'LockToken', N'uniqueidentifier', 16, 0, 1, 0),
        (N'LockedUntilUtc', N'datetime2', 7, 3, 1, 0),
        (N'LastError', N'nvarchar', 4000, 0, 1, 0);

    IF (SELECT COUNT(*) FROM sys.columns WHERE object_id = @TableId) <> 17
        THROW 51103, N'dbo.OutboxMessages có số lượng cột không khớp thiết kế M11.1 (yêu cầu đúng 17 cột).', 1;

    IF EXISTS (
        SELECT 1
        FROM @ExpectedColumns AS e
        LEFT JOIN sys.columns AS c ON c.object_id = @TableId AND c.name = e.ColumnName
        LEFT JOIN sys.types AS ty ON ty.user_type_id = c.user_type_id
        WHERE c.column_id IS NULL
           OR ty.name <> e.SqlType
           OR c.max_length <> e.MaxLength
           OR c.scale <> e.Scale
           OR c.is_nullable <> e.IsNullable
           OR c.is_identity <> e.IsIdentity
    )
        THROW 51104, N'dbo.OutboxMessages có cột sai tên, kiểu dữ liệu, độ dài, scale, nullability hoặc identity.', 1;

    -- Kiểm tra chính xác PK_OutboxMessages: đúng tên, loại PK, CLUSTERED, đúng 1 cột OutboxMessageId tại key_ordinal = 1.
    IF NOT EXISTS (
        SELECT 1
        FROM sys.key_constraints AS kc
        JOIN sys.indexes AS i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
        WHERE kc.parent_object_id = @TableId
          AND kc.name = N'PK_OutboxMessages'
          AND kc.type = 'PK'
          AND i.type = 1
          AND i.is_disabled = 0
          AND i.has_filter = 0
          AND (SELECT COUNT(*) FROM sys.index_columns AS ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id) = 1
          AND EXISTS (
              SELECT 1
              FROM sys.index_columns AS ic
              JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id
                AND ic.index_id = i.index_id
                AND c.name = N'OutboxMessageId'
                AND ic.key_ordinal = 1
                AND ic.is_included_column = 0
          )
    )
        THROW 51105, N'Thiếu hoặc sai định nghĩa PRIMARY KEY PK_OutboxMessages (phải là CLUSTERED đúng 1 cột OutboxMessageId, key_ordinal=1).', 1;

    -- Kiểm tra chính xác UQ_OutboxMessages_EventId: đúng tên, loại UQ, đúng 1 cột EventId tại key_ordinal = 1.
    IF NOT EXISTS (
        SELECT 1
        FROM sys.key_constraints AS kc
        JOIN sys.indexes AS i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
        WHERE kc.parent_object_id = @TableId
          AND kc.name = N'UQ_OutboxMessages_EventId'
          AND kc.type = 'UQ'
          AND i.is_disabled = 0
          AND i.has_filter = 0
          AND (SELECT COUNT(*) FROM sys.index_columns AS ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id) = 1
          AND EXISTS (
              SELECT 1
              FROM sys.index_columns AS ic
              JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id
                AND ic.index_id = i.index_id
                AND c.name = N'EventId'
                AND ic.key_ordinal = 1
                AND ic.is_included_column = 0
          )
    )
        THROW 51106, N'Thiếu hoặc sai định nghĩa UNIQUE constraint UQ_OutboxMessages_EventId (phải chứa duy nhất cột EventId, key_ordinal=1).', 1;

    -- Kiểm tra đủ 8 CHECK constraints đều được bật và trusted.
    DECLARE @ExpectedChecks TABLE (ConstraintName SYSNAME NOT NULL);
    INSERT INTO @ExpectedChecks (ConstraintName)
    VALUES
        (N'CK_OutboxMessages_Status'),
        (N'CK_OutboxMessages_AttemptCount_NonNegative'),
        (N'CK_OutboxMessages_SchemaVersion_Positive'),
        (N'CK_OutboxMessages_AggregateId_Positive'),
        (N'CK_OutboxMessages_EventId_NotEmpty'),
        (N'CK_OutboxMessages_PublishedAtUtc'),
        (N'CK_OutboxMessages_LeaseConsistency'),
        (N'CK_OutboxMessages_Payload_IsJson');

    IF EXISTS (
        SELECT 1
        FROM @ExpectedChecks AS ec
        LEFT JOIN sys.check_constraints AS cc
            ON cc.parent_object_id = @TableId
           AND cc.name = ec.ConstraintName
        WHERE cc.object_id IS NULL
           OR cc.is_disabled = 1
           OR cc.is_not_trusted = 1
    )
        THROW 51107, N'Thiếu CHECK constraint của dbo.OutboxMessages hoặc constraint chưa enabled/trusted.', 1;

    -- Kiểm tra chính xác 3 nonclustered index: loại index, trạng thái bật, has_filter, filter_definition, key_ordinal và INCLUDE.
    DECLARE @ExpectedIndexHeaders TABLE
    (
        IndexName SYSNAME NOT NULL,
        ExpectedType TINYINT NOT NULL,
        ExpectedHasFilter BIT NOT NULL,
        ExpectedColumnCount INT NOT NULL,
        ExpectedFilterToken NVARCHAR(100) NULL
    );

    INSERT INTO @ExpectedIndexHeaders (IndexName, ExpectedType, ExpectedHasFilter, ExpectedColumnCount, ExpectedFilterToken)
    VALUES
        (N'IX_OutboxMessages_DispatchPending', 2, 1, 4, N'Pending'),
        (N'IX_OutboxMessages_DispatchExpiredLease', 2, 1, 4, N'Processing'),
        (N'IX_OutboxMessages_AggregateOrdering', 2, 0, 4, NULL);

    IF EXISTS (
        SELECT 1
        FROM @ExpectedIndexHeaders AS eh
        LEFT JOIN sys.indexes AS i ON i.object_id = @TableId AND i.name = eh.IndexName
        WHERE i.index_id IS NULL
           OR i.type <> eh.ExpectedType
           OR i.is_disabled <> 0
           OR i.has_filter <> eh.ExpectedHasFilter
           OR (eh.ExpectedFilterToken IS NOT NULL AND (i.filter_definition IS NULL OR i.filter_definition NOT LIKE N'%Status%' OR i.filter_definition NOT LIKE N'%' + eh.ExpectedFilterToken + N'%'))
           OR (SELECT COUNT(*) FROM sys.index_columns AS ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id) <> eh.ExpectedColumnCount
    )
        THROW 51108, N'Thiếu hoặc sai header/filter/số cột của index OutboxMessages.', 1;

    DECLARE @ExpectedIndexColumns TABLE
    (
        IndexName SYSNAME NOT NULL,
        ColumnName SYSNAME NOT NULL,
        KeyOrdinal TINYINT NOT NULL,
        IsIncluded BIT NOT NULL
    );

    INSERT INTO @ExpectedIndexColumns (IndexName, ColumnName, KeyOrdinal, IsIncluded)
    VALUES
        (N'IX_OutboxMessages_DispatchPending', N'NextAttemptAtUtc', 1, 0),
        (N'IX_OutboxMessages_DispatchPending', N'OutboxMessageId', 2, 0),
        (N'IX_OutboxMessages_DispatchPending', N'AggregateType', 0, 1),
        (N'IX_OutboxMessages_DispatchPending', N'AggregateId', 0, 1),

        (N'IX_OutboxMessages_DispatchExpiredLease', N'LockedUntilUtc', 1, 0),
        (N'IX_OutboxMessages_DispatchExpiredLease', N'OutboxMessageId', 2, 0),
        (N'IX_OutboxMessages_DispatchExpiredLease', N'AggregateType', 0, 1),
        (N'IX_OutboxMessages_DispatchExpiredLease', N'AggregateId', 0, 1),

        (N'IX_OutboxMessages_AggregateOrdering', N'AggregateType', 1, 0),
        (N'IX_OutboxMessages_AggregateOrdering', N'AggregateId', 2, 0),
        (N'IX_OutboxMessages_AggregateOrdering', N'OutboxMessageId', 3, 0),
        (N'IX_OutboxMessages_AggregateOrdering', N'Status', 0, 1);

    IF EXISTS (
        SELECT 1
        FROM @ExpectedIndexColumns AS eic
        JOIN sys.indexes AS i ON i.object_id = @TableId AND i.name = eic.IndexName
        LEFT JOIN sys.columns AS c ON c.object_id = @TableId AND c.name = eic.ColumnName
        LEFT JOIN sys.index_columns AS ic
            ON ic.object_id = i.object_id
           AND ic.index_id = i.index_id
           AND ic.column_id = c.column_id
        WHERE ic.index_column_id IS NULL
           OR ic.key_ordinal <> eic.KeyOrdinal
           OR ic.is_included_column <> eic.IsIncluded
    )
        THROW 51109, N'Index của dbo.OutboxMessages có danh sách cột key/ordinal/INCLUDE không khớp thiết kế M11.1.', 1;

    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
-- Báo cáo cấu hình snapshot isolation để đánh giá tương thích READPAST trên SQL Server mục tiêu.
SELECT name, is_read_committed_snapshot_on, snapshot_isolation_state_desc
FROM sys.databases
WHERE name = DB_NAME();
