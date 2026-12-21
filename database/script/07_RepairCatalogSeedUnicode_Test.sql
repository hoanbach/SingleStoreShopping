-- Repair only the five M06 sample products and three new categories created by
-- the first run of 06_SeedCatalogSamples_Test.sql with a wrong sqlcmd code page.
-- All values below are UTF-16LE hex, so this file is safe with any client code page.
-- No legacy row, price, stock, cost or image is changed.
USE [SingleStoreSupermarket_Test];
GO
SET XACT_ABORT ON;
BEGIN TRY
    IF DB_NAME() COLLATE Latin1_General_100_BIN2 <> N'SingleStoreSupermarket_Test'
        THROW 50621, N'M06 Unicode repair is restricted to the test database.', 1;
    IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL OR OBJECT_ID(N'dbo.Products', N'U') IS NULL
        THROW 50622, N'M06 tables are missing.', 1;

    BEGIN TRAN;

    DECLARE @Categories TABLE (
        CategoryId int PRIMARY KEY,
        WrongBytes varbinary(200) NOT NULL,
        CorrectName nvarchar(100) NOT NULL
    );
    INSERT @Categories (CategoryId, WrongBytes, CorrectName) VALUES
        (4, 0xC4009000E100BB001C2020006B006800C300B40020002600200067006900610020007600E100BB003920,
            CONVERT(nvarchar(100), 0x1001D31E20006B006800F40020002600200067006900610020007600CB1E)),
        (5, 0x52006100750020006300E100BB00A700,
            CONVERT(nvarchar(100), 0x52006100750020006300E71E)),
        (6, 0x54007200C300A100690020006300C300A2007900,
            CONVERT(nvarchar(100), 0x54007200E100690020006300E2007900));

    DECLARE @Products TABLE (
        ProductId int PRIMARY KEY,
        CategoryId int NOT NULL,
        WrongBytes varbinary(300) NOT NULL,
        CorrectName nvarchar(150) NOT NULL,
        CostPrice decimal(18,2) NOT NULL,
        Price decimal(18,2) NOT NULL,
        StockQuantity int NOT NULL
    );
    INSERT @Products (ProductId, CategoryId, WrongBytes, CorrectName, CostPrice, Price, StockQuantity) VALUES
        (5, 4, 0x4700E100BA00A1006F0020005300540032003500,
            CONVERT(nvarchar(150), 0x4700A11E6F0020005300540032003500), 22000, 30000, 35),
        (6, 4, 0x4E00C600B000E100BB003A20630020006D00E100BA00AF006D0020007400720075007900E100BB0081006E00200074006800E100BB0018206E006700,
            CONVERT(nvarchar(150), 0x4E00B001DB1E630020006D00AF1E6D0020007400720075007900C11E6E00200074006800D11E6E006700), 28000, 45000, 4),
        (7, 5, 0x5800C300A00020006C00C300A10063006800200078006F00C40092016E00,
            CONVERT(nvarchar(150), 0x5800E00020006C00E10063006800200078006F0003016E00), 8000, 15000, 20),
        (8, 6, 0x430061006D0020007300C300A0006E006800,
            CONVERT(nvarchar(150), 0x430061006D0020007300E0006E006800), 22000, 35000, 14),
        (9, 6, 0x4200C600A10020007300C300A1007000,
            CONVERT(nvarchar(150), 0x4200A10120007300E1007000), 40000, 60000, 0);

    IF (SELECT COUNT(*) FROM @Categories AS m
        JOIN dbo.Categories AS c ON c.CategoryId = m.CategoryId
        WHERE CONVERT(varbinary(200), c.Name) = m.WrongBytes) <> 3
        THROW 50623, N'Category IDs/names no longer match the exact corrupt seed; no repair was made.', 1;
    IF (SELECT COUNT(*) FROM @Products AS m
        JOIN dbo.Products AS p ON p.ProductId = m.ProductId AND p.CategoryId = m.CategoryId
        WHERE CONVERT(varbinary(300), p.Name) = m.WrongBytes
          AND p.CostPrice = m.CostPrice AND p.Price = m.Price
          AND p.StockQuantity = m.StockQuantity AND p.IsActive = 1 AND p.ImageData IS NULL) <> 5
        THROW 50624, N'Product IDs/names/data no longer match the exact corrupt seed; no repair was made.', 1;
    IF EXISTS (SELECT 1 FROM @Categories AS m JOIN dbo.Categories AS c
               ON c.Name COLLATE Latin1_General_100_BIN2 = m.CorrectName AND c.CategoryId <> m.CategoryId)
        THROW 50625, N'A correctly named category already exists with a different ID.', 1;
    IF EXISTS (SELECT 1 FROM @Products AS m JOIN dbo.Products AS p
               ON p.Name COLLATE Latin1_General_100_BIN2 = m.CorrectName AND p.ProductId <> m.ProductId)
        THROW 50626, N'A correctly named product already exists with a different ID.', 1;

    UPDATE c SET Name = m.CorrectName
    FROM dbo.Categories AS c JOIN @Categories AS m ON m.CategoryId = c.CategoryId
    WHERE CONVERT(varbinary(200), c.Name) = m.WrongBytes;
    IF @@ROWCOUNT <> 3 THROW 50627, N'Category repair changed an unexpected row count.', 1;

    UPDATE p SET Name = m.CorrectName
    FROM dbo.Products AS p JOIN @Products AS m ON m.ProductId = p.ProductId
    WHERE CONVERT(varbinary(300), p.Name) = m.WrongBytes;
    IF @@ROWCOUNT <> 5 THROW 50628, N'Product repair changed an unexpected row count.', 1;

    COMMIT;
    SELECT N'Unicode seed repair completed: 3 categories, 5 products.' AS Result;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
