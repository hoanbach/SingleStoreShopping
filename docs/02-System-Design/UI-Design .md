# UI/UX Design — Aurafarming Store

> Dự án: SingleStoreSupermarket | Bước 2.6 | UI Design Baseline v1.3 | 04/12/2026

Trạng thái: 35 quyết định Q01–Q35 đã được người dùng xác nhận; bản thiết kế cơ sở cập nhật theo Sources ngày 04/12/2026 và quyết định Q26 mới; được phép điều chỉnh trong quá trình phát triển. Tài liệu mô tả 16 ảnh nguồn, không xác nhận các chức năng đã được lập trình hoặc kiểm thử.

## 0. Đối chiếu nguồn cập nhật

- Kiểm tra 16 ảnh thuộc Sources: 1 Login, 9 Admin, 6 Customer. So với gói v1.1, 15 ảnh còn lại trùng nội dung byte; ADM-02 được thay bằng bản WEBP mới không có panel bên phải.
- ADM-02-F vẫn có panel cũ; các ảnh Customer và các ảnh khác vẫn là tham chiếu, có thể chứa thành phần ngoài phạm vi đã duyệt.
- Không chỉnh sửa ảnh. Q26 được người dùng thay đổi trong v1.3; 34 quyết định còn lại giữ nguyên. Nội dung triển khai đã duyệt được ưu tiên khi ảnh và yêu cầu khác nhau.
- Các đề xuất kỹ thuật chưa duyệt, bao gồm cách diễn giải Q16/Q31, vẫn giữ trạng thái đề xuất; chưa xác minh SRS/schema SQL mới nhất.

## 1. Mục tiêu và phạm vi

Ứng dụng mua sắm siêu thị một cửa hàng, WPF/C#/XAML, MVVM + Layered Architecture. SQL Server là nguồn dữ liệu chính; MQTT tạm hoãn. Giao diện tiếng Việt, thương hiệu Aurafarming Store, slogan “Shop smart, live better”. Admin và Customer dùng tài khoản được cấp sẵn; không đăng ký. Thanh toán mô phỏng, nhận tại quầy, không hủy sau đặt thành công; trừ tồn kho khi giao dịch đặt hàng thành công.

## 2. Danh mục ảnh và View dự kiến

| ID | Nhóm | Màn hình/trạng thái | View dự kiến |
|---|---|---|---|
| LOG-01 | Login | [Đăng nhập](UI-Assets/Login/login.webp) | `LoginView` |
| ADM-01 | Admin | [Dashboard có dữ liệu](UI-Assets/Admin/ADM-01%20Dashboard.png) | `DashboardView` |
| ADM-01-E | Admin | [Dashboard chưa có dữ liệu](UI-Assets/Admin/ADM-01%20%C2%B7%20Dashboard%20ch%C6%B0a%20c%C3%B3%20d%E1%BB%AF%20li%E1%BB%87u.png) | `DashboardView` |
| ADM-02 | Admin | [Sản phẩm và tồn kho](UI-Assets/Admin/ADM-02%20%C2%B7%20Qu%E1%BA%A3n%20l%C3%BD%20s%E1%BA%A3n%20ph%E1%BA%A9m.webp) | `ProductManagementView` |
| ADM-02-F | Admin | [Lọc danh mục đang mở](UI-Assets/Admin/ADM-02%20%C2%B7%20L%E1%BB%8Dc%20danh%20m%E1%BB%A5c%20%28%C4%91ang%20m%E1%BB%9F%29.png) | `ProductManagementView` |
| ADM-03 | Admin | [Quản lý đơn hàng](UI-Assets/Admin/ADM-03%20%C2%B7%20Qu%E1%BA%A3n%20l%C3%BD%20%C4%91%C6%A1n%20h%C3%A0ng.png) | `OrderManagementView` |
| ADM-04 | Admin | [Chi tiết đơn hàng](UI-Assets/Admin/ADM-04%20%C2%B7%20Chi%20ti%E1%BA%BFt%20%C4%91%C6%A1n%20h%C3%A0ng.png) | `Admin.OrderDetailView` |
| ADM-D01-A | Admin | [Dialog thêm sản phẩm](UI-Assets/Admin/ADM-D01%20%C2%B7%20Th%C3%AAm%20s%E1%BA%A3n%20ph%E1%BA%A9m.png) | `ProductFormDialog` |
| ADM-D01-B | Admin | [Dialog sửa sản phẩm](UI-Assets/Admin/ADM-D01%20%C2%B7%20S%E1%BB%ADa%20s%E1%BA%A3n%20ph%E1%BA%A9m.png) | `ProductFormDialog` |
| ADM-D02 | Admin | [Dialog quản lý danh mục](UI-Assets/Admin/ADM-D02%20Qu%E1%BA%A3n%20l%C3%BD%20danh%20m%E1%BB%A5c.png) | `CategoryManagementDialog` |
| CUS-01 | Customer | [Mua sắm](UI-Assets/Customer/Shopping.webp) | `ShoppingView` |
| CUS-D01 | Customer | [Chi tiết sản phẩm](UI-Assets/Customer/ProductDetail.webp) | `ProductDetailDialog` |
| CUS-02 | Customer | [Giỏ hàng](UI-Assets/Customer/Cart.webp) | `CartView` |
| CUS-D02 | Customer | [Xác nhận đặt hàng](UI-Assets/Customer/CheckOut.webp) | `CheckoutDialog` |
| CUS-03 | Customer | [Lịch sử đơn hàng](UI-Assets/Customer/OrderHistory.webp) | `OrderHistoryView` |
| CUS-04 | Customer | [Chi tiết đơn hàng](UI-Assets/Customer/OrderDetail.webp) | `Customer.OrderDetailView` |

Tên View là đề xuất, không phải class đã tồn tại, ngoại trừ tên ProductFormDialog đã được duyệt. Các ảnh là mockup tham chiếu; quyết định đã duyệt có ưu tiên cao hơn nội dung ảnh cũ. Hai trạng thái Dashboard, hai trạng thái quản lý sản phẩm và hai chế độ form thêm/sửa có thể tái sử dụng View.

## 3. Đặc tả giao diện theo ảnh nguồn

### LOG-01 — Đăng nhập

![Đăng nhập](UI-Assets/Login/login.webp)

- **Thành phần quan sát được:** Hai vùng: ảnh quầy rau và thông điệp thương hiệu bên trái; logo, lời chào, tên đăng nhập, mật khẩu, icon hiện/ẩn mật khẩu, nút Đăng nhập và hướng dẫn liên hệ quản trị viên bên phải.
- **Hành vi triển khai dự kiến:** Một ứng dụng WPF, xác thực và chuyển Shell theo quyền; báo lỗi khi thất bại. Hỗ trợ thu nhỏ/phóng to cửa sổ; đăng xuất quay về Login và xóa phiên, không xóa giỏ hàng đã lưu trong SQL Server.
- **View dự kiến:** `LoginView`.

### ADM-01 — Dashboard có dữ liệu

![Dashboard có dữ liệu](UI-Assets/Admin/ADM-01%20Dashboard.png)

- **Thành phần quan sát được:** Biểu đồ doanh thu theo ngày, bộ lọc Hôm nay/7 ngày/30 ngày, doanh thu đơn hoàn tất, tổng đơn, đơn chờ xử lý, sản phẩm đang bán, cảnh báo tồn kho dưới 5, sản phẩm bán chạy và đơn gần đây.
- **Hành vi triển khai dự kiến:** Đổi kỳ Hôm nay/7 ngày/30 ngày; doanh thu chỉ tính đơn hoàn tất; cảnh báo sắp hết với tồn kho 1–4; hết hàng là 0. Xem đơn gần đây hoặc xem tất cả.
- **View dự kiến:** `DashboardView`.

### ADM-01-E — Dashboard chưa có dữ liệu

![Dashboard chưa có dữ liệu](UI-Assets/Admin/ADM-01%20%C2%B7%20Dashboard%20ch%C6%B0a%20c%C3%B3%20d%E1%BB%AF%20li%E1%BB%87u.png)

- **Thành phần quan sát được:** Biểu đồ trống, doanh thu và số đơn bằng 0, thông báo chưa có đơn hàng/bán hàng, số sản phẩm đang bán và cảnh báo tồn kho vẫn có vùng riêng.
- **Hành vi triển khai dự kiến:** Hiển thị empty state theo dữ liệu thực tế, không dùng số liệu giả.
- **View dự kiến:** `DashboardView`.

### ADM-02 — Sản phẩm và tồn kho

![Sản phẩm và tồn kho](UI-Assets/Admin/ADM-02%20%C2%B7%20Qu%E1%BA%A3n%20l%C3%BD%20s%E1%BA%A3n%20ph%E1%BA%A9m.webp)

- **Thành phần quan sát được:** Ô tìm tên, lọc danh mục, bộ lọc tất cả/còn hàng/sắp hết/hết hàng, bảng tên, danh mục, giá nhập, giá bán, tồn kho, trạng thái, thao tác sửa; nút quản lý danh mục và thêm sản phẩm. Bản WEBP mới đã bỏ panel chỉnh sửa bên phải, bảng sản phẩm chiếm vùng nội dung chính.
- **Hành vi triển khai dự kiến:** Giữ bố cục mới không có panel bên phải. Tìm/lọc; mở ProductFormDialog ở Add/Edit, lưu hoặc hủy; cập nhật bảng sau khi lưu. Admin xem cả sản phẩm ngừng kinh doanh.
- **View dự kiến:** `ProductManagementView`.

**Đối chiếu implementation M06 (12/12/2026):** ADM-02 đã có tìm kiếm tự động 300 ms/Enter, một ComboBox “Tất cả danh mục”, bộ lọc tồn kho có số đếm từ dữ liệu theo tên và danh mục, bảng 7 cột và badge trạng thái. Giá nhập NULL hiển thị “—”; không tự thêm đơn vị tính vì schema không có cột tương ứng. Thanh nút kho/ngừng bán dưới bảng đã bỏ; mở Sửa để chỉnh tồn tuyệt đối bằng điều kiện tồn kỳ vọng và đổi trạng thái kinh doanh. ADM-D02 có thống kê thực, icon vector và nút Xóa chỉ sáng với danh mục trống. Các thay đổi này giữ nguyên mockup gốc và các quy tắc nghiệp vụ đã duyệt.

### ADM-02-F — Lọc danh mục đang mở

![Lọc danh mục đang mở](UI-Assets/Admin/ADM-02%20%C2%B7%20L%E1%BB%8Dc%20danh%20m%E1%BB%A5c%20%28%C4%91ang%20m%E1%BB%9F%29.png)

- **Thành phần quan sát được:** Dropdown danh mục và số sản phẩm theo danh mục, bảng sản phẩm và panel chỉnh sửa trong ảnh tham chiếu cũ. Ảnh này chỉ minh họa trạng thái mở bộ lọc; không dùng bố cục panel để triển khai.
- **Hành vi triển khai dự kiến:** Chọn danh mục và cập nhật kết quả; giữ các bộ lọc tương thích. Bỏ panel bên phải như ADM-02.
- **View dự kiến:** `ProductManagementView`.

### ADM-03 — Quản lý đơn hàng

![Quản lý đơn hàng](UI-Assets/Admin/ADM-03%20%C2%B7%20Qu%E1%BA%A3n%20l%C3%BD%20%C4%91%C6%A1n%20h%C3%A0ng.png)

- **Thành phần quan sát được:** Tìm theo mã đơn hoặc tên khách, lọc theo trạng thái, bảng mã đơn, khách, ngày đặt, số món, tổng tiền, trạng thái và nút Xem; banner đơn mới, chỉ báo MQTT.
- **ORD-01** tải danh sách từ SQL, tìm mã/tên khách, lọc trạng thái có số đếm, Làm mới và mở chi tiết. Mã đơn theo dạng #OrderId, số món là số dòng sản phẩm. Thông báo thời gian thực và chỉ báo MQTT thực hiện ở M11.
- **View** `Admin.OrderManagementView` tái sử dụng style bảng, badge và bộ lọc từ M09.

### ADM-04 — Chi tiết đơn hàng

![Chi tiết đơn hàng](UI-Assets/Admin/ADM-04%20%C2%B7%20Chi%20ti%E1%BA%BFt%20%C4%91%C6%A1n%20h%C3%A0ng.png)

- **Thành phần quan sát được:** Mã đơn, trạng thái, thời điểm đặt, bảng sản phẩm, đơn giá, số lượng, thành tiền, tổng tiền; thông tin khách và nhận tại quầy, mã nhận hàng; tiến trình và nút chuyển trạng thái kế tiếp.
- **ORD-01** hiển thị bảng hàng theo tên/giá snapshot, số lượng, tổng tiền, người nhận từ Users.FullName, nhận tại quầy bằng mã đơn và kết quả thanh toán đã ghi nhận. Nút cập nhật thực hiện từng bước Chờ xác nhận → Đã xác nhận → Đã hoàn tất qua dialog xác nhận. Hoàn tất khi đã giao hàng và xác nhận kết quả mô phỏng lúc đặt. Nếu trạng thái kỳ vọng đã thay đổi, tải lại và thông báo. Khi mất phản hồi, yêu cầu Làm mới trước thao tác tiếp.
- **View** `Admin.OrderDetailView` tái sử dụng OrderDetailResources, thumbnail và tiến trình từ M09. Hai cột cuộn độc lập ở cửa sổ thấp.

### ADM-D01-A — Dialog thêm sản phẩm

![Dialog thêm sản phẩm](UI-Assets/Admin/ADM-D01%20%C2%B7%20Th%C3%AAm%20s%E1%BA%A3n%20ph%E1%BA%A9m.png)

- **Thành phần quan sát được:** Tên, danh mục, giá nhập, giá bán, ảnh JPG/PNG (ảnh mẫu ghi tối đa 2 MB), tồn kho ban đầu, nút tăng/giảm, thông báo lỗi và cảnh báo bán dưới giá nhập, nút Hủy/Thêm.
- **Hành vi triển khai dự kiến:** Add Mode của ProductFormDialog, dùng chung ProductFormViewModel với Edit Mode. Tồn kho nguyên không âm; hỗ trợ nhập trực tiếp và tăng/giảm. Ảnh không bắt buộc, dùng ảnh mặc định. Cảnh báo giá bán dưới giá nhập nhưng cho phép lưu. Sản phẩm mới mặc định đang kinh doanh (đề xuất).
- **View dự kiến:** `ProductFormDialog`.

### ADM-D01-B — Dialog sửa sản phẩm

![Dialog sửa sản phẩm](UI-Assets/Admin/ADM-D01%20%C2%B7%20S%E1%BB%ADa%20s%E1%BA%A3n%20ph%E1%BA%A9m.png)

- **Thành phần quan sát được:** Thông tin có sẵn, đổi ảnh, danh mục, giá nhập/bán, tồn kho, lợi nhuận dự kiến, Hủy/Lưu thay đổi.
- **Hành vi triển khai dự kiến:** Edit Mode của ProductFormDialog, nạp dữ liệu sản phẩm; xác thực và lưu; hủy không lưu. Cho phép ngừng/khôi phục kinh doanh, không xóa cứng. Hỗ trợ nhập tồn kho mới và tăng/giảm; kết quả phải là số nguyên không âm. Cảnh báo giá bán dưới giá nhập; ảnh mặc định nếu thiếu.
- **View dự kiến:** `ProductFormDialog`.

### ADM-D02 — Dialog quản lý danh mục

![Dialog quản lý danh mục](UI-Assets/Admin/ADM-D02%20Qu%E1%BA%A3n%20l%C3%BD%20danh%20m%E1%BB%A5c.png)

- **Thành phần quan sát được:** Danh sách danh mục và số sản phẩm, thêm tên mới, sửa inline, Lưu/Hủy, xóa, Đóng; ghi chú chỉ xóa danh mục chưa có sản phẩm.
- **Hành vi triển khai dự kiến:** Thêm/sửa/xóa nếu thỏa ràng buộc SQL và nghiệp vụ; cập nhật dropdown danh mục.
- **View dự kiến:** `CategoryManagementDialog`.

### CUS-01 — Mua sắm

![Mua sắm](UI-Assets/Customer/Shopping.webp)

- **Thành phần quan sát được:** Banner thương hiệu, tìm kiếm, bộ lọc danh mục, thẻ sản phẩm gồm ảnh/tên/danh mục/đơn vị/giá/tồn kho/nút thêm giỏ; tóm tắt giỏ và nút Xem giỏ; icon trái tim và hồ sơ trong ảnh.
- **Hành vi triển khai dự kiến:** Tìm/lọc danh mục ngay tại Mua sắm; mở chi tiết bằng dialog; nút thêm nhanh thêm 1 sản phẩm và cập nhật giỏ đã lưu trong SQL Server ngay. Sản phẩm đang kinh doanh hết hàng vẫn hiển thị, khóa nút mua; sản phẩm ngừng kinh doanh không hiển thị. Bỏ yêu thích; không có trang hồ sơ hoặc danh mục riêng trong phạm vi sidebar đã duyệt.
- **View dự kiến:** `ShoppingView`.

### CUS-D01 — Chi tiết sản phẩm

![Chi tiết sản phẩm](UI-Assets/Customer/ProductDetail.webp)

- **Thành phần quan sát được:** Dialog ảnh lớn, tên, mã SP, danh mục, giá theo đơn vị, tồn kho, mô tả, bộ tăng giảm số lượng, Đóng/Thêm vào giỏ.
- **Hành vi triển khai dự kiến:** Chọn số lượng hợp lệ; thêm vào giỏ của tài khoản trong SQL Server; đóng dialog.
- **View dự kiến:** `ProductDetailDialog`.

### CUS-02 — Giỏ hàng

![Giỏ hàng](UI-Assets/Customer/Cart.webp)

- **Thành phần quan sát được:** Bảng ảnh, tên, tồn kho, đơn vị, đơn giá, số lượng, thành tiền, nút tăng/giảm/xóa; tóm tắt số sản phẩm, tạm tính, phí nhận tại quầy 0đ, tổng cộng, tiếp tục mua sắm, Thanh toán; ô mã giảm giá mờ.
- **Hành vi triển khai dự kiến:** Giỏ hàng lưu trong SQL Server theo tài khoản Customer (Q26 đã cập nhật); giữ khi chuyển trang, đăng xuất hoặc tắt ứng dụng; tải lại khi đăng nhập. Thêm, xóa và đổi số lượng cập nhật Database; chỉ thao tác giỏ của tài khoản hiện tại. Thêm vào giỏ không trừ tồn kho. Cập nhật giỏ và tổng tiền; đặt toàn bộ giỏ, không chọn từng món. Bỏ mã giảm giá, đổi nút Thanh toán thành Đặt hàng; mở dialog xác nhận.
- **View dự kiến:** `CartView`.

### CUS-D02 — Xác nhận đặt hàng

![Xác nhận đặt hàng](UI-Assets/Customer/CheckOut.webp)

- **Thành phần quan sát được:** Dialog danh sách sản phẩm, số lượng, thành tiền, tạm tính/tổng thanh toán, nhận tại quầy, thanh toán tại quầy, tổng số sản phẩm, Quay lại/Xác nhận đặt hàng; lưu ý không hủy sau thành công.
- **Hành vi hiện hành (quyết định M09, 16/12/2026):** Lấy tên người nhận từ tài khoản, không bịa điện thoại/địa chỉ ngoài DDL. Khi xác nhận, nếu giá/tồn/nội dung giỏ thay đổi thì dừng, thông báo, tải lại và yêu cầu Customer xem/xác nhận lại; không tự tiếp tục như Q27 cũ. Thiếu tồn/ngừng kinh doanh giữ giỏ để điều chỉnh. Thanh toán mô phỏng một lần cho mỗi yêu cầu; sau khi thành công, cùng SQL Transaction tạo Order Pending/Paid, OrderItems snapshot, trừ tồn và xóa đúng dòng giỏ; rollback nếu lỗi trước COMMIT. Chỉ báo thành công sau commit hoặc đối soát commit; kết quả chưa rõ chỉ được kiểm tra lại, không đặt lại tự động. Cập nhật giỏ và mở chi tiết chỉ đọc đúng chủ sở hữu. Dùng modal Window mặc định theo nền tảng hiện có, hai cột sản phẩm/thông tin đặt hàng, cuộn khi thấp. Thay nhãn thanh toán tại quầy trong ảnh bằng thanh toán mô phỏng lúc đặt; không hỗ trợ hủy sau thành công.
- **View dự kiến:** `CheckoutDialog`.

### CUS-03 — Lịch sử đơn hàng

![Lịch sử đơn hàng](UI-Assets/Customer/OrderHistory.webp)

- **Thành phần quan sát được:** Tìm mã đơn, bộ lọc tất cả/chờ xử lý/đã xác nhận/hoàn tất, bảng mã, ngày, số món, tổng tiền, trạng thái, nút xem chi tiết; theo dõi nhanh và thông báo.
- **CUS-03 trong M09** đọc danh sách của tài khoản hiện hành khi mở Lịch sử và bấm Làm mới. Hiện đơn mới nhất trước, mã theo dạng `#OrderId`, số món theo số dòng sản phẩm, tổng tiền và trạng thái đã lưu. Có tìm theo mã, lọc trạng thái, mở chi tiết và theo dõi nhanh đơn đầu tiên trong kết quả lọc. Khi hẹp, tóm tắt theo dõi chuyển xuống dưới bảng. Thông báo MQTT thực hiện ở M11.
- **View** `Customer.OrderHistoryView` dùng `OrderHistoryResources.xaml` và tái sử dụng tiến trình CUS-04.

### CUS-04 — Chi tiết đơn hàng

![Chi tiết đơn hàng](UI-Assets/Customer/OrderDetail.webp)

- **Thành phần quan sát được:** Mã đơn, thời điểm, trạng thái, bảng hàng và tổng tiền; tên/số điện thoại, nhận tại quầy, thanh toán tại quầy, mã nhận hàng; timeline ba trạng thái.
- **CUS-04 trong M09** hiển thị mã đơn, thời điểm đặt và nhãn trạng thái ở trên. Cột trái có bảng sản phẩm, ảnh hiện tại hoặc khung thay thế, tên và đơn giá lúc mua, số lượng, thành tiền. Thanh xanh đậm cố định hiển thị số dòng sản phẩm và tổng tiền. Cột phải hiển thị người nhận, nhận tại quầy bằng mã đơn, kết quả thanh toán mô phỏng và tiến trình Chờ xác nhận → Đã xác nhận → Đã hoàn tất theo `Orders.Status`. Không có số điện thoại, mã nhận riêng, giờ chuyển bước, nút hủy hoặc chỉnh trạng thái.
- **Điều hướng** từ Checkout thành công hoặc CUS-03 mở chi tiết của chủ đơn. Có thể về Lịch sử, làm mới, tiếp tục mua sắm hoặc xem giỏ.
- **View** `Customer.OrderDetailView` dùng `OrderDetailResources.xaml` trong phạm vi trang.

## 4. Navigation Flow

```mermaid
flowchart TD
    L[Login] -->|Admin| A[Admin Shell]
    L -->|Customer| C[Customer Shell]
    A --> D[Dashboard]
    A --> P[Sản phẩm và tồn kho]
    A --> O[Quản lý đơn hàng]
    D --> O
    P --> F[Form thêm/sửa sản phẩm]
    P --> G[Quản lý danh mục]
    O --> OD[Chi tiết đơn Admin]
    OD --> O
    C --> S[Mua sắm]
    C --> K[Giỏ hàng]
    C --> H[Lịch sử đơn]
    S --> PD[Chi tiết sản phẩm]
    PD --> S
    S --> K
    K --> S
    K --> X[Xác nhận đặt hàng]
    X -->|Quay lại| K
    X -->|Thành công, thông báo| HD
    H --> HD[Chi tiết đơn Customer]
    HD --> H
    A -->|Đăng xuất| L
    C -->|Đăng xuất| L
```

Sau khi đặt thành công, thông báo rồi mở chi tiết đơn hàng (Q29). Sidebar chức năng chính: Admin gồm Dashboard, sản phẩm, đơn hàng; Customer gồm mua sắm, giỏ hàng, lịch sử. Logo và đăng xuất dùng chung; các icon bổ sung trong ảnh không tự động trở thành chức năng.

## 5. Design System

| Thành phần | Quan sát / đề xuất triển khai |
|---|---|
| Màu chính | Xanh lá đậm, dùng sidebar, nút chính, chữ tiêu đề |
| Màu nền | Kem nhạt, vùng nội dung và dialog |
| Màu phụ | Xanh vàng/lime cho nhấn mạnh, nền viền và trạng thái |
| Màu hành động | Cam cho thêm sản phẩm, đặt hàng, cảnh báo |
| Typography | Segoe UI theo quyết định M04.4.C; tiêu đề đậm, nội dung rõ ràng |
| Bố cục | Sidebar dọc, nội dung linh hoạt, không có panel chỉnh sửa sản phẩm bên phải; dialog phủ nền |
| Hình ảnh | Logo thương hiệu, ảnh nông sản, banner, icon nét đơn giản |
| Hình khối | Góc bo tròn, thẻ, bảng, pill trạng thái |

Chủ dự án chốt bộ màu chính thức tại M04.4.C: `#162A19` xanh đậm, `#FDF1D3` nền kem, `#C5D15C` lime, `#FF8E3F` cam, `#F4E2B0` nền panel. Font Segoe UI; cỡ chữ 30/26/20/14/12 DIP, khoảng cách 4/8/12/16/24/32 DIP và bo góc 8 DIP là thông số khởi đầu đã duyệt. Q34 vẫn cho phép điều chỉnh giao diện sau khi chủ dự án review, nhưng không tự đổi bộ màu thương hiệu.

Tách tài nguyên WPF vào `Resources/Colors.xaml`, `Dimensions.xaml`, `Typography.xaml`, `ButtonStyles.xaml`, `DialogStyles.xaml`; `InputStyles`, `DataGridStyles`, `CardStyles` và `ViewTemplates` chỉ tạo khi có màn hình sử dụng. Logo/icon/ảnh thực tế vào `Assets/` của WPF khi tài nguyên được duyệt. Ảnh mockup trong tài liệu không dùng thay thế control XAML.

## 6. Trạng thái và quy tắc tương tác

- Loading: hiển thị đang tải, tránh khóa UI thread; vô hiệu hóa thao tác gửi lặp.
- Empty: không có sản phẩm/đơn/kết quả tìm kiếm; Dashboard hiển thị đúng dữ liệu thực, không mặc định mọi chỉ số bằng 0.
- Error: lỗi kết nối, lỗi xác thực, lỗi lưu hoặc thiếu tồn kho; giữ dữ liệu nhập phù hợp để người dùng thử lại.
- Validation: tên và danh mục hợp lệ, giá theo SRS, tồn kho không âm; số lượng nguyên; ảnh không bắt buộc. M06 duyệt đầu vào JPG/JPEG/PNG/WebP tối đa 5 MiB, tối ưu dữ liệu lưu tối đa 2 MiB; WPF chuẩn hóa WebP thật sang JPEG/PNG. Ảnh trống hoặc lỗi hiển thị khung trung tính "Chưa có ảnh" theo xác nhận của chủ dự án, không tạo tài nguyên ảnh mặc định. Con số 2 MB trong mockup chỉ là tham khảo trước M06.
- Tồn kho: hết hàng (0), sắp hết (1–4), còn hàng (>=5); ngưỡng đã duyệt. Tách trạng thái kinh doanh khỏi tồn kho. Không dùng giá trị UI để bảo đảm tồn kho khi nhiều khách mua đồng thời.
- Đơn hàng: Chờ xử lý → Đã xác nhận → Hoàn tất; không chuyển ngược hoặc bỏ bước theo quyết định đã duyệt. Đối chiếu tên enum/trạng thái với SQL và SRS trước khi triển khai.
- Tiền: hiển thị VND, tổng tiền tính từ dữ liệu hợp lệ; phân biệt đơn vị bán (kg/chai...) với số lượng đặt. Giá và số lượng phải được xác thực lại khi đặt.
- Đặt hàng: tạo đơn, chi tiết và trừ kho trong cùng SQL Transaction; đề xuất đưa thao tác làm trống giỏ đã lưu vào cùng Transaction. Giữ giỏ nếu đặt hàng thất bại; chỉ báo thành công sau commit. MQTT chỉ gửi sự kiện đơn mới và thay đổi trạng thái đơn sau commit khi được tích hợp; mất MQTT không làm mất đơn.
- Phân quyền: không chỉ ẩn nút, cần kiểm tra quyền ở tầng nghiệp vụ; khách chỉ được xem đơn của mình.
- Accessibility: thứ tự Tab hợp lý, focus nhìn thấy, nhãn nhập liệu, trạng thái không chỉ thể hiện bằng màu, cuộn nội dung khi cửa sổ nhỏ. Đây là yêu cầu triển khai đề xuất, chưa được kiểm thử.

## 7. Đối chiếu mockup, quyết định và các điểm còn mở

| Nội dung | Quyết định / tình trạng |
|---|---|
| ADM-02 / ADM-02-F | ADM-02 bản WEBP mới đã bỏ panel; ADM-02-F vẫn là ảnh cũ có panel. Dùng bố cục ADM-02 mới và chỉ tham khảo hành vi dropdown từ ADM-02-F; không triển khai panel. |
| Hai ảnh thêm/sửa | ADM-D01-A và ADM-D01-B dùng chung ProductFormDialog.xaml và ProductFormViewModel.cs; mỗi lần mở dùng dữ liệu form riêng, hủy không sửa dữ liệu gốc. |
| Customer sidebar, trái tim, mã giảm giá | Chỉ ba mục Mua sắm, Giỏ hàng, Lịch sử đơn hàng, logo và đăng xuất; bỏ yêu thích, mã giảm giá; danh mục chỉ tại Mua sắm. |
| Mã nhận hàng và thanh toán tại quầy trong ảnh | Dùng mã đơn hàng; thanh toán mô phỏng khi xác nhận đặt hàng. Q16 được diễn giải là xác nhận kết quả đã thanh toán khi giao hàng, không thực hiện thanh toán lần hai. |
| Q04 và Q31 | Dashboard chỉ tính doanh thu đơn hoàn tất dù thanh toán mô phỏng diễn ra trước. Ngày ghi nhận doanh thu (ngày đặt hay ngày hoàn tất) chưa duyệt. Đề xuất ngày hoàn tất nếu schema hỗ trợ. |
| Q27 thay đổi giá | Quyết định M09 16/12/2026 thay lựa chọn cũ: thay đổi giá/tồn/giỏ yêu cầu Customer xem lại và xác nhận mới; thiếu tồn/ngừng bán giữ giỏ, không tự giảm số lượng. |
| Q26 giỏ hàng lưu theo tài khoản | Đã duyệt: lưu trong SQL Server, giữ sau đăng xuất/tắt ứng dụng và khôi phục khi đăng nhập lại. Sử dụng thiết kế giỏ hàng ban đầu; đối chiếu schema và SQL Script trước khi triển khai, không tự thay đổi bảng. |
| Giá nhập, trạng thái kinh doanh, số điện thoại, ảnh, đơn vị, mô tả, trạng thái thanh toán | Kiểm tra trường dữ liệu và ràng buộc trong 7 bảng hiện có; tên cột và cách lưu chưa được xác minh. |
| Q12 điều chỉnh kho | Đề xuất nhập số lượng tuyệt đối hoặc tăng/giảm số nguyên; thực hiện cập nhật an toàn khi có đặt hàng đồng thời. |
| Q13 xóa danh mục | Chỉ xóa nếu không có bất kỳ sản phẩm tham chiếu nào, kể cả sản phẩm ngừng kinh doanh. |
| MQTT | Ẩn thành phần thông báo thời gian thực; chỉ hai sự kiện OrderCreated và OrderStatusChanged. Tải lại dữ liệu thủ công hoặc khi mở trang; sửa tài liệu MQTT khi quay lại bước 2.7. |
| Dữ liệu mẫu giữa ảnh | Chỉ minh họa; dùng dữ liệu SQL, thống nhất công thức và đơn vị. |
| Kích thước cửa sổ | Hỗ trợ thu nhỏ/phóng to; Grid Auto/*, ScrollViewer, kích thước tối thiểu là đề xuất triển khai. |
| Design system, giới hạn ảnh, cách lưu ảnh, tên View khác | Đề xuất; có thể điều chỉnh trong Implementation. |

## 8. Chính sách thay đổi UI

UI v1.3 là baseline, không khóa thiết kế. Thay đổi màu, font, bố cục, icon, template chủ yếu thực hiện tại View/Resources; thay đổi hành vi cần cập nhật ViewModel và Service; thay đổi nghiệp vụ phải cập nhật SRS và Database Design khi liên quan. Chỉ cập nhật ảnh và tài liệu khi thay đổi đáng kể. Lưu ảnh mới theo cùng đường dẫn hoặc cập nhật link, commit Git để bảo toàn lịch sử. Không tự ý mở rộng chức năng chỉ vì mockup có icon tương ứng.

## 9. Tiêu chí hoàn thành bước 2.6

- [x] Kiểm kê 16 ảnh nguồn và ghi đặc tả UI.
- [x] Ghi luồng điều hướng, design system tham khảo và điểm chưa thống nhất.
- [ ] Người dùng đưa `UI-Design.md` và `UI-Assets/` lên GitHub.
- [ ] Kiểm tra 16 ảnh hiển thị đúng trên GitHub.
- [x] Xác nhận 35 quyết định UI và ghi nhận các điểm cần đối chiếu khi triển khai.
- [x] Thay ảnh ADM-02 bằng bản WEBP mới không có panel.
- [ ] ADM-02-F: cập nhật ảnh lọc danh mục nếu có bản mới; không phải điều kiện bắt buộc để bắt đầu lập trình.

## 10. Cấu trúc lưu trữ

```text
docs/02-System-Design/
├── UI-Design.md
└── UI-Assets/
    ├── Login/       # 1 ảnh WEBP
    ├── Admin/       # 8 ảnh PNG, 1 ảnh WEBP
    ├── Customer/    # 6 ảnh WEBP
    └── images/      # 7 ảnh bổ sung do chủ dự án commit; không tính vào 16 mockup
```

Ảnh hiện có trong Sources giữ nguyên tên, định dạng, nội dung. ADM-02 chuyển từ PNG sang WEBP theo nguồn mới; không sử dụng PNG cũ trong bộ tài liệu này. Link Markdown tương đối đã mã hóa ký tự đặc biệt và dấu cách. M05.4 dùng bản sao nguyên byte của `images/logo.jfif` và `images/ảnh nền login.jpg` dưới `src/Supermarket.WPF/Assets/Login/` với tên `aurafarming-logo.jfif` và `produce-display.jpg`; năm ảnh bổ sung còn lại chỉ là nguồn cho giai đoạn UI sau. Không cắt ảnh từ mockup.

## 11. Nhật ký phiên bản

| Phiên bản | Nội dung |
|---|---|
| v1.0 | Tổng hợp 16 mockup Login/Admin/Customer, navigation, design system tham khảo, phạm vi và lưu ý triển khai. |
| v1.1 | Xác nhận Q01–Q35, bỏ panel chỉnh sửa, dùng chung dialog Add/Edit, cập nhật điều hướng, giỏ hàng, thanh toán và phạm vi MQTT. |
| v1.2 | Đối chiếu 16 ảnh Sources với gói v1.1; thay ADM-02 bằng WEBP mới, sửa liên kết và đặc tả; giữ nguyên Q01–Q35 và ghi rõ ADM-02-F còn là ảnh tham chiếu cũ. |
| v1.3 | Khôi phục lưu giỏ hàng theo tài khoản trong SQL Server (Q26); cập nhật đặc tả, luồng đặt hàng và quy tắc đăng xuất; giữ 34 quyết định khác và toàn bộ ảnh v1.2. |
| v1.3 / M04.4.C (07/12/2026) | Chủ dự án chốt năm mã màu thương hiệu và thông số font/spacing/radius; cập nhật Design System, giữ nguyên 16 ảnh và nghiệp vụ Q01–Q35. |
| v1.3 / M05.4 (10/12/2026) | Ghi nhận bảy ảnh bổ sung do chủ dự án commit; chọn logo và ảnh nền Login cho WPF Resource, không thay đổi 16 mockup hoặc Q01–Q35. |
| v1.3 / M05.4 UI revision (10/12/2026) | Chủ dự án cung cấp PNG logo tách nền cho Login; thay logo JFIF runtime, thêm icon user/khóa/con mắt bằng WPF, bo cả bốn góc panel phải. Không đổi nghiệp vụ hoặc 16 mockup tham chiếu. |
| v1.3 / M05.4 UI revision (11/12/2026) | Phản hồi trực quan: logo trái đặt trực tiếp trên ảnh và có vạch phân cách; panel phải cao bằng ảnh trái, không cuộn; căn lại icon khóa. Giữ bo bốn góc và branding đã duyệt. |

## 12. Nhật ký quyết định đã duyệt (Q01–Q35)

Tất cả tám nhóm A–H được người dùng xác nhận; Q26 được xác nhận lại trong v1.3. Nội dung dưới đây là yêu cầu đã duyệt, không phải danh sách đề xuất.

| ID | Quyết định |
|---|---|
| Q01 (A) | Một ứng dụng, phân quyền sau đăng nhập |
| Q02 (A) | Hỗ trợ thu nhỏ và phóng to cửa sổ |
| Q03 (A) | Đăng xuất quay về Login và xóa phiên |
| Q04 (B) | Doanh thu chỉ tính đơn hoàn tất |
| Q05 (B) | Sắp hết hàng: tồn kho 1–4 |
| Q06 (B) | Hôm nay, 7 ngày, 30 ngày |
| Q07 (C) | Chỉ sửa bằng dialog, bỏ panel bên phải |
| Q08 (C) | Cho phép bán dưới giá nhập, có cảnh báo |
| Q09 (C) | Ngừng kinh doanh, không xóa dữ liệu |
| Q10 (C) | Số lượng nguyên |
| Q11 (C) | Ảnh không bắt buộc, dùng ảnh mặc định |
| Q12 (C) | Hỗ trợ nhập tồn kho mới và tăng/giảm |
| Q13 (C) | Dialog danh mục riêng, chỉ xóa danh mục chưa có sản phẩm |
| Q14 (D) | Chờ xử lý → Đã xác nhận → Hoàn tất |
| Q15 (D) | Chỉ chuyển tuần tự |
| Q16 (D) | Hoàn tất khi khách đã nhận hàng và xác nhận thanh toán mô phỏng |
| Q17 (D) | Dùng mã đơn hàng, không có mã nhận hàng riêng |
| Q18 (E) | Sidebar: Mua sắm, Giỏ hàng, Lịch sử đơn hàng; logo và đăng xuất |
| Q19 (E) | Không yêu thích, bỏ icon |
| Q20 (E) | Danh mục chỉ trong Mua sắm |
| Q21 (E) | Hết hàng vẫn hiển thị, gắn nhãn và khóa nút mua |
| Q22 (E) | Chi tiết sản phẩm mở dialog trên Mua sắm |
| Q23 (E) | Thêm nhanh 1 sản phẩm, cập nhật giỏ ngay |
| Q24 (F) | Không mã giảm giá |
| Q25 (F) | Đặt toàn bộ giỏ |
| Q26 (F) | Giỏ hàng lưu trong SQL Server theo tài khoản Customer; giữ sau đăng xuất hoặc tắt ứng dụng; khôi phục khi đăng nhập lại (thay thế quyết định v1.1/v1.2). |
| Q27 (F) | Bản duyệt cũ: tự cập nhật giá/tồn nếu đủ; được thay bằng yêu cầu xem và xác nhận lại khi dữ liệu đổi tại M09 (16/12/2026) |
| Q28 (F) | Nút Đặt hàng |
| Q29 (F) | Thông báo thành công rồi mở Chi tiết đơn hàng |
| Q30 (F) | Thông tin nhận hàng tự lấy từ tài khoản |
| Q31 (F) | Thanh toán mô phỏng khi Customer xác nhận đặt hàng |
| Q32 (G) | Ẩn thành phần MQTT cho tới khi tích hợp |
| Q33 (G) | Chỉ thông báo đơn mới và thay đổi trạng thái đơn |
| Q34 (H) | Màu sắc, font, kích thước, bố cục được thay đổi |
| Q35 (H) | Chỉ cập nhật tài liệu và ảnh khi thay đổi đáng kể |

Quyết định bổ sung đã duyệt trước đó: ADM-D01-A (Add) và ADM-D01-B (Edit) sử dụng một ProductFormDialog với hai chế độ; giữ hai ảnh riêng.

Chưa xác minh trực tiếp SRS, schema SQL hoặc GitHub; các đề xuất kỹ thuật và cách diễn giải Q16/Q31 tại mục 7 chưa phải quyết định mới được duyệt.
