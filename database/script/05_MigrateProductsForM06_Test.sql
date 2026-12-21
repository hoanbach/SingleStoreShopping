-- M06: chỉ chạy trên SingleStoreSupermarket_Test sau khi đã xem lại đích kết nối.
-- Bảo toàn mọi bản ghi cũ; giá nhập và ảnh của chúng vẫn NULL.
USE [SingleStoreSupermarket_Test];
GO
SET XACT_ABORT ON;
BEGIN TRY
    -- Guard nằm cùng batch với DDL: SSMS tiếp tục sau GO lỗi cũng không thể sửa DB khác.
    IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'SingleStoreSupermarket_Test'
        THROW 50601, N'M06 migration chỉ được chạy trên SingleStoreSupermarket_Test.', 1;
    IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
        THROW 50602, N'Thiếu dbo.Products; cần áp dụng DDL nền đã duyệt trước.', 1;
    BEGIN TRAN;

    IF COL_LENGTH(N'dbo.Products', N'CostPrice') IS NULL
        ALTER TABLE dbo.Products ADD CostPrice DECIMAL(18,2) NULL;
    IF COL_LENGTH(N'dbo.Products', N'ImageData') IS NULL
        ALTER TABLE dbo.Products ADD ImageData VARBINARY(MAX) NULL;

    IF NOT EXISTS (
        SELECT 1 FROM sys.columns AS c
        WHERE c.object_id = OBJECT_ID(N'dbo.Products', N'U')
          AND c.name = N'CostPrice' AND c.system_type_id = TYPE_ID(N'decimal')
          AND c.precision = 18 AND c.scale = 2 AND c.is_nullable = 1
    )
        THROW 50603, N'Products.CostPrice tồn tại nhưng không đúng DECIMAL(18,2) NULL.', 1;
    IF NOT EXISTS (
        SELECT 1 FROM sys.columns AS c
        WHERE c.object_id = OBJECT_ID(N'dbo.Products', N'U')
          AND c.name = N'ImageData' AND c.system_type_id = TYPE_ID(N'varbinary')
          AND c.max_length = -1 AND c.is_nullable = 1
    )
        THROW 50604, N'Products.ImageData tồn tại nhưng không đúng VARBINARY(MAX) NULL.', 1;

    IF NOT EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.Products', N'U')
          AND name = N'CK_Products_CostPrice_NonNegative'
    )
        EXEC sys.sp_executesql N'ALTER TABLE dbo.Products WITH CHECK ADD CONSTRAINT CK_Products_CostPrice_NonNegative CHECK (CostPrice >= 0);';

    IF EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.Products', N'U')
          AND name = N'CK_Products_CostPrice_NonNegative'
          AND (is_disabled = 1 OR is_not_trusted = 1)
    )
        THROW 50605, N'CHECK CostPrice đang bị vô hiệu hoặc chưa được xác thực.', 1;

    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
SELECT c.name, t.name AS SqlType, c.precision, c.scale, c.max_length, c.is_nullable
FROM sys.columns AS c
JOIN sys.types AS t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID(N'dbo.Products', N'U')
  AND c.name IN (N'CostPrice', N'ImageData')
ORDER BY c.name;
