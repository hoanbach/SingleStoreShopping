# Design Review — Aurafarming Store

- Project: SingleStoreSupermarket
- Bước: 2.9.1–2.9.6
- Phiên bản: v1.0 — 04/12/2026
- Trạng thái: rà soát logic và quyết định nghiệp vụ đã duyệt; cho phép bắt đầu 3.1 có điều kiện. SQL/SRS cuối chưa kiểm chứng; chưa kết luận toàn bộ System Design PASS.

## 1. Cơ sở và giới hạn

Đã đọc trực tiếp UI-Design-v1.3/UI-Design.md (v1.3), Software-Structure.md (v1.0), MQTT-Design-v0.1.md (nháp). Đối chiếu các quyết định Q01–Q35 và xác nhận bước 2.8.3–2.8.8 trong hội thoại. Truy xuất được trích đoạn SRS v0.8 và tóm tắt thiết kế trước đây: 7 bảng, trạng thái Pending/Confirmed/Completed, thanh toán mô phỏng thành công trước tạo đơn; không hủy. Chưa mở được nguyên văn SRS cuối, System-Architecture, Database-Design, Database-Implementation hoặc SQL scripts 01–04; chưa kiểm tra GitHub. Người dùng báo cáo đã tạo 7 bảng, seed, 11 constraint tests PASS và kiểm tra transaction ở 2.5; không phải kết quả chạy lại hiện tại. Không sửa tài liệu nguồn, DB hoặc mã nguồn.

## 2. Review yêu cầu và truy vết

| Nhóm | Quyết định | Thành phần | Kết quả logic |
|---|---|---|---|
| A Q01–03 | Một app, resize, logout xóa session | Login, MainWindow, Shell, AuthService, UserSession | Phù hợp |
| B Q04–06 | Completed, tồn 1–4, hôm nay/7/30 | Dashboard, StatisticsService | Đã duyệt DR-02: ngày đặt hàng, chỉ Completed |
| C Q07–13 | Dialog Add/Edit, cảnh báo bán dưới giá nhập, ngừng bán, số nguyên, ảnh tùy chọn, cập nhật kho hai cách, dialog danh mục | Product/CategoryService, ProductFormDialog | Phù hợp logic; kiểm tra schema |
| D Q14–17 | Pending → Confirmed → Completed, không nhảy/lùi, nhận tại quầy, mã đơn | OrderService, Admin OrderDetail | Đã duyệt DR-01: xác nhận kết quả khi giao hàng, không thanh toán lần hai |
| E Q18–23 | 3 mục sidebar, không yêu thích, danh mục trong mua sắm, hết hàng vẫn hiển thị, dialog chi tiết, thêm nhanh 1 | CustomerShell, Shopping, ProductDetail, CartService | Phù hợp |
| F Q24–31 | Không coupon, checkout toàn giỏ, giỏ SQL theo tài khoản, nút Đặt hàng, mở chi tiết, thông tin từ tài khoản, mô phỏng lúc đặt | Cart/CheckoutService, Checkout, CartRepository | Q26 nhất quán; quyết định M09 16/12/2026 thay Q27: dữ liệu đổi phải xem/xác nhận lại |
| G Q32–33 | Ẩn UI MQTT, chỉ đơn mới và đổi trạng thái | Messaging (sau) | Nháp MQTT cũ vượt phạm vi |
| H Q34–35 | UI linh hoạt, cập nhật tài liệu khi thay đổi đáng kể | Resources, Shared | Phù hợp |

Không thêm đăng ký, đa cửa hàng, giao tận nhà, thanh toán thật, hủy đơn hoặc coupon/yêu thích. Q26 v1.3 thay thế các bản cũ lưu RAM. Session RAM và giỏ SQL là hai đối tượng khác nhau.

## 3. Review Database và Transaction

7 bảng logic: Users, Categories, Products, Carts, CartItems, Orders, OrderItems; tương ứng 7 Model đã duyệt. Không đề xuất thêm/bỏ bảng trước khi đọc schema. Đối chiếu PK/FK, username unique, một giỏ hoạt động theo tài khoản, không trùng sản phẩm trong giỏ, số lượng nguyên dương, tồn không âm, giá hợp lệ, trạng thái kinh doanh và đơn, ảnh tùy chọn, thông tin nhận hàng, snapshot giá/tên sản phẩm, thanh toán và mốc ngày. Tên cột chưa xác nhận từ DDL. Không xóa danh mục có sản phẩm kể cả ngừng bán.

```mermaid
flowchart TD
 A[Customer xác nhận] --> B[SQL transaction: đọc giỏ và dữ liệu hiện hành]
 B --> C{Hợp lệ và đủ tồn?}
 C -->|Có| D[Tạo đơn và chi tiết, ghi kết quả mô phỏng]
 D --> E[Trừ tồn có điều kiện]
 E --> F[Xóa chi tiết giỏ đã đặt]
 F --> G[Commit]
 G --> H[Thông báo thành công và mở chi tiết]
 C -->|Không| I[Rollback và giữ giỏ]
 D -->|Lỗi| I
 E -->|Lỗi| I
 F -->|Lỗi| I
```

Cùng connection/transaction; kiểm tra số dòng cập nhật, khóa hoặc cập nhật có điều kiện để chống overselling; không xóa nhầm giỏ chỉnh sửa đồng thời. Chỉ báo thành công sau commit; chống nhấn lặp và kiểm tra kết quả giao dịch không rõ khi mất kết nối trước retry. Không trừ tồn khi thêm giỏ. Quyết định M09 16/12/2026 thay Q27 cũ: giá/tồn/nội dung giỏ thay đổi phải dừng và yêu cầu Customer xem/xác nhận lại. Thiếu tồn/ngừng bán giữ giỏ, không tự giảm số lượng. Lỗi MQTT không rollback đơn đã commit.

## 4. Review UI và kiến trúc

UI v1.3 ưu tiên hơn mockup cũ: bỏ panel sửa, yêu thích, coupon, mã nhận hàng riêng và UI MQTT. 16 ảnh là tham chiếu, không phải xác nhận UI đã build. Một MainWindow, 2 Shell, ContentControl + UserControl + DataTemplate, DialogService; logout xóa session/cache nhưng giữ giỏ SQL. Kiểm tra quyền và sở hữu tại service, không chỉ ẩn nút. Resources tập trung, resize, tiếng Việt, trạng thái loading/error/empty.

Project reference: WPF → Core, WPF → Infrastructure tại composition root; Infrastructure → Core; Core không tham chiếu WPF/Infrastructure. Tests tham chiếu Core, thêm Infrastructure khi kiểm thử tích hợp. 6 Service nghiệp vụ, UserSession hỗ trợ; Repository thực hiện SQL, Core giữ interface. CheckoutRepository/StatisticsRepository và NavigationStore có thể gộp nếu đủ dùng (đề xuất). Không cần Backend API riêng cho demo LAN có kiểm soát; client kết nối DB trực tiếp không phải ranh giới bảo mật cho Internet. Dùng quyền SQL tối thiểu, truy vấn tham số, không commit bí mật, không lưu mật khẩu plaintext hoặc trong session. Kiểm tra phương án hash mật khẩu thực tế trước login; không coi role UI là bảo mật DB.

## 5. Phát hiện và phương án xử lý

| ID | Mức | Phát hiện | Đề xuất / hành động | Trạng thái |
|---|---|---|---|---|
| DR-01 | Cao | Q16/Q31: thời điểm xác nhận thanh toán | Mô phỏng một lần lúc checkout; Admin xác nhận đã giao và kết quả đã thanh toán, không thanh toán lần hai | Đã duyệt 04/12/2026 |
| DR-02 | Trung bình | Q04/Q06: mốc ngày doanh thu | Chỉ đơn Completed, lọc theo ngày đặt hàng; ghi nhãn đúng | Đã duyệt 04/12/2026 |
| DR-03 | Thấp hiện tại | MQTT v0.1 đề xuất EVT-03/04/05 ngoài Q33 | Chỉ EVT-01 OrderCreated và EVT-02 OrderStatusChanged; cập nhật nháp khi quay lại 2.7 | Quyết định Q33 đã duyệt; tài liệu cũ chưa sửa |
| DR-04 | Cao | Không có DDL/script hiện hành để xác minh ánh xạ | Đọc 01–04 ở repo trước viết repository; xác minh constraint, thanh toán, snapshot, quyền và transaction | Chưa kiểm chứng |
| DR-05 | Cao | Cạnh tranh tồn kho, checkout trùng, rollback | Test hai kết nối SQL, lỗi giữa transaction, double click/retry; kiểm tra giỏ còn nguyên nếu lỗi | Chưa chạy |
| DR-06 | Cao | Xác thực, quyền và sở hữu dữ liệu | Kiểm tra hash mật khẩu, truy vấn tham số, SQL permissions, session và không truy cập giỏ/đơn người khác | Chưa kiểm chứng |
| DR-07 | Trung bình | SDK/NuGet chưa chọn | Kiểm tra Visual Studio và dotnet --list-sdks ở 3.1, chọn target tương thích | Hoãn 3.1 |
| DR-08 | Thấp | Mockup cũ khác đặc tả | Ưu tiên UI v1.3, không cần sửa ảnh ngay | Đã có quy tắc |

## 6. MQTT (hoãn)

Nháp v0.1 mục 3 có 5 event đề xuất, mục 5 còn publish ProductStockChanged. Q33 mới chỉ cho phép hai event. SQL Server là nguồn dữ liệu chính; chỉ publish sau commit; nhận event để reload dữ liệu, không lặp thao tác ghi; lỗi broker không hủy đơn. Khi chưa MQTT dùng reload khi mở trang hoặc Refresh. Topic, ACL, QoS, reconnect và bảo mật sẽ thiết kế ở 2.7; không coi là hoàn thành.

## 7. Acceptance checklist — chưa chạy

| ID | Tình huống | Kỳ vọng |
|---|---|---|
| T01 | Login đúng/sai, đổi role | Shell đúng hoặc báo lỗi |
| T02 | Customer thử xem đơn/giỏ người khác | Bị từ chối |
| T03 | Logout/login lại, đổi tài khoản | Không lộ cache cũ, đúng giỏ SQL |
| T04 | Thêm/sửa/ngừng bán, ảnh thiếu | Đúng Q07–12; cảnh báo giá thấp |
| T05 | Xóa danh mục có sản phẩm | Bị từ chối |
| T06 | Hết hàng/ngừng bán | Hết hàng hiện nhưng khóa mua; ngừng bán không mua |
| T07 | Thêm trùng, sửa/xóa giỏ | Giỏ cập nhật đúng, không trừ tồn |
| T08 | Giá đổi, tồn vẫn đủ | Giá hiện hành, tổng đúng |
| T09 | Thiếu tồn hoặc mô phỏng thất bại | Không tạo đơn; giữ giỏ |
| T10 | Checkout thành công | Đơn/chi tiết đúng, trừ tồn, giỏ trống, mở chi tiết |
| T11 | Lỗi giữa transaction | Rollback toàn bộ |
| T12 | Hai khách tranh tồn | Không bán vượt tồn |
| T13 | Nhấn checkout lặp | Không tạo đơn/trừ kho lặp |
| T14 | Chuyển trạng thái sai | Từ chối; chỉ tuần tự |
| T15 | Giá sản phẩm đổi sau mua | Đơn cũ giữ snapshot |
| T16 | Dashboard | Completed, tồn 1–4, bộ lọc đúng mốc đã chốt |
| T17 | Resize/dialog/back | UI không mất session, đúng điều hướng |
| T18 | Broker tắt (sau tích hợp) | Đơn đã commit vẫn hợp lệ |

## 8. Kết luận và điều kiện chuyển bước

- [x] Review logic UI và software structure đã duyệt.
- [x] Xác định khác biệt MQTT cũ với Q33.
- [x] Ghi nhận rủi ro và kế hoạch kiểm thử.
- [x] Duyệt DR-01 và DR-02 (04/12/2026); không có yêu cầu bổ sung.
- [ ] Đối chiếu SRS cuối và SQL scripts thực tế (DR-04).
- [ ] Ghi nhận giới hạn demo và kế hoạch kiểm thử DR-05/06 trước code nghiệp vụ tương ứng.
- [x] Xác nhận baseline nghiệp vụ để chuẩn bị bước 3.1.
- [ ] Đóng toàn bộ các điểm kiểm chứng còn mở; chưa đánh dấu System Design PASS toàn phần.

Được phép bắt đầu 3.1 (khởi tạo solution/project); chưa coi review DB hoặc kiểm thử là PASS. Không cần thay DB nếu schema đáp ứng. Chưa cần chốt font/màu hoặc MQTT để khởi tạo project.

Lưu docs/02-System-Design/Design-Review.md. Bản v1.0 ghi nhận quyết định đã duyệt nhưng không xác nhận SQL PASS. Đồng bộ các tài liệu liên quan nếu có khác biệt; không thay các file nguồn bằng tài liệu review.


## 9. Quyết định chính thức và đồng bộ tài liệu

- DR-01: Thanh toán mô phỏng một lần khi Customer đặt hàng; Admin xác nhận kết quả thanh toán đã có và việc giao hàng khi khách nhận tại quầy. Không thanh toán lần hai. Luồng trạng thái Pending → Confirmed → Completed giữ nguyên.
- DR-02: Chỉ tính đơn hoàn tất theo ngày đặt hàng. Ví dụ đặt ngày 02/12, hoàn tất 04/12: sau khi hoàn tất, đơn được tính vào doanh thu ngày 02/12, không phải ngày 04/12. Số liệu lịch sử có thể thay đổi khi đơn cũ hoàn tất. Nhãn đề xuất: “Doanh thu đơn hoàn tất theo ngày đặt hàng”. Bộ lọc hôm nay/7/30 ngày dùng cùng mốc ngày đặt; quy ước ranh giới ngày và múi giờ kiểm tra khi triển khai.
- Ghi chú người dùng: Không.
- Hai quyết định mới thay thế mọi đề xuất trái ngược trong UI-Design v1.3 (mục 7 và ghi chú cuối) và Software-Structure v1.0 (quy tắc Dashboard và mục các điểm mở). Tài liệu này là bản ghi quyết định mới nhất. Cần đồng bộ các câu liên quan ở hai tài liệu khi cập nhật repository; không đổi 33 lựa chọn UI khác. SRS cuối chưa có để đối chiếu. MQTT vẫn hoãn theo Q33; không sửa nháp MQTT ở lượt này.

## 10. Danh sách kiểm chứng SQL bắt buộc

| Mã | Kiểm tra | Tiêu chí chấp nhận | Thời điểm |
|---|---|---|---|
| SQL-01 | DDL 7 bảng, tên cột, kiểu, null/default, PK/FK | Model và mapping khớp schema thật; không suy đoán tên cột | Trước viết Model/Repository |
| SQL-02 | Users, role và mật khẩu | Tài khoản duy nhất, quyền hợp lệ, xác thực hash và quyền SQL tối thiểu; không lộ bí mật | Trước Login |
| SQL-03 | Products/Categories | Tồn nguyên không âm, giá hợp lệ, trạng thái kinh doanh, ảnh tùy chọn, không xóa danh mục có sản phẩm | Trước quản lý sản phẩm |
| SQL-04 | Carts/CartItems | Giỏ đúng tài khoản, không trùng dòng sản phẩm, số lượng dương, giữ khi logout | Trước Cart |
| SQL-05 | Orders/OrderItems | FK, giá tại lúc mua, trạng thái hợp lệ, thông tin nhận hàng và cách biểu diễn thanh toán mô phỏng | Trước Checkout |
| SQL-06 | Transaction đặt hàng | Cùng transaction tạo đơn/chi tiết, trừ tồn, xóa giỏ; rollback toàn bộ nếu lỗi | Trước Checkout |
| SQL-07 | Đồng thời và retry | Không oversell, không tạo/trừ lặp, không xóa nhầm giỏ thay đổi đồng thời; thử hai kết nối | Trước nghiệm thu Checkout |
| SQL-08 | Thống kê DR-02 | Lọc đơn Completed theo cột ngày đặt thực tế, kiểm tra ranh giới hôm nay/7/30 ngày | Trước Dashboard |
| SQL-09 | Script 01–04 và SRS cuối | Đối chiếu nội dung gốc, chạy lại constraint tests và transaction trên DB kiểm thử; lưu kết quả | Trước code phụ thuộc và nghiệm thu |

Tất cả SQL-01–09: **chưa kiểm chứng trực tiếp trong lượt này**. Không đánh dấu PASS dựa trên tên bảng logic hoặc kết quả 11 tests người dùng báo cáo trước đó. Không chạy script tạo/xóa dữ liệu trên DB đang sử dụng nếu chưa kiểm tra tác động và sao lưu khi cần.

## 11. Chuẩn bị 3.1 — Khởi tạo Solution

Mục tiêu: tạo bộ khung build được, chưa lập trình nghiệp vụ hoặc kết nối DB. Kiểm tra repository hiện tại trước, tái sử dụng solution/project nếu đã tồn tại.

```powershell
git status
git branch --show-current
Get-ChildItem -Force
dotnet --info
dotnet --list-sdks
Get-ChildItem -Recurse -File -Include *.sln,*.slnx,*.csproj | Select-Object FullName
```

Kiểm tra Visual Studio (Help > About Microsoft Visual Studio), workload .NET desktop development trong Visual Studio Installer. Chọn một target .NET còn hỗ trợ, tương thích SDK và Visual Studio của máy; WPF dùng target Windows, các thư viện/test dùng target .NET tương thích. Chưa chốt phiên bản vì chưa biết môi trường thực tế.

| Project | Template | Vị trí |
|---|---|---|
| Supermarket.WPF | WPF Application (.NET) | src/Supermarket.WPF |
| Supermarket.Core | Class Library (.NET) | src/Supermarket.Core |
| Supermarket.Infrastructure | Class Library (.NET) | src/Supermarket.Infrastructure |
| Supermarket.Tests | Test Project (xUnit đề xuất) | tests/Supermarket.Tests |

Solution ở root repository; giữ docs/database, không tạo thêm repository lồng nhau. Hướng reference: WPF → Core, Infrastructure; Infrastructure → Core; Tests → Core (thêm Infrastructure khi integration test). Startup project: WPF. Có thể thêm reference ngay sau tạo project hoặc ở 3.2 theo kế hoạch. Chưa cần MQTT/NuGet nghiệp vụ ở 3.1.

Điều kiện hoàn thành 3.1 (chưa thực hiện):

- [ ] Kiểm tra SDK, Visual Studio, workload và chọn target tương thích.
- [ ] Kiểm tra solution/project hiện có, không ghi đè.
- [ ] Có một solution chứa đủ bốn project đúng vị trí.
- [ ] Build solution không lỗi; chạy cửa sổ WPF mặc định.
- [ ] Git status không chứa bí mật, bin/obj hoặc .vs; giữ tài liệu và SQL script hiện có.
- [ ] Commit bộ khung và ghi nhận kết quả thực tế.

## 12. Nhật ký phiên bản

| Phiên bản | Ngày | Thay đổi |
|---|---|---|
| v0.1 | 04/12/2026 | Review logic, phát hiện DR-01–08 và đề xuất xử lý |
| v1.0 | 04/12/2026 | Chốt DR-01/02, ghi rõ SQL chưa kiểm chứng và điều kiện chuyển 3.1 |
