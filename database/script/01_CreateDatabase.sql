-- Chạy một lần trên database mới. Không xóa dữ liệu cũ.
USE master;
GO
IF DB_ID(N'SingleStoreSupermarket') IS NULL
    CREATE DATABASE SingleStoreSupermarket;
GO
USE SingleStoreSupermarket;
GO
SET XACT_ABORT ON;
BEGIN TRY
 BEGIN TRAN;
 IF EXISTS (SELECT 1 FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo') AND name IN ('Users','Categories','Products','Carts','CartItems','Orders','OrderItems'))
    THROW 50001, N'Đã có bảng dự án; không chạy lại script tạo bảng.', 1;
 CREATE TABLE dbo.Users (
 UserId INT IDENTITY(1,1) PRIMARY KEY,
 Username NVARCHAR(50) NOT NULL UNIQUE,
 PasswordHash NVARCHAR(255) NOT NULL,
 FullName NVARCHAR(100) NOT NULL,
 Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Admin','Customer'))
 );
 CREATE TABLE dbo.Categories (
 CategoryId INT IDENTITY(1,1) PRIMARY KEY,
 Name NVARCHAR(100) NOT NULL UNIQUE
 );
 CREATE TABLE dbo.Products (
 ProductId INT IDENTITY(1,1) PRIMARY KEY,
 CategoryId INT NOT NULL REFERENCES dbo.Categories(CategoryId),
 Name NVARCHAR(150) NOT NULL,
 Price DECIMAL(18,2) NOT NULL CHECK (Price >= 0),
 CostPrice DECIMAL(18,2) NULL CONSTRAINT CK_Products_CostPrice_NonNegative CHECK (CostPrice >= 0),
 StockQuantity INT NOT NULL DEFAULT 0 CHECK (StockQuantity >= 0),
 IsActive BIT NOT NULL DEFAULT 1,
 ImageData VARBINARY(MAX) NULL
 );
 CREATE TABLE dbo.Carts (
 CartId INT IDENTITY(1,1) PRIMARY KEY,
 UserId INT NOT NULL UNIQUE REFERENCES dbo.Users(UserId)
 );
 CREATE TABLE dbo.CartItems (
 CartItemId INT IDENTITY(1,1) PRIMARY KEY,
 CartId INT NOT NULL REFERENCES dbo.Carts(CartId),
 ProductId INT NOT NULL REFERENCES dbo.Products(ProductId),
 Quantity INT NOT NULL CHECK (Quantity > 0),
 UNIQUE (CartId, ProductId)
 );
 CREATE TABLE dbo.Orders (
 OrderId INT IDENTITY(1,1) PRIMARY KEY,
 UserId INT NOT NULL REFERENCES dbo.Users(UserId),
 OrderDate DATETIME2(0) NOT NULL DEFAULT SYSDATETIME(),
 TotalAmount DECIMAL(18,2) NOT NULL CHECK (TotalAmount >= 0),
 Status NVARCHAR(20) NOT NULL DEFAULT 'Pending' CHECK (Status IN ('Pending','Confirmed','Completed')),
 PaymentStatus NVARCHAR(20) NOT NULL DEFAULT 'Paid' CHECK (PaymentStatus = 'Paid')
 );
 CREATE TABLE dbo.OrderItems (
 OrderItemId INT IDENTITY(1,1) PRIMARY KEY,
 OrderId INT NOT NULL REFERENCES dbo.Orders(OrderId),
 ProductId INT NOT NULL REFERENCES dbo.Products(ProductId),
 ProductNameSnapshot NVARCHAR(150) NOT NULL,
 UnitPrice DECIMAL(18,2) NOT NULL CHECK (UnitPrice >= 0),
 Quantity INT NOT NULL CHECK (Quantity > 0),
 UNIQUE (OrderId, ProductId)
 );
 COMMIT;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 THROW;
END CATCH;
GO
SELECT name FROM sys.tables ORDER BY name;
