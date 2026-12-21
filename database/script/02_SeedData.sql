USE SingleStoreSupermarket;
GO
SET XACT_ABORT ON;
BEGIN TRY
 BEGIN TRAN;
 IF EXISTS (SELECT 1 FROM dbo.Users) OR EXISTS (SELECT 1 FROM dbo.Categories) OR EXISTS (SELECT 1 FROM dbo.Products) OR EXISTS (SELECT 1 FROM dbo.Carts) OR EXISTS (SELECT 1 FROM dbo.CartItems) OR EXISTS (SELECT 1 FROM dbo.Orders) OR EXISTS (SELECT 1 FROM dbo.OrderItems)
    THROW 50002, N'Chỉ seed trên 7 bảng trống.', 1;
 -- Hash ASP.NET Core Identity V3, mật khẩu demo: Demo@123 (cả 3 tài khoản)
 INSERT dbo.Users (Username, PasswordHash, FullName, Role) VALUES
 (N'admin01', 'AQAAAAIAAYagAAAAENnZ8XnwzP9Up/NC2pP6oZpysNdCPkLrkLbNVVC6ygWomajkFIU1s2EVx/yg+Tf0yQ==', N'Quản trị viên', 'Admin'),
 (N'customer01', 'AQAAAAIAAYagAAAAEIzHqpKEJlu4Vzo5WC+1rDbr8cMykUbQHPumwZxQ8AvENnzeGvSXZtqIH/oVdqthUA==', N'Nguyễn Văn An', 'Customer'),
 (N'customer02', 'AQAAAAIAAYagAAAAEFuXYVNkxcxCV85+0soyzZpnbZu0qUITRyic4UH21K0B7UNirdDm4/P3bLxNCL83bg==', N'Trần Minh Anh', 'Customer');
 INSERT dbo.Categories(Name) VALUES (N'Đồ uống'),(N'Bánh kẹo'),(N'Thực phẩm');
 -- Bốn sản phẩm cũ chưa có giá nhập/ảnh được phê duyệt: CostPrice và ImageData để NULL.
 INSERT dbo.Products(CategoryId,Name,Price,StockQuantity)
 SELECT CategoryId,N'Coca-Cola',10000,50 FROM dbo.Categories WHERE Name=N'Đồ uống'
 UNION ALL SELECT CategoryId,N'Pepsi',10000,30 FROM dbo.Categories WHERE Name=N'Đồ uống'
 UNION ALL SELECT CategoryId,N'Bánh Oreo',15000,20 FROM dbo.Categories WHERE Name=N'Bánh kẹo'
 UNION ALL SELECT CategoryId,N'Mì Hảo Hảo',5000,100 FROM dbo.Categories WHERE Name=N'Thực phẩm';
 INSERT dbo.Carts(UserId) SELECT UserId FROM dbo.Users WHERE Role='Customer';
 INSERT dbo.CartItems(CartId,ProductId,Quantity)
 SELECT c.CartId,p.ProductId,CASE WHEN p.Name=N'Coca-Cola' THEN 3 ELSE 2 END
 FROM dbo.Carts c JOIN dbo.Users u ON u.UserId=c.UserId CROSS JOIN dbo.Products p
 WHERE u.Username='customer01' AND p.Name IN (N'Coca-Cola',N'Bánh Oreo');
 COMMIT;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 THROW;
END CATCH;
GO
SELECT UserId,Username,FullName,Role FROM dbo.Users;
SELECT * FROM dbo.Products;
SELECT * FROM dbo.CartItems;
