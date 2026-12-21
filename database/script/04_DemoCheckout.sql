USE SingleStoreSupermarket;
GO
-- Demo checkout customer01, thanh toán giả lập đã thành công.
-- Mặc định ROLLBACK để không làm thay đổi dữ liệu mẫu.
SET XACT_ABORT ON;
DECLARE @KeepChanges BIT = 0, @UserId INT, @CartId INT, @OrderId INT, @Total DECIMAL(18,2);
DECLARE @Lines TABLE(ProductId INT PRIMARY KEY, ProductName NVARCHAR(150), UnitPrice DECIMAL(18,2), Quantity INT);
BEGIN TRY
 BEGIN TRAN;
 SELECT @UserId=UserId FROM dbo.Users WHERE Username='customer01' AND Role='Customer';
 SELECT @CartId=CartId FROM dbo.Carts WITH (UPDLOCK,HOLDLOCK) WHERE UserId=@UserId;
 INSERT @Lines SELECT p.ProductId,p.Name,p.Price,ci.Quantity
 FROM dbo.CartItems ci WITH (UPDLOCK,HOLDLOCK) JOIN dbo.Products p WITH (UPDLOCK,HOLDLOCK) ON p.ProductId=ci.ProductId
 WHERE ci.CartId=@CartId AND p.IsActive=1 AND p.StockQuantity>=ci.Quantity;
 IF NOT EXISTS(SELECT 1 FROM @Lines) OR (SELECT COUNT(*) FROM @Lines)<>(SELECT COUNT(*) FROM dbo.CartItems WHERE CartId=@CartId)
    THROW 50004,N'Giỏ rỗng hoặc sản phẩm không đủ hàng/đã ẩn.',1;
 UPDATE p SET StockQuantity=p.StockQuantity-l.Quantity FROM dbo.Products p JOIN @Lines l ON l.ProductId=p.ProductId WHERE p.StockQuantity>=l.Quantity AND p.IsActive=1;
 IF @@ROWCOUNT<>(SELECT COUNT(*) FROM @Lines) THROW 50005,N'Không đủ tồn kho',1;
 SELECT @Total=SUM(UnitPrice*Quantity) FROM @Lines;
 INSERT dbo.Orders(UserId,TotalAmount) VALUES(@UserId,@Total);
 SET @OrderId=CONVERT(INT,SCOPE_IDENTITY());
 INSERT dbo.OrderItems(OrderId,ProductId,ProductNameSnapshot,UnitPrice,Quantity) SELECT @OrderId,ProductId,ProductName,UnitPrice,Quantity FROM @Lines;
 DELETE dbo.CartItems WHERE CartId=@CartId;
 SELECT * FROM dbo.Orders WHERE OrderId=@OrderId;
 SELECT * FROM dbo.OrderItems WHERE OrderId=@OrderId;
 SELECT p.Name,p.StockQuantity FROM dbo.Products p JOIN @Lines l ON l.ProductId=p.ProductId;
 SELECT COUNT(*) AS RemainingCartItems FROM dbo.CartItems WHERE CartId=@CartId;
 IF @KeepChanges=1 COMMIT; ELSE ROLLBACK;
 SELECT @KeepChanges AS ChangesCommitted;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK;
 THROW;
END CATCH;
