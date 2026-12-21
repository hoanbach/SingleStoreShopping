-- M06: bổ sung năm sản phẩm theo mockup ADM-02 trên database test.
-- Không thay đổi sản phẩm cũ, giá nhập cũ, ảnh đã có hoặc dữ liệu nghiệp vụ khác.
USE [SingleStoreSupermarket_Test];
GO
SET XACT_ABORT ON;
BEGIN TRY
    -- Guard nằm cùng batch với DML để không ghi nhầm khi SSMS tiếp tục sau lỗi USE.
    IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'SingleStoreSupermarket_Test'
        THROW 50611, N'M06 seed chỉ được chạy trên SingleStoreSupermarket_Test.', 1;
    IF OBJECT_ID(N'dbo.Products', N'U') IS NULL OR OBJECT_ID(N'dbo.Categories', N'U') IS NULL
        THROW 50612, N'Thiếu bảng Products hoặc Categories.', 1;
    IF COL_LENGTH(N'dbo.Products', N'CostPrice') IS NULL OR COL_LENGTH(N'dbo.Products', N'ImageData') IS NULL
        THROW 50613, N'Cần chạy 05_MigrateProductsForM06_Test.sql trước.', 1;
    IF EXISTS (
        SELECT 1 FROM dbo.Categories
        WHERE CONVERT(varbinary(200), Name) IN (
            0xC4009000E100BB001C2020006B006800C300B40020002600200067006900610020007600E100BB003920,
            0x52006100750020006300E100BB00A700,
            0x54007200C300A100690020006300C300A2007900
        )
    )
        THROW 50616, N'Phát hiện seed mẫu sai encoding; cần chạy script 07 sửa Unicode trước.', 1;
    BEGIN TRAN;

    DECLARE @Samples TABLE (
        CategoryName NVARCHAR(100) NOT NULL,
        ProductName NVARCHAR(150) NOT NULL,
        CostPrice DECIMAL(18,2) NOT NULL,
        Price DECIMAL(18,2) NOT NULL,
        StockQuantity INT NOT NULL
    );
    -- UTF-16LE hex giu ten Unicode dung ke ca khi sqlcmd chay voi code page mac dinh.
    INSERT @Samples (CategoryName, ProductName, CostPrice, Price, StockQuantity) VALUES
        (CONVERT(nvarchar(100), 0x52006100750020006300E71E),
         CONVERT(nvarchar(150), 0x5800E00020006C00E10063006800200078006F0003016E00), 8000, 15000, 20),
        (CONVERT(nvarchar(100), 0x54007200E100690020006300E2007900),
         CONVERT(nvarchar(150), 0x430061006D0020007300E0006E006800), 22000, 35000, 14),
        (CONVERT(nvarchar(100), 0x54007200E100690020006300E2007900),
         CONVERT(nvarchar(150), 0x4200A10120007300E1007000), 40000, 60000, 0),
        (CONVERT(nvarchar(100), 0x1001D31E20006B006800F40020002600200067006900610020007600CB1E),
         CONVERT(nvarchar(150), 0x4700A11E6F0020005300540032003500), 22000, 30000, 35),
        (CONVERT(nvarchar(100), 0x1001D31E20006B006800F40020002600200067006900610020007600CB1E),
         CONVERT(nvarchar(150), 0x4E00B001DB1E630020006D00AF1E6D0020007400720075007900C11E6E00200074006800D11E6E006700), 28000, 45000, 4);

    INSERT dbo.Categories (Name)
    SELECT DISTINCT s.CategoryName
    FROM @Samples AS s
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Categories AS c WHERE c.Name COLLATE Latin1_General_100_BIN2 = s.CategoryName);

    -- Nếu một tên mẫu đã tồn tại ở danh mục khác, dừng thay vì gắn nhầm ảnh về sau.
    IF EXISTS (
        SELECT 1 FROM @Samples AS s
        JOIN dbo.Products AS p ON p.Name COLLATE Latin1_General_100_BIN2 = s.ProductName
        JOIN dbo.Categories AS c ON c.CategoryId = p.CategoryId
        WHERE c.Name COLLATE Latin1_General_100_BIN2 <> s.CategoryName
    )
        THROW 50614, N'Tên sản phẩm mẫu đã tồn tại ở danh mục khác.', 1;

    INSERT dbo.Products (CategoryId, Name, CostPrice, Price, StockQuantity, IsActive)
    SELECT c.CategoryId, s.ProductName, s.CostPrice, s.Price, s.StockQuantity, 1
    FROM @Samples AS s
    JOIN dbo.Categories AS c ON c.Name COLLATE Latin1_General_100_BIN2 = s.CategoryName
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.Products AS p
        WHERE p.CategoryId = c.CategoryId AND p.Name COLLATE Latin1_General_100_BIN2 = s.ProductName
    );

    IF EXISTS (
        SELECT 1 FROM @Samples AS s
        LEFT JOIN dbo.Categories AS c ON c.Name COLLATE Latin1_General_100_BIN2 = s.CategoryName
        LEFT JOIN dbo.Products AS p ON p.CategoryId = c.CategoryId AND p.Name COLLATE Latin1_General_100_BIN2 = s.ProductName
        GROUP BY s.ProductName
        HAVING COUNT(p.ProductId) <> 1
    )
        THROW 50615, N'Sản phẩm mẫu bị trùng, không thể gắn ảnh an toàn.', 1;

    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
SELECT c.Name AS CategoryName, p.Name AS ProductName, p.CostPrice, p.Price,
       p.StockQuantity, DATALENGTH(p.ImageData) AS ImageBytes
FROM dbo.Products AS p
JOIN dbo.Categories AS c ON c.CategoryId = p.CategoryId
WHERE p.CostPrice IS NOT NULL
ORDER BY p.Name;
