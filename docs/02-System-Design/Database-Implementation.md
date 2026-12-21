# Bước 2.5 — Triển khai SQL Server

Căn cứ: SRS v1.0 và Database Design v1.0. Giữ nguyên 7 bảng, không đổi yêu cầu. Ngày 26/11/2026.

## Thực hiện trong SSMS
1. Cài SQL Server Developer/Express và SSMS. Kết nối localhost hoặc .\SQLEXPRESS bằng Windows Authentication.
2. File > Open > File, mở từng script, nhấn F5 theo thứ tự 01, 02, 03, 04. Không chạy lại 01/02 trên dữ liệu đang sử dụng.
3. Refresh Databases, mở SingleStoreSupermarket > Tables. Kỳ vọng 7 bảng.

| Script | Nội dung | Kết quả kỳ vọng |
|---|---|---|
| 01_CreateDatabase.sql | Tạo database, 7 bảng, PK/FK/UQ/CHECK/DEFAULT | 7 bảng |
| 02_SeedData.sql | Seed dữ liệu trong transaction | 3 users, 3 categories, 4 products, 2 carts, 2 cart items, 0 orders/order items |
| 03_TestConstraints.sql | 11 kiểm thử âm độc lập, rollback | 11 PASS |
| 04_DemoCheckout.sql | Demo checkout, mặc định rollback | 1 đơn, 2 dòng, 60000 VNĐ, kho Coca 47, Oreo 18, giỏ rỗng trong transaction |

## Giải thích
CREATE DATABASE tạo database; USE chọn database; GO phân cách batch trong SSMS. IDENTITY sinh ID; PRIMARY KEY định danh; REFERENCES tạo FK (NO ACTION mặc định); UNIQUE chống trùng; CHECK kiểm tra miền giá trị; DEFAULT cung cấp giá trị khi bỏ qua cột; N'...' lưu Unicode. BEGIN TRAN/COMMIT/ROLLBACK bảo đảm tính nguyên tử. TRY/CATCH xử lý lỗi. Seed không giả định ID bắt đầu từ 1. Hash Identity V3 PBKDF2-HMAC-SHA512, salt riêng, 100000 vòng; tài khoản admin01/customer01/customer02 dùng Demo@123 chỉ cho demo. C# dùng PasswordHasher<TUser>.VerifyHashedPassword; không so sánh hash chuỗi trực tiếp. Không dùng mật khẩu demo trong production.

## Kiểm thử và giới hạn
Các test SQL chỉ kiểm tra constraints; chưa chứng minh phân quyền, chuyển trạng thái, MQTT, thanh toán, cạnh tranh nhiều client. Script 04 là demo SQL, không phải service checkout hoàn chỉnh: giả định thanh toán thành công và giá đã được chấp thuận, chưa có kiểm thử đồng thời hoặc MQTT. Khi triển khai service phải khóa giỏ, kiểm tra quyền, giá, chống đặt lặp, xử lý deadlock và publish sau commit. Không có SQL Server trong môi trường soạn file nên chưa chạy các script; mọi kết quả là kỳ vọng. Rollback có thể làm IDENTITY nhảy số. Không thêm index tùy chọn ở bước này. Chưa push GitHub.

## Lưu repository
`database/scripts/` chứa 4 script; `docs/03-System-Design/Database-Implementation.md` chứa tài liệu này. Bước 2.5 chỉ hoàn tất sau khi chạy và xác nhận kết quả SSMS.

## Cập nhật M06 — Products/Categories trên database test (11/12/2026)

Đường dẫn hiện hành là `database/script/`. `01_CreateDatabase.sql` đã có hai cột mới cho **database tạo mới**; không chạy lại script 01 trên database đang có dữ liệu. Với database test đã có, dùng đúng `05_MigrateProductsForM06_Test.sql`, sau đó `06_SeedCatalogSamples_Test.sql`, rồi `SeedCatalogImages_Test.ps1`. Cả ba bước kiểm tra tên `SingleStoreSupermarket_Test` trước khi ghi. Không chạy các file `_Test` trên database chính.

Migration thêm `CostPrice DECIMAL(18,2) NULL` với CHECK không âm và `ImageData VARBINARY(MAX) NULL` trong transaction; không điền giá nhập giả cho dữ liệu cũ. Seed SQL thêm ba danh mục và năm sản phẩm khớp mockup ADM-02, không ghi đè dữ liệu sẵn có. Utility PowerShell dùng truy vấn tham số, chỉ gắn năm ảnh repository khi `ImageData IS NULL`, không tạo thư mục ảnh runtime. File mẫu `ảnh gạo.webp` có magic JPEG; ứng dụng kiểm tra định dạng từ nội dung ảnh, không tin đuôi file.

Lần chạy seed đầu bằng `sqlcmd` mặc định đã đọc tên UTF-8 sai code page. Chỉ ba danh mục và năm sản phẩm mẫu vừa thêm bị ảnh hưởng; `07_RepairCatalogSeedUnicode_Test.sql` kiểm tra chính xác ID, bytes tên sai, giá, tồn và trạng thái trước khi sửa tên trong transaction. Đã chạy repair thành công trên database test, không sửa bốn sản phẩm legacy. Script 06 hiện dùng UTF-16LE hex để không phụ thuộc code page; khi chạy script Unicode khác bằng `sqlcmd`, dùng `-f 65001`.

Kết quả đã xác minh sau khi mở kết nối SQL mới: 7 bảng `dbo`, 6 danh mục, 9 sản phẩm; 5 sản phẩm có ảnh, 4 sản phẩm cũ giữ `CostPrice NULL`, không có giá/tồn âm và CHECK giá nhập đang bật, trusted. Integration CRUD tạo các dòng tên GUID riêng trong database test và dọn đúng ID của test trong `finally`. Ảnh WebP thật được WPF giải mã rồi chuẩn hóa JPEG/PNG trước khi lưu; đầu vào tối đa 5 MiB, dữ liệu tối ưu tối đa 2 MiB. Máy khác cần áp dụng migration/seed lên **database test riêng** trước khi chạy integration test M06.

## Cập nhật M09 — Checkout / SQL-05–07 (16/12/2026)

Không sửa DDL/migration/seed. Đã đọc script 04, không chạy nguyên bản vì có `USE SingleStoreSupermarket`; nhánh mặc định rollback và giả định giá đã duyệt không thay thế kiểm thử ứng dụng. `OrderRepository` chuyển ý tưởng khóa/ghi trong script thành transaction ADO.NET Serializable: kiểm tra DB Role/Cart.UserId, toàn bộ CartItemId/ProductId/Quantity, khóa Products theo ID, đối chiếu giá/tồn/trạng thái với lần xác nhận, tạo Orders Pending/Paid và OrderItems snapshot, UPDATE tồn có điều kiện, DELETE chính xác các dòng đã xác nhận; tất cả kiểm tra số dòng ghi.

`Orders.OrderId` INT identity được nhận trước COMMIT; OrderDate DATETIME2(0) do SQL `SYSDATETIME()`, C# DateTime không tự suy diễn UTC. TotalAmount/UnitPrice DECIMAL(18,2), tên snapshot NVARCHAR(150); OrderStatus ánh xạ tường minh Pending/Confirmed/Completed, PaymentStatus chỉ Paid. DDL không có số điện thoại/địa chỉ/thông tin nhận snapshot; hiển thị FullName hiện hành từ Users, nhận tại quầy bằng OrderId. Không thêm trạng thái thanh toán thất bại vào SQL: mô phỏng thất bại thì chưa gọi transaction tạo đơn.

Lỗi trước COMMIT rollback toàn bộ; từ lúc gửi COMMIT dùng token độc lập UI. Nếu phản hồi lỗi, chỉ đọc OrderId + UserId qua connection mới với READ COMMITTED, không NOLOCK; xác minh chi tiết không rỗng và tổng snapshot. Chưa đọc được thì giữ kết quả Unknown ở ứng dụng và chặn đặt lại, không tự INSERT/retry. Identity có thể nhảy khi rollback; không coi ID liên tiếp là yêu cầu. RequestId không được thêm vào schema; guard dòng giỏ identity + khóa SQL ngăn phát lại giỏ đã commit, kể cả từ connection khác.

Các SQL integration test M09 đã kiểm tra commit, snapshot, sở hữu, biến động giá/tồn/giỏ, hàng ngừng bán, cạnh tranh tồn và hai kết nối đặt cùng giỏ. Các ca rollback tại ba điểm, hủy trước/sau commit và mất phản hồi sau commit đều dùng fixture GUID trên `SingleStoreSupermarket_Test` với guard và dọn theo ID. F5 và ngắt mạng vật lý chờ nghiệm thu. Quản lý đơn và chuyển trạng thái của Admin thuộc ORD-01.

CUS-03 dùng `OrderRepository.ListForCustomerAsync` để đọc tóm tắt đơn theo `@UserId` của phiên Customer. SQL kiểm tra vai trò trong `Users`, đếm số dòng trong `OrderItems` và sắp xếp theo `OrderDate DESC, OrderId DESC`. Chọn một dòng thì đọc chi tiết theo cả mã đơn và tài khoản. Lịch sử dùng các bản ghi đã commit, không thêm dữ liệu lưu kèm hoặc migration.

## ORD-01 — Quản lý đơn Admin (19/12/2026)

`OrderService` xác minh phiên Admin, `OrderRepository.ListForAdminAsync` và `FindForAdminAsync` kiểm tra Role của tài khoản ở SQL trước khi trả dữ liệu. Danh sách đọc thêm FullName, chi tiết dùng chung truy vấn snapshot của M09 với điều kiện truy cập riêng cho Admin.

`AdvanceStatusAsync` lấy bước kế tiếp từ quy tắc Pending → Confirmed → Completed. SQL UPDATE chỉ ghi Status, ràng buộc OrderId, trạng thái kỳ vọng và EXISTS tài khoản Admin. Số dòng bằng 0 là xung đột hoặc đơn không còn khả dụng, quyền không hợp lệ trả lỗi từ SQL. Hai kết nối cập nhật cùng bước chỉ một kết nối thành công. UI cần đọc lại sau lỗi phản hồi vì UPDATE có thể đã commit.

8 SQL integration test ORD-01 đã kiểm tra chuyển hợp lệ, sai trạng thái kỳ vọng, trạng thái cuối/không hợp lệ, giả mạo và thu hồi Role, hai kết nối đồng thời, cancellation trước ghi và Customer tải trạng thái mới. Dữ liệu fixture trên database test được dọn theo ID. Snapshot chi tiết, tổng tiền, thời gian đặt, chủ đơn, PaymentStatus Paid, tồn và giỏ được đối chiếu trước/sau chuyển trạng thái.
