USE SingleStoreSupermarket;
GO
-- Chạy ngay sau seed, trong cửa sổ query riêng. Không giữ thay đổi.
SET XACT_ABORT OFF;
IF NOT EXISTS (SELECT 1 FROM dbo.CartItems) OR NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Username='admin01') OR NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Username='customer01') OR NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Name=N'Coca-Cola') OR NOT EXISTS (SELECT 1 FROM dbo.Categories WHERE Name=N'Đồ uống') THROW 50003,N'Thiếu dữ liệu mẫu',1;

BEGIN TRY
 BEGIN TRAN;
 INSERT dbo.Users(Username,PasswordHash,FullName,Role) SELECT Username,PasswordHash,FullName,Role FROM dbo.Users WHERE Username='admin01';
 ROLLBACK;
 SELECT N'Username trùng' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Username trùng' AS Test, CASE WHEN ERROR_NUMBER() IN (2601,2627) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 UPDATE dbo.Users SET Role='Guest' WHERE Username='admin01';
 ROLLBACK;
 SELECT N'Role sai' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Role sai' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 UPDATE dbo.Products SET StockQuantity=-1 WHERE Name=N'Coca-Cola';
 ROLLBACK;
 SELECT N'Tồn kho âm' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Tồn kho âm' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 UPDATE dbo.Products SET Price=-1 WHERE Name=N'Coca-Cola';
 ROLLBACK;
 SELECT N'Giá âm' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Giá âm' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 UPDATE dbo.Products SET CategoryId=-1 WHERE Name=N'Coca-Cola';
 ROLLBACK;
 SELECT N'FK danh mục sai' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'FK danh mục sai' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 UPDATE dbo.CartItems SET Quantity=0;
 ROLLBACK;
 SELECT N'Số lượng giỏ bằng 0' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Số lượng giỏ bằng 0' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 INSERT dbo.Carts(UserId) SELECT TOP (1) UserId FROM dbo.Carts;
 ROLLBACK;
 SELECT N'Giỏ trùng' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Giỏ trùng' AS Test, CASE WHEN ERROR_NUMBER() IN (2601,2627) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 INSERT dbo.CartItems(CartId,ProductId,Quantity) SELECT TOP (1) CartId,ProductId,Quantity FROM dbo.CartItems;
 ROLLBACK;
 SELECT N'Sản phẩm trùng trong giỏ' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Sản phẩm trùng trong giỏ' AS Test, CASE WHEN ERROR_NUMBER() IN (2601,2627) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 INSERT dbo.Orders(UserId,TotalAmount,Status) SELECT UserId,0,'Cancelled' FROM dbo.Users WHERE Username='customer01';
 ROLLBACK;
 SELECT N'Trạng thái hủy không hợp lệ' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Trạng thái hủy không hợp lệ' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 INSERT dbo.Orders(UserId,TotalAmount,PaymentStatus) SELECT UserId,0,'Unpaid' FROM dbo.Users WHERE Username='customer01';
 ROLLBACK;
 SELECT N'Thanh toán chưa thành công' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Thanh toán chưa thành công' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;

BEGIN TRY
 BEGIN TRAN;
 DELETE dbo.Categories WHERE Name=N'Đồ uống';
 ROLLBACK;
 SELECT N'Xóa danh mục đang dùng' AS Test, N'FAIL: không bị chặn' AS Result;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT > 0 ROLLBACK;
 SELECT N'Xóa danh mục đang dùng' AS Test, CASE WHEN ERROR_NUMBER() IN (547) THEN 'PASS' ELSE 'FAIL' END AS Result, ERROR_MESSAGE() AS Detail;
END CATCH;
