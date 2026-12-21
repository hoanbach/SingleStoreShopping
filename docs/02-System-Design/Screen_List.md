# Single-Store Shopping System — Screen List

- Phiên bản: 1.0
- Giai đoạn: 2.6.1 — System Design
- Ngày: 28/11/2026
- Trạng thái: Đã thống nhất phạm vi giao diện

## 1. Mục tiêu và phạm vi

Thiết kế ứng dụng desktop WPF (C#, XAML, MVVM) cho một cửa hàng, sử dụng SQL Server và MQTT. Một ứng dụng dùng chung cho Admin và Customer, tự động phân quyền sau đăng nhập. Giữ nguyên thiết kế database 7 bảng ở bước 2.5.

## 2. Danh sách màn hình dùng chung

| ID | Màn hình | View | ViewModel | Chức năng | Dữ liệu |
|---|---|---|---|---|---|
| COM-01 | Đăng nhập | LoginWindow.xaml | LoginViewModel.cs | Giới thiệu thương hiệu, xác thực tài khoản, phân quyền | Users |

Login sử dụng bố cục hai khu vực: bên trái gồm logo, tên cửa hàng, hình ảnh, slogan, giới thiệu và tầm nhìn; bên phải gồm tên đăng nhập, mật khẩu, nút đăng nhập và thông báo lỗi. Không cần chọn vai trò thủ công; không có chức năng đăng ký.

## 3. Admin

| ID | Màn hình | Loại | View | ViewModel | Chức năng | Dữ liệu |
|---|---|---|---|---|---|---|
| ADM-01 | Dashboard & Thống kê | Chính | DashboardView.xaml | DashboardViewModel.cs | Doanh thu, số đơn, đơn chờ xử lý, cảnh báo tồn kho, sản phẩm bán chạy, lọc thời gian | Orders, OrderItems, Products |
| ADM-02 | Quản lý sản phẩm và tồn kho | Chính | ProductManagementView.xaml | ProductManagementViewModel.cs | Tìm kiếm, lọc danh mục, thêm/sửa sản phẩm, cập nhật giá và tồn kho, mở Dialog danh mục | Products, Categories |
| ADM-03 | Quản lý đơn hàng | Chính | OrderManagementView.xaml | OrderManagementViewModel.cs | Danh sách đơn, lọc trạng thái, nhận thông báo đơn mới qua MQTT, mở chi tiết | Orders, Users |
| ADM-04 | Chi tiết đơn hàng | Phụ | OrderDetailView.xaml | OrderDetailViewModel.cs | Xem khách hàng, sản phẩm, số lượng, đơn giá, tổng tiền và cập nhật trạng thái hợp lệ | Orders, OrderItems, Products, Users |
| ADM-D01 | Thêm/sửa sản phẩm | Dialog | ProductDialog.xaml | ProductDialogViewModel.cs | Nhập và kiểm tra thông tin sản phẩm, chọn danh mục, lưu hoặc hủy | Products, Categories |
| ADM-D02 | Quản lý danh mục | Dialog | CategoryDialog.xaml | CategoryDialogViewModel.cs | Xem, thêm, sửa, xóa danh mục nếu không chứa sản phẩm và thỏa ràng buộc database | Categories, Products |

AdminWindow chứa thanh điều hướng với đúng ba mục chính: Dashboard, Sản phẩm, Đơn hàng. Chi tiết đơn hàng được mở từ danh sách đơn. Hai Dialog được mở từ quản lý sản phẩm. Không có trang thống kê hoặc danh mục độc lập.

## 4. Customer

| ID | Màn hình | Loại | View | ViewModel | Chức năng | Dữ liệu |
|---|---|---|---|---|---|---|
| CUS-01 | Trang mua sắm | Chính | ShoppingView.xaml | ShoppingViewModel.cs | Xem, tìm kiếm, lọc sản phẩm, thêm vào giỏ, mở chi tiết sản phẩm | Products, Categories, Carts, CartItems |
| CUS-02 | Giỏ hàng | Chính | CartView.xaml | CartViewModel.cs | Xem giỏ, tăng giảm số lượng, xóa sản phẩm, tính tổng tiền, kiểm tra tồn kho, mở xác nhận đặt hàng | Carts, CartItems, Products |
| CUS-03 | Lịch sử và theo dõi đơn hàng | Chính | OrderHistoryView.xaml | OrderHistoryViewModel.cs | Xem đơn hàng của tài khoản hiện tại, lọc trạng thái, theo dõi xử lý | Orders |
| CUS-04 | Chi tiết đơn hàng | Phụ | MyOrderDetailView.xaml | MyOrderDetailViewModel.cs | Xem sản phẩm đã mua, số lượng, đơn giá, tổng tiền, trạng thái | Orders, OrderItems, Products |
| CUS-D01 | Chi tiết sản phẩm | Dialog | ProductDetailDialog.xaml | ProductDetailDialogViewModel.cs | Xem hình ảnh, mô tả, giá, tồn kho, chọn số lượng và thêm vào giỏ | Products, Categories, Carts, CartItems |
| CUS-D02 | Xác nhận thanh toán và đặt hàng | Dialog | CheckoutDialog.xaml | CheckoutDialogViewModel.cs | Kiểm tra tổng tiền, xác nhận thanh toán mô phỏng và nhận hàng tại quầy | Orders, OrderItems, Products, Carts, CartItems |

CustomerWindow chứa ba mục chính: Mua sắm, Giỏ hàng, Đơn hàng. Chi tiết đơn hàng được mở từ lịch sử. Chi tiết sản phẩm mở từ trang mua sắm; xác nhận đặt hàng mở từ giỏ hàng. Không có trang thanh toán riêng, giao hàng hoặc hủy đơn.

## 5. Sơ đồ phân cấp giao diện

```text
LoginWindow (COM-01)
├── AdminWindow
│   ├── Dashboard (ADM-01)
│   ├── ProductManagement (ADM-02)
│   │   ├── ProductDialog (ADM-D01)
│   │   └── CategoryDialog (ADM-D02)
│   └── OrderManagement (ADM-03)
│       └── OrderDetail (ADM-04)
└── CustomerWindow
    ├── Shopping (CUS-01)
    │   └── ProductDetailDialog (CUS-D01)
    ├── Cart (CUS-02)
    │   └── CheckoutDialog (CUS-D02)
    └── OrderHistory (CUS-03)
        └── MyOrderDetail (CUS-04)
```

## 6. Quy tắc nghiệp vụ và tích hợp

- Xác thực và phân quyền dựa trên tài khoản trong Users; kiểm tra quyền khi thực hiện nghiệp vụ, không chỉ ẩn giao diện.
- Customer chỉ truy cập giỏ hàng và đơn hàng của chính mình.
- Đặt hàng sử dụng SQL Transaction: kiểm tra tồn kho, tạo đơn và chi tiết đơn, trừ tồn kho, xóa các mục giỏ đã đặt; rollback khi thất bại.
- Chỉ gửi thông báo MQTT đơn mới sau khi Transaction commit thành công. SQL Server là nguồn dữ liệu chính; lỗi gửi MQTT không được tạo lại đơn hàng đã commit.
- Danh mục đang chứa sản phẩm không được xóa.
- Các trạng thái đơn hàng và ràng buộc dữ liệu tuân theo thiết kế database đã có.

## 7. Quyết định tổ chức WPF

- LoginWindow là cửa sổ đăng nhập dùng chung.
- AdminWindow và CustomerWindow là cửa sổ khung, không tính vào số màn hình nghiệp vụ.
- Màn hình chính và phụ dự kiến triển khai bằng UserControl, hiển thị qua ContentControl.
- Dialog dự kiến triển khai bằng Window và ShowDialog().
- Tên file ViewModel của Dialog là đề xuất sơ bộ, sẽ xác nhận khi thiết kế MVVM.

## 8. Tổng hợp

| Nhóm | Màn hình nghiệp vụ | Dialog | Cửa sổ khung |
|---|---:|---:|---:|
| Dùng chung | 1 | 0 | 0 |
| Admin | 4 | 2 | 1 |
| Customer | 4 | 2 | 1 |
| Tổng | 9 | 4 | 2 |

