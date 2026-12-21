# Thiết kế cơ sở dữ liệu — Single-Store Supermarket System

Phiên bản thiết kế 1.0 (đề xuất) | 24/11/2026

Căn cứ: SingleStore_SRS_v1.0.md, mục 4–9 và 11–12. Phạm vi bước 2.1–2.4; chưa tạo database hoặc chạy kiểm thử. SQL Server + EF Core, WPF/MVVM, MQTT. Một siêu thị, nhận tại quầy, tài khoản tạo sẵn, không hủy đơn, không thu ngân.

**Cập nhật đã duyệt M06 (11/12/2026):** truy cập dữ liệu hiện hành dùng ADO.NET; bảng `dbo.Products` có thêm `CostPrice DECIMAL(18,2) NULL CHECK (CostPrice >= 0)` và `ImageData VARBINARY(MAX) NULL`. `NULL` ở giá nhập của bốn sản phẩm cũ là dữ liệu chưa biết, không phải 0. Ảnh được lưu trong SQL Server, không có `ImagePath` hay bảng ảnh riêng. Phần mô tả 1.0 dưới đây là lịch sử thiết kế; hai cột mới và quyết định công nghệ này ưu tiên khi triển khai.

## 1. Quy ước
PK: khóa chính; FK: khóa ngoại; UQ: UNIQUE; NN: NOT NULL; ID: IDENTITY(1,1). Các cột đều NOT NULL, ngoại trừ `Products.CostPrice` và `Products.ImageData` được M06 duyệt cho phép NULL. INT ánh xạ int, NVARCHAR ánh xạ string, DECIMAL ánh xạ decimal, BIT ánh xạ bool, DATETIME2 ánh xạ DateTime. Tên định danh tiếng Anh, dữ liệu Unicode tiếng Việt. Tiền VNĐ.

## 2. Từ điển dữ liệu

### Users — FR-01, FR-02, BR-08, BR-10
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| UserId | INT | PK, ID |
| Username | NVARCHAR(50) | UQ, tên đăng nhập |
| PasswordHash | NVARCHAR(255) | Hash có salt bằng thư viện phù hợp, không plaintext |
| FullName | NVARCHAR(100) | Họ tên |
| Role | NVARCHAR(20) | CHECK IN ('Admin','Customer') |

### Categories — FR-03, FR-12
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| CategoryId | INT | PK, ID |
| Name | NVARCHAR(100) | UQ, tên danh mục |

### Products — FR-03, FR-07, BR-03
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| ProductId | INT | PK, ID |
| CategoryId | INT | FK Categories.CategoryId |
| Name | NVARCHAR(150) | Tên sản phẩm |
| Price | DECIMAL(18,2) | CHECK >= 0 |
| CostPrice | DECIMAL(18,2) NULL | CHECK >= 0; NULL khi chưa biết giá nhập của dữ liệu cũ |
| StockQuantity | INT | DEFAULT 0, CHECK >= 0 |
| IsActive | BIT | DEFAULT 1; ẩn thay vì xóa |
| ImageData | VARBINARY(MAX) NULL | Ảnh tùy chọn lưu trực tiếp trong SQL Server; ứng dụng tối ưu trước khi ghi |

### Carts — FR-04
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| CartId | INT | PK, ID |
| UserId | INT | FK Users.UserId, UQ |

Tạo giỏ khi cần; chỉ Customer có giỏ, kiểm tra ở service. Giữ giỏ sau checkout.

### CartItems — FR-04
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| CartItemId | INT | PK, ID |
| CartId | INT | FK Carts.CartId |
| ProductId | INT | FK Products.ProductId |
| Quantity | INT | CHECK > 0 |

UQ(CartId, ProductId). Giá hiện tại lấy từ Products; không lưu tổng tiền giỏ. Số lượng 0 nghĩa là xóa dòng. Thêm giỏ không giữ/trừ kho.

### Orders — FR-05, FR-06, FR-08, FR-09
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| OrderId | INT | PK, ID |
| UserId | INT | FK Users.UserId |
| OrderDate | DATETIME2(0) | DEFAULT SYSDATETIME(), giờ máy SQL Server |
| TotalAmount | DECIMAL(18,2) | CHECK >= 0, tổng giá tại thời điểm mua |
| Status | NVARCHAR(20) | DEFAULT 'Pending', CHECK IN ('Pending','Confirmed','Completed') |
| PaymentStatus | NVARCHAR(20) | DEFAULT 'Paid', CHECK = 'Paid' (thanh toán mô phỏng) |

Chỉ Customer tạo đơn; Admin chỉ chuyển Pending → Confirmed → Completed. Không xóa/hủy đơn. PaymentStatus giữ theo SRS dù chỉ có một giá trị trong MVP.

### OrderItems — FR-05, FR-06, BR-09
| Cột | SQL Server | Ràng buộc / ý nghĩa |
|---|---|---|
| OrderItemId | INT | PK, ID |
| OrderId | INT | FK Orders.OrderId |
| ProductId | INT | FK Products.ProductId |
| ProductNameSnapshot | NVARCHAR(150) | Tên tại thời điểm mua |
| UnitPrice | DECIMAL(18,2) | CHECK >= 0, giá tại thời điểm mua |
| Quantity | INT | CHECK > 0 |

UQ(OrderId, ProductId). Thành tiền = UnitPrice × Quantity; không lưu cột tính toán này. Tổng đơn bằng tổng thành tiền, đảm bảo trong service/transaction.

## 3. Quan hệ và ERD

```mermaid
erDiagram
    Users ||--o| Carts : owns
    Users ||--o{ Orders : places
    Categories ||--o{ Products : contains
    Carts ||--o{ CartItems : contains
    Products ||--o{ CartItems : selected
    Orders ||--|{ OrderItems : contains
    Products ||--o{ OrderItems : purchased
    Users {
        int UserId PK
        nvarchar Username UK
        nvarchar PasswordHash
        nvarchar FullName
        nvarchar Role
    }
    Categories {
        int CategoryId PK
        nvarchar Name UK
    }
    Products {
        int ProductId PK
        int CategoryId FK
        nvarchar Name
        decimal Price
        decimal CostPrice
        int StockQuantity
        bit IsActive
        varbinary ImageData
    }
    Carts {
        int CartId PK
        int UserId FK,UK
    }
    CartItems {
        int CartItemId PK
        int CartId FK
        int ProductId FK
        int Quantity
    }
    Orders {
        int OrderId PK
        int UserId FK
        datetime2 OrderDate
        decimal TotalAmount
        nvarchar Status
        nvarchar PaymentStatus
    }
    OrderItems {
        int OrderItemId PK
        int OrderId FK
        int ProductId FK
        nvarchar ProductNameSnapshot
        decimal UnitPrice
        int Quantity
    }
```

Mỗi FK bắt buộc tham chiếu đúng một bản ghi cha. Users có 0..1 Carts và 0..N Orders; Categories có 0..N Products; Carts có 0..N CartItems; Products có 0..N CartItems và OrderItems; Orders có 1..N OrderItems theo nghiệp vụ (FK đơn thuần không đảm bảo tối thiểu một dòng). Admin không có giỏ hoặc đơn mua theo phạm vi hiện tại. Dùng NO ACTION cho mọi FK để tránh xóa dây chuyền; xóa CartItems rõ ràng khi checkout. Không xóa sản phẩm có lịch sử, dùng IsActive. Không xóa danh mục còn tham chiếu. Chỉ mục cho FK chưa được bao phủ bởi PK/UQ là đề xuất khi triển khai.

## 4. Checkout và tính nhất quán
1. Customer xác nhận giỏ, mô phỏng thanh toán; thất bại thì không tạo đơn.
2. Bắt đầu SQL transaction; kiểm tra quyền, giỏ không rỗng, đọc lại giá, tên, trạng thái và số lượng. Nếu giá đổi, yêu cầu xác nhận lại trước khi hoàn tất.
3. Trừ kho bằng UPDATE có điều kiện StockQuantity >= số lượng và IsActive = 1; kiểm tra số dòng bị ảnh hưởng. Đọc/chụp giá và tên nhất quán với cập nhật (ví dụ khóa dòng trong transaction). Xử lý theo ProductId nhất quán để giảm deadlock.
4. Tạo Orders và OrderItems, tính tổng tiền từ snapshot; xóa các dòng giỏ đã mua trong cùng transaction. Nếu bất kỳ bước nào thất bại, rollback toàn bộ. Thanh toán chỉ mô phỏng nên không có tiền thật cần hoàn.
5. Commit rồi mới publish MQTT thông báo đơn mới. Khi lỗi MQTT, đơn vẫn tồn tại; đọc lại SQL khi kết nối lại. Chống bấm đặt hàng lặp bằng vô hiệu hóa nút và kiểm tra/khóa giỏ trong transaction; chưa thiết kế idempotency phân tán.
6. Admin chuyển trạng thái theo thứ tự bằng cập nhật có điều kiện trạng thái cũ, không trừ kho lần nữa. Commit rồi thông báo Customer liên quan.

## 5. Phân quyền, thống kê và kiểm thử
- CHECK Role chỉ giới hạn giá trị, không đảm bảo FK thuộc Customer; service kiểm tra vai trò và quyền sở hữu. WPF truy cập SQL trực tiếp chỉ phù hợp LAN tin cậy; kiểm tra service không phải ranh giới bảo mật chống client bị sửa. Không dùng tài khoản DB đặc quyền.
- Doanh thu đề xuất: SUM(TotalAmount) của đơn Completed, nhóm theo OrderDate (ngày đặt, không phải ngày nhận). Không cần bảng báo cáo. Nếu cần doanh thu theo ngày nhận thì bổ sung CompletedAt sau khi duyệt.
- TC-01/09: login, role, quyền sở hữu; TC-02: danh mục/sản phẩm; TC-03/04: một đơn nhiều dòng, trừ kho một lần; TC-05: thiếu kho rollback, thử hai khách tranh cùng sản phẩm; TC-06/10: không hủy, không Admin tạo đơn; TC-07/08: MQTT và đọc lại SQL; TC-11: thanh toán thất bại không tạo đơn. Bổ sung test giá/tên thay đổi không làm đổi lịch sử, UQ giỏ, trạng thái không nhảy bước.

## 6. Quyết định thiết kế và giới hạn
Giữ đúng 7 bảng SRS. Không thêm Stores, Inventory, Payments, Notifications, Shipping, bảng ảnh sản phẩm hoặc audit log. Độ dài chuỗi, kiểu tiền, giờ máy SQL, unique danh mục, unique sản phẩm trong từng giỏ/đơn, NO ACTION, cách tính doanh thu và tạo giỏ khi cần là đề xuất thiết kế gốc. Không lưu thông báo offline; đọc lại trạng thái đơn. Phần triển khai M03–M06 và quyết định ADO.NET hiện hành được ghi tại Implementation-Plan/Log; không dùng nhận định cũ "chưa kiểm thử" làm trạng thái hiện tại.
