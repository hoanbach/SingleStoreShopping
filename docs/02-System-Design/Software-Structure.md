# Software Structure Design — Aurafarming Store

- Bước: 2.8.1–2.8.9
- Phiên bản: v1.0 — baseline thiết kế phần mềm chính thức.
- Ngày cập nhật: 04/12/2026.
- Trạng thái: 2.8.1–2.8.8 đã được người dùng duyệt; 2.8.9 hoàn tất tài liệu. Chờ rà soát 2.9 và cập nhật GitHub.
- Nguồn: Software-Structure-v0.5.md, UI-Design v1.3 và xác nhận duyệt mới nhất. Các chi tiết triển khai chưa kiểm chứng vẫn được ghi rõ.
- MQTT Design 2.7: tạm hoãn; phạm vi đã duyệt chỉ OrderCreated và OrderStatusChanged.

## 1. Phạm vi
WPF, C#, XAML, MVVM, SQL Server; Login, Admin, Customer. Giao diện có thể thay đổi. MQTT tích hợp sau các nghiệp vụ chính.

## 2. Kiến trúc đã duyệt
MVVM kết hợp kiến trúc phân tầng: Presentation, Application/Business, Data/Infrastructure. Model nghiệp vụ và interface repository đặt trong Core; interface điều hướng/dialog thuộc WPF; cấu trúc project đã duyệt ở 2.8.2.

| Thành phần | Trách nhiệm |
|---|---|
| View | XAML, bố cục, style và binding |
| ViewModel | Trạng thái trình bày, command, gọi service |
| Model | Biểu diễn dữ liệu nghiệp vụ |
| Service | Quy tắc nghiệp vụ, điều phối thao tác |
| Repository | Truy vấn và ghi dữ liệu |
| Infrastructure | SQL Server, MQTT sau này |

## 3. Luồng đặt hàng
View -> ViewModel -> OrderService -> tầng dữ liệu -> SQL Server. Kiểm tra tồn kho, tạo đơn, trừ tồn kho và làm trống giỏ phải nguyên tử (đã duyệt ở bước 2.8.3–2.8.6) trong cùng transaction; kiểm tra đồng thời để tránh bán vượt tồn. Sau commit, có thể phát sự kiện qua IEventPublisher. Lỗi MQTT không được biến đơn đã commit thành đơn thất bại. Phiên bản đầu dùng publisher không gửi và refresh dữ liệu; khi tích hợp MQTT bổ sung nhận sự kiện và đồng bộ lại.

## 4. Quy tắc phụ thuộc
View không trực tiếp truy vấn SQL. ViewModel không chứa SQL hay quy tắc đặt hàng. Service phụ thuộc vào interface truy cập dữ liệu; implementation cụ thể được cung cấp tại điểm khởi tạo ứng dụng. Không đặt thông tin kết nối nhạy cảm trong Git. Nếu demo kết nối DB trực tiếp, cần quyền tối thiểu; triển khai thực tế cho khách hàng ngoài môi trường tin cậy nên có backend API thực thi phân quyền.

## 5. Phạm vi xác nhận
Kiến trúc MVVM + Layered Architecture đã được người dùng duyệt ngày 02/12/2026. Chưa đối chiếu với repository hiện hành; chưa triển khai hoặc kiểm thử.

## 6. Bước 2.8.2 — Solution và Project

Phương án B đã duyệt: một solution, ba project chính và một project kiểm thử. Một WPF executable dùng chung Login, Admin và Customer; chọn Shell theo role sau xác thực. Có thể chạy nhiều instance trên một máy hoặc LAN. Không coi việc ẩn UI là biện pháp phân quyền. Phạm vi demo tin cậy; sản phẩm thực tế cần API phía server.

| Project | Loại | Trách nhiệm |
|---|---|---|
| Supermarket.WPF | WPF Application | View, ViewModel, navigation, resources, composition root |
| Supermarket.Core | Class Library | Models, business services, interfaces, DTO khi cần |
| Supermarket.Infrastructure | Class Library | SQL, repository implementations, MQTT sau |
| Supermarket.Tests | Test Project | Unit tests Core; integration tests khi cần |

### 6.1. Cây thư mục dự kiến

```text
SingleStoreSupermarket/
├── SingleStoreSupermarket.sln
├── README.md
├── .gitignore
├── docs/
│   ├── 00-Project-Planning/
│   ├── 01-Requirement-Analysis/
│   └── 02-System-Design/
│       ├── UI-Design.md
│       ├── UI-Assets/           # ảnh thiết kế, không phải tài nguyên runtime
│       ├── MQTT-Design.md
│       └── Software-Structure.md
├── database/                   # giữ SQL script hiện tại
├── src/
│   ├── Supermarket.WPF/
│   │   ├── Supermarket.WPF.csproj
│   │   ├── App.xaml
│   │   ├── App.xaml.cs
│   │   ├── MainWindow.xaml
│   │   ├── Views/{Login,Admin,Customer,Shared}/
│   │   ├── ViewModels/{Login,Admin,Customer,Shared}/
│   │   ├── Navigation/
│   │   ├── Controls/
│   │   ├── Converters/
│   │   ├── Commands/            # nếu cần ngoài Toolkit
│   │   ├── Resources/{Colors,Typography,ButtonStyles}.xaml
│   │   └── Assets/
│   ├── Supermarket.Core/
│   │   ├── Supermarket.Core.csproj
│   │   ├── Models/
│   │   ├── Interfaces/
│   │   ├── Services/
│   │   ├── Enums/
│   │   └── DTOs/               # khi cần
│   └── Supermarket.Infrastructure/
│       ├── Supermarket.Infrastructure.csproj
│       ├── Data/
│       ├── Repositories/
│       └── Messaging/          # MQTT bổ sung sau
└── tests/
    └── Supermarket.Tests/
        └── Supermarket.Tests.csproj
```

Tên màn hình được đối chiếu UI-Design.md v1.3 ở mục 7; không tự bổ sung nghiệp vụ. Giữ tài liệu và SQL script hiện có. Không cần tạo thư mục rỗng hoặc class chưa sử dụng.

### 6.2. Project references

WPF -> Core; WPF -> Infrastructure (composition root); Infrastructure -> Core; Tests -> Core (Infrastructure khi kiểm thử tích hợp). Core không tham chiếu WPF hoặc Infrastructure. Không có reference vòng tròn. ViewModel gọi service, service gọi interface repository; DI cung cấp implementation.

### 6.3. Công nghệ đề xuất, chưa chốt phiên bản

WPF dùng target Windows; class library dùng target .NET tương thích cùng major version. Kiểm tra SDK và Visual Studio thực tế trước khi chọn. CommunityToolkit.Mvvm và Microsoft.Extensions.DependencyInjection là đề xuất cho WPF; Microsoft.Data.SqlClient cho Infrastructure nếu chọn ADO.NET; MQTT package chọn sau; xUnit là lựa chọn đề xuất cho Tests. Không đưa thông tin kết nối bí mật lên Git.

### 6.4. Điều kiện hoàn thành và bàn giao

- Duyệt phương án một WPF executable, ba project chính và một test project.
- Duyệt hướng Project Reference và cách tổ chức thư mục.
- Cập nhật Software-Structure.md trên GitHub, giữ các tài liệu cũ.
- Chưa tạo Solution mới hoặc ghi đè Solution hiện có. Khởi tạo và build ở giai đoạn 3.1.
- Các bước 2.8.3–2.8.8 đã duyệt; bước kế tiếp là 2.9 Design Review.

## 7. Cập nhật cấu trúc theo UI Design v1.3 (04/12/2026)

Nguồn đối chiếu: UI-Design.md v1.3, mục 2, 4, 6, 7 và 12. Người dùng đã xác nhận checklist UI hoàn tất. Chưa kiểm tra trực tiếp GitHub hoặc schema SQL/SRS mới nhất.

### 7.1. Quyết định đã duyệt

- Một ứng dụng WPF, phân quyền sau đăng nhập, đăng xuất xóa session và trở về Login.
- Admin: Dashboard, sản phẩm/tồn kho, đơn hàng; không có panel sửa sản phẩm bên phải.
- ADM-D01-A và ADM-D01-B dùng chung ProductFormDialog và ProductFormViewModel; mode Add/Edit; dialog danh mục độc lập.
- Customer: Mua sắm, Giỏ hàng, Lịch sử đơn; dialog chi tiết sản phẩm và xác nhận đặt hàng; không yêu thích, không giảm giá.
- Giỏ hàng lưu trong SQL Server theo tài khoản (Q26 v1.3); giữ khi đăng xuất/tắt ứng dụng, khôi phục khi đăng nhập; chỉ làm trống sau khi đặt thành công.
- Sản phẩm ngừng bán được giữ trong DB, ẩn ở Customer; sản phẩm hết hàng đang kinh doanh vẫn hiển thị nhưng khóa mua.
- Đơn hàng: Chờ xử lý → Đã xác nhận → Hoàn tất. Thanh toán mô phỏng tại checkout; lúc nhận hàng chỉ xác nhận kết quả đã thanh toán, không thanh toán lần hai (diễn giải Q16/Q31, cần đối chiếu SRS). Doanh thu chỉ đơn hoàn tất.
- MQTT chỉ hai sự kiện đơn mới và đổi trạng thái đơn, UI thông báo ẩn đến khi tích hợp. Refresh dữ liệu trước đó.

### 7.2. Danh mục View/ViewModel đã duyệt ở mức thiết kế logic

| ID | View | ViewModel |
|---|---|---|
| LOG-01 | LoginView | LoginViewModel |
| ADM-01, ADM-01-E | DashboardView | DashboardViewModel |
| ADM-02, ADM-02-F | ProductManagementView | ProductManagementViewModel |
| ADM-03 | OrderManagementView | OrderManagementViewModel |
| ADM-04 | Admin.OrderDetailView | Admin.OrderDetailViewModel |
| ADM-D01-A/B | ProductFormDialog | ProductFormViewModel |
| ADM-D02 | CategoryManagementDialog | CategoryManagementViewModel |
| CUS-01 | ShoppingView | ShoppingViewModel |
| CUS-D01 | ProductDetailDialog | ProductDetailViewModel |
| CUS-02 | CartView | CartViewModel |
| CUS-D02 | CheckoutDialog | CheckoutViewModel |
| CUS-03 | OrderHistoryView | OrderHistoryViewModel |
| CUS-04 | Customer.OrderDetailView | Customer.OrderDetailViewModel |

13 loại giao diện nghiệp vụ từ 16 ảnh; AdminShellView, CustomerShellView và MainWindow làm container theo phương án đã duyệt. Không tạo riêng View cho trạng thái empty/filter. Tên file là quy ước baseline, có thể điều chỉnh khi triển khai. Hai OrderDetailView phân biệt bằng namespace.

### 7.3. Phân chia module nghiệp vụ (2.8.3–2.8.6 đã duyệt)

| Module | Service dự kiến | Interface dữ liệu dự kiến |
|---|---|---|
| Login | AuthService | IUserRepository |
| Sản phẩm và mua sắm | ProductService | IProductRepository |
| Danh mục | CategoryService | ICategoryRepository |
| Giỏ hàng | CartService | ICartRepository |
| Đặt hàng / quản lý đơn / lịch sử | OrderService | IOrderRepository (hoặc hợp đồng giao dịch đặt hàng riêng) |
| Dashboard | StatisticsService | Hợp đồng truy vấn thống kê (chọn sau đối chiếu schema) |

Thanh toán mô phỏng đơn giản trong OrderService (đã duyệt); PaymentService riêng chỉ khi có trách nhiệm độc lập. Tạo đơn, chi tiết, kết quả thanh toán nếu cần lưu, trừ tồn kho và làm trống giỏ phải nguyên tử (đã duyệt ở bước 2.8.3–2.8.6). Kiểm tra quyền, sở hữu đơn, tồn kho và trạng thái kinh doanh trong nghiệp vụ; cập nhật tồn kho đồng thời an toàn trong SQL. Nếu thiếu tồn kho, đề xuất giữ giỏ và báo lỗi; giá tự cập nhật theo Q27. Không khai báo tên cột hoặc kiểu dữ liệu SQL chưa xác minh.

### 7.4. Trạng thái

- 2.8.1: đã duyệt MVVM + Layered.
- 2.8.2: đã xác nhận một ứng dụng WPF; phương án 3 project chính + 1 test project đã duyệt.
- 2.8.3–2.8.6: bản thiết kế logic ở mục 8–11 đã duyệt; cần đối chiếu schema trước khi chốt ánh xạ vật lý.
- 2.8.7–2.8.8: đã duyệt theo xác nhận mới nhất; mục 13–14 là baseline. 2.8.9 hoàn tất tài liệu; 2.9 chưa thực hiện.
- Chưa tạo, build hoặc sửa project trên GitHub. Không bắt buộc tạo tất cả class trước implementation.


## 8. Bước 2.8.3 — Ranh giới các tầng (đã duyệt)

```mermaid
graph TD
    WPF --> Core
    WPF --> Infrastructure
    Infrastructure --> Core
    Tests --> Core
    Infrastructure --> SQL[SQL Server]
```

WPF tham chiếu Infrastructure để khởi tạo dependency, không để ViewModel gọi SQL. Core không biết WPF, SqlConnection hoặc MQTT. Tests có thể tham chiếu Infrastructure khi kiểm thử tích hợp. AuthService xác thực; quyền và sở hữu dữ liệu phải được kiểm tra trong nghiệp vụ, không chỉ ẩn nút UI. Với demo DB trực tiếp, quyền SQL phải giới hạn; không coi client là ranh giới bảo mật đáng tin cậy.

## 9. Bước 2.8.4–2.8.5 — Model và ViewModel (đã duyệt ở mức logic)

### 9.1. Model logic

Các tên và thuộc tính dưới đây là thiết kế C# dự kiến, không phải schema SQL đã xác minh. Chưa quyết định kiểu khóa, độ dài chuỗi, tên cột, nullability hoặc cách lưu mật khẩu; phải đối chiếu script trước khi lập trình.

| Class | Dữ liệu logic cần có | Quan hệ |
|---|---|---|
| User | Id, Username, Role, thông tin nhận hàng | Chủ giỏ và đơn hàng |
| Category | Id, Name | Một danh mục có nhiều sản phẩm |
| Product | ProductId, CategoryId, Name, Price, CostPrice?, StockQuantity, IsActive, ImageData? | Thuộc danh mục; hai trường nullable theo DDL M06, ảnh lưu SQL |
| Cart | Id, UserId | Chứa các CartItem |
| CartItem | CartId, ProductId, Quantity | Tham chiếu sản phẩm |
| Order | Id, UserId, Status, Total, thời điểm đặt, thông tin nhận hàng/kết quả thanh toán nếu schema hỗ trợ | Chứa OrderItem |
| OrderItem | OrderId, ProductId, Quantity, UnitPrice | Giá tại thời điểm đặt |

Tiền dùng decimal trong C#; số lượng dùng int theo Q10. Role (Admin/Customer), OrderStatus (Pending/Confirmed/Completed) là enum logic; ánh xạ DB chưa xác minh. Không đưa mật khẩu/hash vào ViewModel. Không yêu cầu bổ sung cột chỉ vì tên logic có trong bảng trên.

```mermaid
classDiagram
    User "1" --> "0..1" Cart : owns
    User "1" --> "0..*" Order : places
    Category "1" --> "0..*" Product
    Cart "1" --> "0..*" CartItem
    Product "1" --> "0..*" CartItem
    Order "1" --> "1..*" OrderItem
    Product "1" --> "0..*" OrderItem
```

Bội số là dự kiến nghiệp vụ, không thay thế ERD đã duyệt; một giỏ hoạt động mỗi tài khoản là giả định cần kiểm tra constraint hiện hành.

### 9.2. ViewModel

| ViewModel | Trạng thái / dữ liệu | Command dự kiến |
|---|---|---|
| Login | Username, IsBusy, Error | Login |
| AdminShell / CustomerShell | Session, CurrentView | Navigate, Logout |
| Dashboard | Khoảng thời gian, doanh thu đơn hoàn tất, tồn kho thấp, danh sách/tổng hợp | Refresh, ChangePeriod |
| ProductManagement | Products, Search, CategoryFilter | Refresh, Add, Edit, Discontinue, ManageCategories |
| ProductForm | Mode, Draft, lỗi validation | Save, Cancel |
| CategoryManagement | Categories, Draft | Add, Edit, Delete |
| Admin.OrderManagement | Orders, Filter | Refresh, OpenDetail |
| Admin.OrderDetail | Order, trạng thái | Confirm, Complete, Back |
| Shopping | Products, Search, CategoryFilter, CartCount | Refresh, OpenDetail, AddOne |
| ProductDetail | Product, Quantity | AddToCart, Close |
| Cart | Items, Total | ChangeQuantity, Remove, Checkout |
| Checkout | thông tin tài khoản, Items, Total, IsBusy | PlaceOrder, Cancel |
| OrderHistory | Orders | Refresh, OpenDetail |
| Customer.OrderDetail | Order | Back |

BaseViewModel/ObservableObject cung cấp thông báo thay đổi; collection hiển thị có thể dùng ObservableCollection. Command bất đồng bộ khóa thao tác trùng, hiển thị lỗi, không chặn UI. PasswordBox xử lý ở ranh giới View, không giữ mật khẩu lâu trong VM. Dialog dùng chung ProductForm với Add/Edit. Không cần tạo tất cả class trước khi có chức năng sử dụng.

## 10. Bước 2.8.6 — Service, Repository và Interface (đã duyệt ở mức logic)

| Service | Hợp đồng dữ liệu | Phương thức logic dự kiến |
|---|---|---|
| AuthService | IUserRepository | LoginAsync; Logout (xóa session, không xóa giỏ) |
| ProductService | IProductRepository | SearchAsync, GetByIdAsync, AddAsync, UpdateAsync, DiscontinueAsync, UpdateStockAsync |
| CategoryService | ICategoryRepository | ListAsync, AddAsync, UpdateAsync, DeleteIfEmptyAsync |
| CartService | ICartRepository, IProductRepository | GetCartAsync, AddItemAsync, UpdateQuantityAsync, RemoveItemAsync |
| OrderService | IOrderRepository, ICheckoutRepository | PlaceOrderAsync, GetHistoryAsync, GetDetailAsync, AdvanceStatusAsync |
| StatisticsService | IStatisticsRepository | GetDashboardAsync |

Repository implementations tương ứng nằm tại Infrastructure/Repositories. ICheckoutRepository là đề xuất hợp đồng cho một nghiệp vụ nguyên tử, có thể gộp vào IOrderRepository nếu đơn giản hơn. IStatisticsRepository phục vụ truy vấn tổng hợp, không bắt buộc nếu hợp đồng hiện có đủ dùng. Không tạo PaymentService riêng cho mô phỏng đơn giản. Chưa chốt chữ ký, kiểu ID hoặc SQL cụ thể. Service trả kết quả có lỗi nghiệp vụ rõ ràng; không dùng UI MessageBox trong Core.

```text
Supermarket.Core/
  Models/            User, Category, Product, Cart, CartItem, Order, OrderItem
  Enums/             UserRole, OrderStatus, ProductFormMode (mode có thể đặt WPF)
  Interfaces/        IUserRepository, IProductRepository, ICategoryRepository,
                     ICartRepository, IOrderRepository,
                     ICheckoutRepository, IStatisticsRepository (đề xuất)
  Services/          AuthService, ProductService, CategoryService,
                     CartService, OrderService, StatisticsService
Supermarket.Infrastructure/
  Data/              SqlConnectionFactory (đề xuất)
  Repositories/      UserRepository, ProductRepository, CategoryRepository,
                     CartRepository, OrderRepository,
                     CheckoutRepository, StatisticsRepository (đề xuất)
```

### 10.1. Quy tắc nghiệp vụ cần bảo vệ

- Login chỉ tài khoản có sẵn; phân quyền; logout xóa session và dữ liệu hiển thị nhạy cảm nhưng giữ giỏ trong SQL.
- Sản phẩm: số lượng nguyên không âm; cảnh báo bán dưới giá nhập, cho phép tiếp tục; ngừng kinh doanh không xóa; ảnh mặc định; hỗ trợ đặt tồn tuyệt đối và cộng/trừ tồn; không xóa danh mục có sản phẩm. Kiểm tra cập nhật đồng thời.
- Cart: chỉ thao tác giỏ tài khoản hiện tại; thêm một từ thẻ; gộp sản phẩm trùng (đề xuất); không giữ chỗ hoặc trừ tồn khi thêm; đọc lại từ DB khi đăng nhập.
- Order: đặt toàn bộ giỏ; cập nhật giá tự động theo Q27, hiển thị giá mới; thiếu tồn hoặc ngừng bán thì từ chối và giữ giỏ (đề xuất); không hủy sau thành công. Chỉ chuyển trạng thái tuần tự; khách chỉ đọc đơn của mình. Admin hoàn tất khi đã giao hàng và xác nhận thanh toán mô phỏng; cách hiểu không thanh toán hai lần còn cần đối chiếu Q16/Q31.
- Dashboard: doanh thu đơn hoàn tất; tồn 1–4; hôm nay/7/30 ngày. Mốc ngày hoàn tất đề xuất, cần xác minh schema.
- MQTT: chưa triển khai; hai sự kiện OrderCreated, OrderStatusChanged sau commit; không làm thất bại đơn đã commit nếu phát tin lỗi.

### 10.2. Transaction đặt hàng (nguyên tắc đã duyệt; triển khai SQL cần kiểm chứng)

```mermaid
sequenceDiagram
    participant V as CheckoutViewModel
    participant S as OrderService
    participant R as CheckoutRepository
    participant D as SQL Server
    V->>S: PlaceOrderAsync
    S->>R: Checkout tài khoản hiện tại
    R->>D: Begin transaction
    R->>D: Đọc giỏ và giá/tồn hiện hành; kiểm tra quyền và trạng thái
    alt Hợp lệ và đủ tồn
        R->>D: Tạo đơn + chi tiết theo giá hiện hành
        R->>D: Trừ tồn có điều kiện; ghi kết quả mô phỏng nếu cần
        R->>D: Xóa chi tiết giỏ đã đặt
        R->>D: Commit
        R-->>S: Mã đơn
        S-->>V: Thành công
    else Không hợp lệ hoặc lỗi ghi
        R->>D: Rollback
        R-->>S: Lỗi
        S-->>V: Giữ giỏ, báo lỗi
    end
```

Cùng connection/transaction cho mọi thao tác; kiểm tra số hàng cập nhật, khóa hoặc kiểm soát đồng thời phù hợp; không bán vượt tồn, không xóa nhầm giỏ thay đổi đồng thời. Chống nhấn đặt hàng lặp; xử lý retry sau lỗi kết nối cần thiết kế thêm. Chưa xác minh SQL Script gốc đã bao gồm xóa giỏ hay chưa.

## 11. Kiểm thử và tiêu chí duyệt

| Test dự kiến | Kết quả mong đợi |
|---|---|
| Login Admin/Customer | Đúng Shell, sai thông tin báo lỗi |
| Cart persistence | Thêm/sửa/xóa, logout/login lại vẫn đúng dữ liệu |
| Cart ownership | Không đọc hoặc ghi giỏ tài khoản khác |
| Checkout thành công | Đơn + chi tiết đúng giá, tồn giảm, giỏ trống |
| Checkout thiếu tồn / lỗi SQL | Không tạo đơn dở dang, không trừ tồn sai, giữ giỏ |
| Hai khách mua món cuối | Tối đa một đơn thành công |
| Đổi trạng thái | Chỉ Pending → Confirmed → Completed |
| Ngừng bán / hết hàng | Ngừng bán ẩn, hết hàng hiện nhưng khóa mua |
| Danh mục có sản phẩm | Không xóa được |
| Dashboard | Chỉ đơn hoàn tất, ngưỡng 1–4 |

Các test trên mới là kế hoạch, không phải kết quả đã chạy. 11 test SQL trước đây do người dùng báo PASS không thay thế các test mới.

## 12. Nhật ký và trạng thái

| Phiên bản | Nội dung |
|---|---|
| v0.3 | Cấu trúc dự kiến theo UI v1.2 |
| v0.4 | Khôi phục lưu giỏ SQL theo Q26 v1.3; thiết kế logic tầng, Model/ViewModel, Service/Repository, transaction và test |
| v0.5 | Ghi nhận duyệt 2.8.3–2.8.6; bổ sung Navigation, Session, Resources, Shared Components. |
| v1.0 | Ghi nhận duyệt 2.8.7–2.8.8; hoàn thiện baseline, bổ sung bảng kiểm Design Review và hướng dẫn cập nhật GitHub. |
| v1.0 / M04.4.C (07/12/2026) | Ghi bộ màu chính thức và các ResourceDictionary đã triển khai theo duyệt mới; không thay kiến trúc hoặc nghiệp vụ. |

Đã duyệt: 35 quyết định UI hiện hành, MVVM + Layered, cấu trúc 3 project chính và 1 test project, thiết kế logic 2.8.3–2.8.6. Các tên cột và ánh xạ SQL vật lý vẫn cần kiểm tra. Mục 13–14 đã được duyệt ngày 04/12/2026 ở mức thiết kế; không phải mã đã triển khai.

## 13. Bước 2.8.7 — Navigation và Session (đã duyệt)

### 13.1. Phương án
Một MainWindow chứa ContentControl cấp ứng dụng, hiển thị LoginView, AdminShellView hoặc CustomerShellView thông qua DataTemplate. Mỗi Shell có ContentControl riêng cho nội dung nghiệp vụ và sidebar cố định. View nghiệp vụ dùng UserControl, dialog dùng Window.ShowDialog với Owner phù hợp. Không mở thêm cửa sổ chính khi đăng nhập. Không dùng chung một trạng thái CurrentViewModel cho cả hai cấp.

```mermaid
flowchart TD
    M[MainWindow] --> L[LoginView]
    L -->|Admin| A[AdminShellView]
    L -->|Customer| C[CustomerShellView]
    A --> D[DashboardView]
    A --> P[ProductManagementView]
    A --> O[OrderManagementView]
    O --> AD[Admin.OrderDetailView]
    P -.-> PF[ProductFormDialog Add/Edit]
    P -.-> CD[CategoryManagementDialog]
    C --> S[ShoppingView]
    C --> CA[CartView]
    C --> H[OrderHistoryView]
    S -.-> PD[ProductDetailDialog]
    CA -.-> CH[CheckoutDialog]
    CH -->|Commit thành công; đóng dialog| CO[Customer.OrderDetailView]
    H --> CO
    A -->|Logout| L
    C -->|Logout| L
```

### 13.2. Trách nhiệm và vòng đời

| File | Trách nhiệm |
|---|---|
| WPF/Navigation/INavigationService.cs | Hợp đồng chuyển màn hình |
| WPF/Navigation/NavigationService.cs | Chuyển route hợp lệ, tạo ViewModel qua factory/DI |
| WPF/Navigation/NavigationStore.cs | CurrentViewModel và thông báo thay đổi; có thể gộp vào service |
| WPF/Navigation/IDialogService.cs | Hợp đồng mở dialog và nhận kết quả |
| WPF/Navigation/DialogService.cs | Ánh xạ dialog, Owner, kết quả, đóng cửa sổ |
| WPF/ViewModels/MainViewModel.cs | Điều hướng cấp ứng dụng |
| WPF/ViewModels/Admin/AdminShellViewModel.cs | Điều hướng Admin |
| WPF/ViewModels/Customer/CustomerShellViewModel.cs | Điều hướng Customer |
| Core/Interfaces/IUserSession.cs | Hợp đồng truy cập phiên hiện hành |
| Core/Services/UserSession.cs | Lưu danh tính và quyền trong bộ nhớ, SetUser/Clear |

Một session cho mỗi instance ứng dụng; điều hướng cấp Shell được tạo mới theo phiên. Không lưu mật khẩu trong session. Khi logout: đóng dialog, hủy hoặc chờ tác vụ đang chạy an toàn, gỡ đăng ký sự kiện, xóa session và cache UI, trở về Login. Không xóa giỏ SQL; tải đúng giỏ khi đăng nhập lại. Không cho route vượt quyền; Service kiểm tra quyền và sở hữu đối tượng. Session cục bộ không phải ranh giới bảo mật chống client bị sửa đổi.

### 13.3. Ánh xạ điều hướng

| Sự kiện | Đích |
|---|---|
| Khởi động | Login |
| Login Admin / Customer thành công | Dashboard / Shopping |
| Login thất bại | Giữ Login, báo lỗi |
| Chọn sản phẩm Admin / danh mục | Dialog Add/Edit / Category |
| Chọn đơn Admin | Admin.OrderDetailView; quay lại danh sách |
| Chọn sản phẩm Customer | ProductDetailDialog |
| Đặt hàng từ giỏ | CheckoutDialog |
| Checkout thành công | Đóng dialog, refresh giỏ, mở Customer.OrderDetailView theo mã đơn |
| Checkout thất bại | Giữ giỏ, báo lỗi, không chuyển sang chi tiết đơn |
| Lịch sử đơn -> chi tiết | Customer.OrderDetailView; quay lại lịch sử |
| Logout | Login |

Đọc lại dữ liệu khi mở màn hình hoặc Refresh; khóa command khi đang xử lý, không đặt hàng lặp; xử lý kết quả bất đồng bộ của phiên cũ không được cập nhật phiên mới. Không triển khai UI MQTT ở giai đoạn này.

### 13.4. Ví dụ XAML (minh họa, chưa build)

```xml
<ContentControl Content="{Binding CurrentViewModel}"/>
```

```xml
<DataTemplate DataType="{x:Type vm:CartViewModel}">
    <views:CartView/>
</DataTemplate>
```

Khai báo namespace và các template tương ứng trong ViewTemplates.xaml. Không tạo DataContext mới trong UserControl nếu đã nhận ViewModel từ template.

## 14. Bước 2.8.8 — Resources và Shared Components (đã duyệt; thông số linh hoạt)

### 14.1. Design tokens
Theo UI-Design v1.3 và quyết định M04.4.C ngày 07/12/2026, năm giá trị màu sau là bộ màu chính thức của Aurafarming Store. Q34 cho phép điều chỉnh sau review, không phải quyền tự đổi màu thương hiệu.

| Key | Giá trị | Công dụng |
|---|---|---|
| PrimaryBrush | #162A19 | Sidebar, thương hiệu |
| BackgroundBrush | #FDF1D3 | Nền kem |
| SecondaryBrush | #C5D15C | Điểm nhấn lime |
| AccentBrush | #FF8E3F | Hành động nổi bật |
| SurfaceBrush | #F4E2B0 | Panel |

Font Segoe UI; cỡ chữ thương hiệu 30, tiêu đề trang 26, tiêu đề khu vực 20, nội dung 14, phụ 12 DIP. Giá có thể dùng cỡ 20 DIP khi màn hình nghiệp vụ cần. Khoảng cách 4/8/12/16/24/32 DIP và bo góc 8 DIP là thông số khởi đầu đã chốt. Màu chữ, focus, disabled, error, success và contrast kiểm tra theo nơi sử dụng; không biểu đạt trạng thái chỉ bằng màu. Giá trị bổ sung đã dùng cho Dialog ở M04.4.C được ghi trong Implementation-Log.md.

### 14.2. Cấu trúc file

```text
Supermarket.WPF/
├── Navigation/
├── Resources/
│   ├── Colors.xaml
│   ├── Dimensions.xaml
│   ├── Typography.xaml
│   ├── ButtonStyles.xaml
│   ├── DialogStyles.xaml
│   ├── InputStyles.xaml
│   ├── DataGridStyles.xaml
│   ├── CardStyles.xaml
│   └── ViewTemplates.xaml
├── Controls/
│   ├── ProductCard.xaml       # nếu tái sử dụng
│   ├── StatusBadge.xaml       # nếu tái sử dụng
│   └── StatisticCard.xaml     # nếu tái sử dụng
├── Views/Shared/
│   ├── ConfirmDialog.xaml
│   ├── ErrorDialog.xaml
│   ├── LoadingView.xaml
│   └── EmptyStateView.xaml
├── ViewModels/Shared/
│   └── BaseViewModel.cs       # nếu cần ngoài Toolkit
├── Converters/               # chỉ chuyển đổi phục vụ hiển thị
└── Assets/
    ├── Logo/
    ├── Icons/
    └── Images/               # ảnh mặc định và tài nguyên runtime
```

M04.4.C đã tạo Colors, Dimensions, Typography, ButtonStyles và DialogStyles cho hai Dialog dùng chung. InputStyles, DataGridStyles, CardStyles và ViewTemplates chỉ tạo khi có màn hình sử dụng. Không tạo BaseViewModel/RelayCommand trùng chức năng Toolkit nếu không cần. Shared là thành phần dùng chung, Controls là control tái sử dụng, Resources là dictionary, Assets là tệp thực tế. Ảnh mockup nằm docs/02-System-Design/UI-Assets, không đưa toàn bộ vào runtime.

### 14.3. Quy tắc XAML
- Merge dictionary trong App.xaml, token màu/font trước style phụ thuộc, template sau; chỉ khai báo file đã tồn tại.
- StaticResource cho tài nguyên không đổi lúc chạy; DynamicResource khi cần thay đổi trong runtime. Không bắt buộc chức năng đổi theme.
- Grid Auto/*, MinWidth/MinHeight kiểm tra thực tế, ScrollViewer khi cần; hỗ trợ thu nhỏ/phóng to; tránh Canvas/toạ độ tuyệt đối cho bố cục chính.
- Hiển thị loading, empty, error, disabled; nhập liệu có nhãn, Tab/focus rõ; giao diện tiếng Việt; định dạng tiền VND, số lượng nguyên; không đưa logic nghiệp vụ vào Converter.
- Không triển khai icon yêu thích, mã giảm giá hoặc thông báo MQTT sớm. Không tự thêm chức năng ngoài UI đã duyệt.

### 14.4. Tiêu chí kiểm thử dự kiến

| Test | Mong đợi |
|---|---|
| Login hai quyền | Đúng Shell, sai quyền bị từ chối |
| Chuyển menu | Sidebar không bị tạo lại không cần thiết; nội dung đúng |
| Dialog | Owner đúng, đóng/hủy không ghi dữ liệu ngoài ý muốn |
| Logout tài khoản A, login B | Không còn dữ liệu UI của A; giỏ B đúng; giỏ A vẫn tồn tại SQL |
| Checkout | Thành công mở đúng chi tiết; lỗi giữ giỏ |
| Tác vụ bất đồng bộ | Không cập nhật phiên đã logout |
| Resize/DPI | Không mất nút chính, có cuộn phù hợp |
| Resources | Đổi token cập nhật các View tham chiếu sau khi nạp lại; không thiếu key |
| Loading/empty/error | Trạng thái rõ ràng, không hiện dữ liệu giả |

## 15. Bước 2.8.9 — Xác nhận baseline chính thức

| Bước | Nội dung | Trạng thái |
|---|---|---|
| 2.8.1 | MVVM + Layered Architecture | Đã duyệt |
| 2.8.2 | Một WPF executable, 3 project chính + 1 test project | Đã duyệt |
| 2.8.3 | Ranh giới và hướng phụ thuộc | Đã duyệt |
| 2.8.4 | Cấu trúc MVVM | Đã duyệt |
| 2.8.5 | Model và ViewModel | Đã duyệt ở mức logic |
| 2.8.6 | Service, Repository, Interface và transaction | Đã duyệt ở mức logic |
| 2.8.7 | Navigation, Dialog, UserSession | Đã duyệt |
| 2.8.8 | Resources, Shared Components, resize | Đã duyệt; thông số thẩm mỹ linh hoạt |
| 2.8.9 | Hoàn thiện Software-Structure.md v1.0 | Hoàn tất tài liệu |
| 2.9 | Design Review | Chưa thực hiện |
| 3.1 | Khởi tạo Solution, build | Chưa thực hiện |
| 2.7 | MQTT Design | Tạm hoãn |

### 15.1. Bản đồ cấu trúc mã nguồn tổng hợp

Tên file là baseline logic, không yêu cầu tạo mọi file ngay. Các mục tùy chọn chỉ tạo khi cần. Các file XAML có code-behind tương ứng khi WPF yêu cầu; không đặt nghiệp vụ trong code-behind.

```text
SingleStoreSupermarket/
├── SingleStoreSupermarket.sln
├── README.md
├── .gitignore
├── docs/                           # giữ nguyên các tài liệu hiện có
│   └── 02-System-Design/
│       ├── UI-Design.md             # v1.3
│       ├── UI-Assets/
│       ├── MQTT-Design.md           # tạm hoãn
│       └── Software-Structure.md    # v1.0
├── database/                       # giữ nguyên SQL hiện hành
├── src/
│   ├── Supermarket.WPF/
│   │   ├── Supermarket.WPF.csproj
│   │   ├── App.xaml
│   │   ├── App.xaml.cs
│   │   ├── MainWindow.xaml
│   │   ├── MainWindow.xaml.cs
│   │   ├── Views/
│   │   │   ├── Login/LoginView.xaml
│   │   │   ├── Admin/
│   │   │   │   ├── AdminShellView.xaml
│   │   │   │   ├── DashboardView.xaml
│   │   │   │   ├── ProductManagementView.xaml
│   │   │   │   ├── ProductFormDialog.xaml
│   │   │   │   ├── CategoryManagementDialog.xaml
│   │   │   │   ├── OrderManagementView.xaml
│   │   │   │   └── OrderDetailView.xaml
│   │   │   ├── Customer/
│   │   │   │   ├── CustomerShellView.xaml
│   │   │   │   ├── ShoppingView.xaml
│   │   │   │   ├── ProductDetailDialog.xaml
│   │   │   │   ├── CartView.xaml
│   │   │   │   ├── CheckoutDialog.xaml
│   │   │   │   ├── OrderHistoryView.xaml
│   │   │   │   └── OrderDetailView.xaml
│   │   │   └── Shared/             # confirm, error, loading, empty khi cần
│   │   ├── ViewModels/
│   │   │   ├── MainViewModel.cs
│   │   │   ├── Login/LoginViewModel.cs
│   │   │   ├── Admin/
│   │   │   │   ├── AdminShellViewModel.cs
│   │   │   │   ├── DashboardViewModel.cs
│   │   │   │   ├── ProductManagementViewModel.cs
│   │   │   │   ├── ProductFormViewModel.cs
│   │   │   │   ├── CategoryManagementViewModel.cs
│   │   │   │   ├── OrderManagementViewModel.cs
│   │   │   │   └── OrderDetailViewModel.cs
│   │   │   ├── Customer/
│   │   │   │   ├── CustomerShellViewModel.cs
│   │   │   │   ├── ShoppingViewModel.cs
│   │   │   │   ├── ProductDetailViewModel.cs
│   │   │   │   ├── CartViewModel.cs
│   │   │   │   ├── CheckoutViewModel.cs
│   │   │   │   ├── OrderHistoryViewModel.cs
│   │   │   │   └── OrderDetailViewModel.cs
│   │   │   └── Shared/             # base VM nếu cần
│   │   ├── Navigation/
│   │   │   ├── INavigationService.cs
│   │   │   ├── NavigationService.cs
│   │   │   ├── NavigationStore.cs  # có thể gộp
│   │   │   ├── IDialogService.cs
│   │   │   └── DialogService.cs
│   │   ├── Resources/              # xem mục 14
│   │   ├── Controls/               # xem mục 14
│   │   ├── Commands/               # nếu cần ngoài Toolkit
│   │   ├── Converters/
│   │   └── Assets/{Logo,Icons,Images}/
│   ├── Supermarket.Core/
│   │   ├── Supermarket.Core.csproj
│   │   ├── Models/
│   │   │   ├── User.cs
│   │   │   ├── Category.cs
│   │   │   ├── Product.cs
│   │   │   ├── Cart.cs
│   │   │   ├── CartItem.cs
│   │   │   ├── Order.cs
│   │   │   └── OrderItem.cs
│   │   ├── Enums/{UserRole,OrderStatus}.cs
│   │   ├── Interfaces/
│   │   │   ├── IUserRepository.cs
│   │   │   ├── ICategoryRepository.cs
│   │   │   ├── IProductRepository.cs
│   │   │   ├── ICartRepository.cs
│   │   │   ├── IOrderRepository.cs
│   │   │   ├── ICheckoutRepository.cs     # có thể gộp
│   │   │   ├── IStatisticsRepository.cs   # có thể gộp
│   │   │   └── IUserSession.cs
│   │   └── Services/
│   │       ├── AuthService.cs
│   │       ├── CategoryService.cs
│   │       ├── ProductService.cs
│   │       ├── CartService.cs
│   │       ├── OrderService.cs
│   │       ├── StatisticsService.cs
│   │       └── UserSession.cs
│   └── Supermarket.Infrastructure/
│       ├── Supermarket.Infrastructure.csproj
│       ├── Data/SqlConnectionFactory.cs
│       ├── Repositories/
│       │   ├── UserRepository.cs
│       │   ├── CategoryRepository.cs
│       │   ├── ProductRepository.cs
│       │   ├── CartRepository.cs
│       │   ├── OrderRepository.cs
│       │   ├── CheckoutRepository.cs     # nếu tách hợp đồng
│       │   └── StatisticsRepository.cs   # nếu tách hợp đồng
│       └── Messaging/                   # MQTT sau
└── tests/Supermarket.Tests/
    └── Supermarket.Tests.csproj
```

### 15.2. Quyết định duyệt và phần còn mở

- Đã duyệt: một MainWindow, hai Shell theo quyền, ContentControl + UserControl + DataTemplate; DialogService; UserSession trong RAM; logout xóa session nhưng giữ giỏ SQL; tài nguyên tập trung và thành phần tái sử dụng; resize; thiết kế linh hoạt; MQTT tạm hoãn.
- Đã duyệt: giỏ lưu theo tài khoản (Q26 v1.3), 7 Model logic, 6 Service nghiệp vụ, nguyên tắc transaction tạo đơn/trừ kho/làm trống giỏ; thanh toán mô phỏng trong OrderService. UserSession là thành phần hỗ trợ, không phải Service nghiệp vụ thứ bảy.
- Chưa xác minh: schema SQL thực tế, khóa và kiểu dữ liệu, constraint giỏ hàng, cơ chế lưu thanh toán, truy vấn thống kê theo thời gian, kết quả transaction hiện hành. Không tự thay đổi bảng.
- Chưa chốt: phiên bản SDK/.NET và NuGet, chữ ký phương thức cụ thể, quyết định tách/gộp CheckoutRepository và StatisticsRepository, NavigationStore, thông số giao diện cuối cùng, các chi tiết kỹ thuật đã được đánh dấu đề xuất.
- Q16/Q31: giữ nguyên lựa chọn người dùng; cách diễn giải xác nhận kết quả thanh toán đã mô phỏng tại checkout (không thanh toán lần hai) cần đối chiếu SRS. Mốc ngày ghi nhận doanh thu còn là đề xuất.

### 15.3. Checklist chuyển sang bước 2.9

- [ ] Đối chiếu SRS, System-Architecture, Database-Design, Database-Implementation, UI-Design v1.3 và tài liệu này.
- [ ] Đọc SQL Script gốc để xác minh bảng/cột/kiểu dữ liệu, ràng buộc và ánh xạ 7 Model logic.
- [ ] Kiểm tra SQL Transaction có tạo đơn, lưu chi tiết, trừ kho, làm trống giỏ nguyên tử và rollback an toàn; kiểm tra đồng thời.
- [ ] Đối chiếu Q16/Q31, mốc ngày doanh thu và quy tắc quyền/sở hữu dữ liệu; ghi nhận mọi điểm chưa thống nhất.
- [ ] Kiểm tra hướng Project Reference, luồng navigation và phạm vi MQTT.
- [ ] Xác nhận kết thúc System Design trước khi tạo/build project thực tế.

### 15.4. Cập nhật GitHub

Lưu file này tại `docs/02-System-Design/Software-Structure.md`. Không cần thay đổi UI-Assets, SQL Script hoặc các tài liệu khác chỉ để cập nhật baseline này. Kiểm tra thư mục repository trước khi chạy:

```powershell
git status
git add docs/02-System-Design/Software-Structure.md
git commit -m "docs: finalize software structure design v1.0"
git push
```

### 15.5. Giới hạn xác minh

Bản v1.0 được chỉnh trực tiếp từ Software-Structure-v0.5.md và đối chiếu UI-Design-v1.3/UI-Design.md. Chưa kiểm tra repository trực tiếp, SRS/schema SQL cuối, chưa tạo/build project hoặc chạy test. Đây là baseline thiết kế đã duyệt, không phải xác nhận hệ thống đã triển khai. Bước 2.9 vẫn bắt buộc trước khi chốt thiết kế tổng thể.
