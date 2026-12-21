# SRS rút gọn — Single-Store Supermarket System

**Phiên bản:** 1.0 — chốt phạm vi MVP  
**Ngày:** 24/11/2026  
**Mô hình:** Phương án B, một siêu thị, Customer + Admin  
**Dự án tham khảo:** https://github.com/Sm3th/SupermarketPos

## 1. Mục tiêu
Xây dựng ứng dụng desktop quản lý và bán hàng cho **một siêu thị**, tham khảo ý tưởng SupermarketPos. Customer có thể tự đặt hàng, Admin quản lý sản phẩm và xử lý đơn. Demo trong một máy hoặc mạng LAN tin cậy. Không triển khai Internet công khai, màn hình thu ngân và Admin tạo đơn trực tiếp.

## 2. Công nghệ và giới hạn
- WPF / XAML / C# / MVVM cho giao diện desktop.
- Entity Framework Core + SQL Server cho dữ liệu.
- MQTTnet + MQTT broker cho thông báo đơn mới đến Admin và trạng thái đơn đến Customer.
- Không làm ASP.NET Core Web API trong MVP. Truy cập SQL Server trực tiếp chỉ phù hợp demo nội bộ tin cậy; phải kiểm soát quyền kết nối, không dùng tài khoản DB đặc quyền trong ứng dụng.

## 3. Vai trò
- **Customer:** tài khoản tạo sẵn, đăng nhập, đăng xuất, xem hàng, giỏ hàng, đặt hàng, xem lịch sử.
- **Admin:** tài khoản tạo sẵn, đăng nhập, đăng xuất, quản lý sản phẩm, tồn kho, đơn hàng, thống kê.
- Chỉ có một siêu thị; không có Seller riêng theo từng cửa hàng.

## 4. Yêu cầu chức năng (MVP)
| Mã | Vai trò | Yêu cầu | Kiểm tra nghiệm thu |
|---|---|---|---|
| FR-01 | Customer | Đăng nhập, đăng xuất bằng tài khoản tạo sẵn | Đăng nhập đúng vai trò; sai thông tin bị từ chối; không có chức năng đăng ký |
| FR-02 | Admin | Đăng nhập, đăng xuất bằng tài khoản có sẵn | Tài khoản Admin truy cập đúng màn hình quản trị |
| FR-03 | Customer | Xem, tìm kiếm sản phẩm theo tên/danh mục | Danh sách phản ánh sản phẩm đang bán |
| FR-04 | Customer | Thêm, cập nhật, xóa sản phẩm trong giỏ | Tổng tiền và số lượng cập nhật đúng |
| FR-05 | Customer | Đặt hàng, thanh toán mô phỏng | Tạo một đơn và trừ tồn kho đúng một lần |
| FR-06 | Customer | Xem lịch sử và trạng thái đơn | Chỉ xem được đơn của chính mình |
| FR-07 | Admin | Thêm, sửa, ẩn sản phẩm; cập nhật tồn kho | Dữ liệu lưu SQL Server, không xóa lịch sử đơn |
| FR-12 | Admin | Quản lý danh mục | Thêm, sửa danh mục; không xóa danh mục đang được tham chiếu |
| FR-08 | Admin | Xem, xác nhận và hoàn thành đơn | Trạng thái đơn thay đổi hợp lệ |
| FR-09 | Admin | Xem thống kê đơn hàng, doanh thu cơ bản | Số liệu tính từ đơn hàng đã lưu |
| FR-10 | Hệ thống | MQTT thông báo đơn mới đến Admin | Admin nhận thông báo khi online |
| FR-11 | Hệ thống | MQTT thông báo đổi trạng thái đến Customer | Customer liên quan nhận thông báo khi online |

## 5. Quy tắc nghiệp vụ
- BR-01: Một siêu thị, một tập sản phẩm và một kho logic; không có tách đơn theo cửa hàng.
- BR-02: Mỗi lần checkout thành công tạo **một** `Order` với nhiều `OrderItems`.
- BR-03: Kiểm tra tồn kho, tạo đơn, trừ tồn kho trong **cùng transaction SQL**; nếu bất kỳ sản phẩm nào thiếu hàng, rollback toàn bộ; không cho tồn kho âm.
- BR-04: Admin xác nhận đơn không trừ tồn kho lần nữa.
- BR-05: Customer không được hủy đơn sau khi đặt thành công. Admin cũng không được hủy/từ chối; không triển khai hoàn kho hoặc hoàn tiền do hủy đơn.
- BR-06: Thanh toán mô phỏng, không thu tiền thật; thanh toán mô phỏng thành công trước khi tạo đơn; thất bại thì không tạo đơn.
- BR-07: SQL Server là nguồn dữ liệu chính. MQTT chỉ truyền thông báo; mất kết nối MQTT không được làm mất đơn; ứng dụng đọc lại dữ liệu khi kết nối lại.
- BR-08: Customer chỉ được xem/sửa dữ liệu thuộc tài khoản mình; Admin mới được quản lý sản phẩm, tồn kho và trạng thái đơn.
- BR-09: Giá và tên sản phẩm tại thời điểm mua được chụp vào `OrderItems`, tránh thay đổi lịch sử khi Admin sửa sản phẩm.

- BR-10: Cả Customer và Admin chỉ đăng nhập bằng tài khoản tạo sẵn; không tự đăng ký. Đề xuất khởi tạo tài khoản bằng seed data, mật khẩu được băm có salt; Username duy nhất. Không triển khai quên mật khẩu hoặc xác thực email trong MVP (đề xuất).
- BR-11 (quyết định M09, 16/12/2026): Khi xác nhận Checkout, nếu giá, tồn kho hoặc nội dung giỏ thay đổi so với dữ liệu Customer vừa xem, dừng đặt hàng và yêu cầu xem/xác nhận lại dữ liệu mới. Không âm thầm thay nội dung đã xác nhận, không tự giảm số lượng. Quyết định này thay hành vi tự tiếp tục của UI Q27 cũ.

## 6. Trạng thái đơn đề xuất
`Pending → Confirmed → Completed`. Không có trạng thái hủy hoặc từ chối.

## 7. Database sơ bộ (7 bảng)
| Bảng | Cột quan trọng (dự kiến) | Quan hệ |
|---|---|---|
| Users | UserId PK, Username UNIQUE, PasswordHash, FullName, Role | 1-n Orders; 1-0..1 Carts |
| Categories | CategoryId PK, Name | 1-n Products |
| Products | ProductId PK, CategoryId FK, Name, Price, StockQuantity, IsActive | n-1 Categories; 1-n CartItems/OrderItems |
| Carts | CartId PK, UserId FK UNIQUE | 1-n CartItems |
| CartItems | CartItemId PK, CartId FK, ProductId FK, Quantity | n-1 Carts/Products |
| Orders | OrderId PK, UserId FK, OrderDate, TotalAmount, Status, PaymentStatus | 1-n OrderItems |
| OrderItems | OrderItemId PK, OrderId FK, ProductId FK, ProductNameSnapshot, UnitPrice, Quantity | n-1 Orders/Products |

Lưu ý: Không cần bảng `Stores` hay `Inventory` riêng trong MVP. `Products.StockQuantity` đại diện tồn kho. Các trường audit, cách lưu thông báo sẽ được xác định khi thiết kế chi tiết.

## 8. Giao diện tối thiểu
1. Login chung cho Customer và Admin; điều hướng theo Role.
2. Customer Product Catalog.
3. Customer Cart / Checkout.
4. Customer Order History.
5. Admin Product & Inventory Management.
6. Admin Order Management.
7. Admin Dashboard (đơn giản).

## 9. Phi chức năng
- Không lưu mật khẩu dạng plaintext; hash mật khẩu có salt bằng thư viện phù hợp.
- Ràng buộc số lượng > 0, giá >= 0, tồn kho >= 0; xử lý nhập liệu sai.
- Transaction và cơ chế đồng thời chống overselling.
- Dữ liệu tồn tại sau khi đóng/mở ứng dụng.
- Thông báo MQTT không quyết định tính thành công của đơn hàng.
- Demo trên một máy hoặc LAN tin cậy; không coi đây là thiết kế bảo mật production.

## 10. Ngoài phạm vi
Đăng ký tài khoản cho mọi vai trò, hủy đơn bởi Customer hoặc Admin, hoàn tiền do hủy đơn, nhiều cửa hàng/Seller, tách đơn đa cửa hàng, giao hàng tích hợp, thanh toán thật, mã giảm giá, đánh giá, chat, hệ thống báo cáo nâng cao, triển khai Internet công khai, màn hình thu ngân và Admin tạo đơn trực tiếp.

## 11. Test nghiệm thu tối thiểu
- TC-01: Customer và Admin đăng nhập bằng tài khoản tạo sẵn, điều hướng đúng vai trò, từ chối mật khẩu sai; đăng xuất được; không có màn hình đăng ký.
- TC-02: Admin thêm sản phẩm; Customer xem được.
- TC-03: Customer thêm hai sản phẩm vào giỏ và checkout thành công → một đơn, hai dòng chi tiết.
- TC-04: Đặt thành công trừ kho ngay; xác nhận không trừ lần hai.
- TC-05: Không đủ kho → không tạo đơn và không thay đổi tồn kho.
- TC-06: Customer không thể hủy đơn ở bất kỳ trạng thái nào sau checkout; tồn kho không đổi khi thử hủy.
- TC-07: Admin nhận MQTT đơn mới; Customer nhận MQTT đổi trạng thái.
- TC-08: Ngắt MQTT rồi mở lại → dữ liệu đơn vẫn truy xuất được từ SQL Server.
- TC-09: Customer không truy cập chức năng quản trị và không xem đơn người khác.

## 12. Vấn đề còn cần xác nhận trước khi khóa v1.0
1. Customer không được hủy sau khi đặt thành công. **Đã chốt.**
2. Admin cũng không được hủy/từ chối đơn? **Đã chốt: Có.**
3. Thanh toán mô phỏng thành công trước khi tạo đơn, thất bại thì không tạo đơn? **Đã chốt: Có.**
4. Có cần lưu địa chỉ giao hàng/số điện thoại, hay chỉ mô phỏng nhận tại quầy? **Đã chốt: nhận tại quầy, không cần địa chỉ giao hàng.**
5. Có cần màn hình thu ngân trực tiếp (Admin tạo hóa đơn), hay chỉ Customer tự đặt? **Đã chốt: A — chỉ Customer tự đặt hàng, Admin không tạo hóa đơn tại quầy.**

6. Ngôn ngữ giao diện: **Tiếng Việt (đã chốt)**. Đề xuất VNĐ, dd/MM/yyyy, tên định danh code tiếng Anh.

## 13. Kế hoạch tiếp theo
1. Hoàn thành chốt phạm vi SRS v1.0; chuyển sang thiết kế ERD.
2. Vẽ ERD 7 bảng với PK/FK, ràng buộc.
3. Liệt kê màn hình và luồng đặt hàng và nhận tại quầy.
4. Tạo solution WPF, cấu hình EF Core + SQL Server.
5. Lập trình theo module, sau đó tích hợp MQTT.

## 14. Nhật ký thay đổi
- CR-001: Trừ tồn kho ngay khi đặt hàng thành công.
- CR-002: Rút gọn MVP, bỏ Web API.
- **CR-003 (24/11/2026): Chuyển Multi-Store sang Single-Store Supermarket System (phương án B); bỏ `Stores`, tách đơn đa cửa hàng và Seller riêng; dùng Admin quản lý một siêu thị.**

**Trạng thái:** SRS v1.0 — chốt phạm vi nghiệp vụ.


### Lịch sử thay đổi v0.7
- CR-005 (24/11/2026): Bỏ đăng ký cho cả Customer và Admin; tài khoản tạo sẵn. Giữ 7 bảng. Các quyết định còn mở ở mục 12 không thay đổi.

### Lịch sử thay đổi v0.8
- CR-006: Không hủy/từ chối đơn ở cả hai vai trò; thanh toán mô phỏng trước khi tạo đơn; nhận tại quầy; giao diện tiếng Việt.
- Câu 5 còn mở: A chỉ Customer tạo đơn; B bổ sung thu ngân Admin, có thể bán cho khách không tài khoản (đề xuất nghiệp vụ).
- Nghiệm thu bổ sung: thanh toán thất bại không tạo đơn/trừ kho; Admin không hủy đơn; giao diện tiếng Việt; nhận tại quầy không yêu cầu địa chỉ giao hàng.

### Lịch sử thay đổi v1.0 — CR-007
- Chọn A: chỉ Customer tạo đơn, Admin xử lý đơn; không có màn hình thu ngân.
- TC-10: Admin không có chức năng tạo đơn hoặc hủy đơn; Customer nhận hàng tại quầy.
- TC-11: Thanh toán mô phỏng thất bại không tạo đơn hoặc trừ kho.
- Các mặc định thiết kế: seed data, không quên mật khẩu, VNĐ, dd/MM/yyyy, định danh tiếng Anh, quản lý danh mục cơ bản. Đây là đề xuất triển khai, có thể điều chỉnh.
