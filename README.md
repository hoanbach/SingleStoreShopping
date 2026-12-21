# SingleStoreSupermarket — Aurafarming Store

Ứng dụng WPF một cửa hàng, dùng SQL Server trong môi trường demo nội bộ. M05 ACCEPTED WITH EXCEPTION, M06–M09 ACCEPTED & MERGED. **ORD-01 ACCEPTED ngày 20/12/2026**, Build 0 lỗi/0 cảnh báo, 256 Passed/0 Failed/0 Skipped và NuGet Audit trực tuyến. Chủ dự án đã giao M10 Dashboard. DPI Windows còn chờ xác minh.

## Kiểm tra ORD-01 — Quản lý đơn Admin

Giữ WPF và Integration Test trỏ đúng `SingleStoreSupermarket_Test`, chạy Solution bằng F5 trong Visual Studio 2022. Dữ liệu kiểm thử tự động dùng fixture riêng và được dọn sau khi chạy.

1. Đăng nhập Admin, chọn icon **Quản lý đơn hàng**. Đối chiếu mã, khách, ngày, số món, tiền vi-VN và trạng thái với SQL. Tìm theo mã hoặc tên khách, kết hợp bộ lọc, Làm mới và kiểm tra số lượng theo trạng thái. Thử từ khóa không có kết quả.
2. Mở một đơn **Chờ xác nhận**, kiểm tra sản phẩm, tên/giá lúc mua, số lượng, tổng tiền, ảnh hoặc khung thay thế, người nhận tại quầy và thanh toán mô phỏng đã ghi nhận.
3. Bấm **Chuyển sang Đã xác nhận**, thử Hủy trước rồi xác nhận. Bấm nhanh nhiều lần để kiểm tra một lần xử lý. Từ Đã xác nhận, chọn **Xác nhận giao hàng và hoàn tất** sau khi giao tại quầy. Đơn hoàn tất khóa nút cập nhật. Đối chiếu tồn, dòng đơn và PaymentStatus trước/sau.
4. Dùng hai ứng dụng Admin mở cùng đơn Chờ xác nhận. Ứng dụng thứ nhất xác nhận trước, ứng dụng thứ hai thao tác từ trạng thái cũ phải báo xung đột và tải lại trạng thái. Mỗi bước tiếp theo cần xác nhận mới.
5. Đăng nhập Customer sở hữu đơn, làm mới hoặc mở lại Lịch sử/Chi tiết để thấy trạng thái Admin đã lưu. Thử quay lại danh sách Admin, mở đơn khác, logout/login và kiểm tra dữ liệu đúng phiên.
6. Kiểm tra Tab, Enter/Esc trong dialog, loading, lỗi kết nối, cửa sổ 1280×760 và 900×600, cuộn, DPI 100/125/150% và XAML Binding Failures. Khi chưa xác minh được cập nhật, dùng Làm mới để đọc trạng thái trước khi thử tiếp.

Luồng cập nhật đi từ View qua ViewModel, OrderService kiểm tra phiên Admin và OrderRepository kiểm tra quyền SQL. UPDATE ràng buộc trạng thái kỳ vọng bảo vệ hai phiên thao tác cùng đơn. Nếu mất phản hồi, UI yêu cầu đọc lại trạng thái để xác minh.

## Kiểm tra M09 — Checkout

Chỉ dùng `SingleStoreSupermarket_Test`: WPF đọc `SUPERMARKET_DB_CONNECTION_STRING`, Integration Test đọc biến riêng/file local như phần cấu hình bên dưới. Đặt hàng thật trong **database test** làm giảm tồn và tạo đơn; không trỏ WPF tới database chính để nghiệm thu.

1. F5, đăng nhập Customer, chọn hàng và vào Giỏ hàng. Đặt hàng chỉ mở khi giỏ có hàng đủ điều kiện, không đang tải/ghi và không có lỗi. Dialog Checkout hiện tên Customer, đúng dòng hàng/số lượng/giá/tổng vi-VN, ảnh hoặc placeholder; chỉ nhận tại quầy và thanh toán mô phỏng. Quay lại/Esc trước xác nhận không ghi SQL.
2. Kiểm tra Tab/Enter/Esc/focus, Owner/modal, đóng khi đang xử lý, resize và DPI 100/125/150%, XAML Binding Failures. Bấm xác nhận nhanh nhiều lần: chỉ một lần xử lý. Bộ test đã kiểm tra chống nhấn lặp, cancellation, Owner/modal và binding, nhưng không thay thế F5/DPI thật.
3. Trước khi xác nhận, dùng phiên Admin khác **trên DB test** đổi giá/tồn/ngừng bán hoặc sửa giỏ ở ứng dụng Customer thứ hai. Xác nhận cũ phải dừng, giữ giỏ và tải lại dữ liệu mới; chỉ xác nhận tiếp sau “Tôi đã xem lại”. Hàng thiếu tồn/ngừng bán phải quay lại giỏ điều chỉnh; không tự giảm/xóa số lượng. Giá/tồn đã đổi dù còn đủ vẫn yêu cầu xem lại theo quyết định M09.
4. Sau khi xác nhận thành công, ghi lại mã đơn, kiểm tra Pending/Paid, tên và giá lúc mua, tồn kho, giỏ và mini-cart. Mở **Xem chi tiết đơn**, đối chiếu mã và ngày đặt, trạng thái, ảnh hoặc khung thay thế, đơn giá, số lượng, thành tiền và tổng tiền. Kiểm tra nhận tại quầy bằng mã đơn, thanh toán mô phỏng và không có nút hủy. Thử **Làm mới**, thu nhỏ cửa sổ, cuộn hai cột và kiểm tra thanh tổng tiền luôn hiện.
5. Khi lỗi kết nối trước COMMIT: không báo thành công, kiểm tra/tải lại trước xác nhận mới. Khi kết quả COMMIT chưa rõ: không gửi lại lệnh đặt; chỉ dùng **Kiểm tra kết quả**. Bộ test đã gây lỗi giữa transaction, tranh tồn giữa hai Customer, cùng giỏ từ hai connection và mất phản hồi sau commit; chưa giả lập ngắt mạng vật lý bằng tay.
6. Sau khi rời chi tiết, chuyển **Mua sắm → Lịch sử** và tìm mã đã ghi. Bấm **Xem chi tiết**, rồi **Lịch sử đơn hàng** để quay lại. Đóng ứng dụng, đăng nhập lại cùng Customer và kiểm tra vẫn xem được đơn. Thử Customer khác để xác nhận mỗi tài khoản chỉ thấy đơn của mình.
7. Kiểm tra lọc trạng thái, Làm mới, trường hợp chưa có đơn hoặc không tìm thấy mã. Thu nhỏ cửa sổ để xác nhận nút Xem chi tiết vẫn thấy đầy đủ và Theo dõi nhanh chuyển xuống dưới bảng.

Luồng: CartView/CartViewModel → CheckoutDialogService (Scoped, Owner/UI thread) → CheckoutViewModel → CheckoutService (Scoped theo phiên) → OrderRepository (ADO.NET, transaction Serializable). CartService cùng điều phối thao tác trong ứng dụng; khóa SQL và CartItemId bảo vệ giữa nhiều ứng dụng. Transaction đọc/khóa giỏ và sản phẩm, kiểm tra toàn bộ dữ liệu kỳ vọng, tạo Orders/OrderItems, trừ kho có điều kiện và xóa đúng dòng; rollback toàn bộ nếu chưa commit. Khi đã gửi COMMIT, hủy UI không được biến kết quả thành thất bại giả; đối soát OrderId + UserId chỉ đọc trước khi cho yêu cầu mới. Không thay schema/package.

`PaymentSimulator` mặc định thành công cho demo, không thu tiền thật; nhánh thất bại dùng simulator thay thế trong test. RequestId/kết quả yêu cầu đang xử lý giữ trong RAM theo scope; không có nhật ký request bền vững qua tắt máy. Sau mở lại đọc giỏ SQL; các CartItemId đã tiêu thụ không được phát lại. Giữ mã đơn đã nhận để đối soát thủ công nếu ứng dụng bị kết thúc trong lúc kết quả chưa rõ. DEP-01 (least privilege) vẫn là ngoại lệ Windows Authentication demo local, cần xử lý trước Deployment ngoài môi trường đã duyệt.

## Kiểm tra M08 — Shopping Cart

Giữ `SUPERMARKET_DB_CONNECTION_STRING` trỏ `SingleStoreSupermarket_Test`, mở Solution trên Visual Studio 2022 và F5 bằng tài khoản Customer. Không dùng database chính cho thử nghiệm ghi.

1. Mở Giỏ hàng: đối chiếu dòng SQL, ảnh hoặc placeholder vector, giá vi-VN, tổng số lượng và tổng tiền; giỏ rỗng có hướng dẫn. Danh sách cuộn riêng, cửa sổ hẹp có cuộn ngang bảng và cuộn dọc tóm tắt.
2. Dùng +/- hoặc nhập số nguyên rồi Enter/rời ô để lưu. Esc trả về số đã lưu. Tối thiểu 1; tối đa tồn hiện hành. Số thập phân, 0, âm, vượt tồn hoặc vượt INT không được gửi lưu. Nút +/- khóa ở biên, các thao tác ghi chống nhấn lặp.
3. Nếu hàng hết/ngừng bán hoặc số đang lưu vượt tồn mới, giỏ giữ dòng và cảnh báo. Nhập số lượng hợp lệ hoặc chủ động xóa; không tự giảm/xóa. Dùng Admin trên DB test thay giá/tồn/trạng thái, rồi Làm mới để kiểm tra. Xung đột giữa hai ứng dụng trả thông báo và tải lại thay vì âm thầm ghi đè.
4. Quay lại Shopping kiểm tra mini-cart, rồi logout/login cùng tài khoản, đổi Customer và đóng/mở ứng dụng để xác nhận giỏ SQL được giữ và tách theo tài khoản. Không trừ kho khi chỉnh giỏ. Khi bàn giao M08 nút Đặt hàng bị khóa; từ M09 nút được nối Checkout theo checklist phía trên.
5. Kiểm tra Tab, Enter/Esc, resize, DPI 100/125/150% và Debug → Windows → XAML Binding Failures. Các test tự động không thay thế nghiệm thu F5/DPI/khởi động lại ứng dụng thật.

Luồng: CartView → CartViewModel/CartItemViewModel → CartService (Role/UserId phiên, điều phối đọc/ghi trong ứng dụng) → CartRepository (SQL tham số, kiểm tra sở hữu và Quantity kỳ vọng) → SQL Server. Thumbnail được chuẩn bị ngoài UI thread, tái sử dụng cache M07. Sau ghi đọc lại SQL; khi quay về Shopping, cùng CartService bảo đảm lượt đọc mini-cart chờ thao tác ghi đang chạy. Không thêm package hoặc schema.

## Kiểm tra giao diện nền tảng M04.4.D

Mở `SingleStoreSupermarket.sln` bằng Visual Studio 2022 và nhấn F5: từ M05.4, `MainWindow` hiển thị LoginView với logo và ảnh nền đã cung cấp. Chủ dự án đã nghiệm thu trực quan LoginView ngày 11/12/2026. Để xem hai Shell và Dialog mà không thêm đăng nhập giả vào ứng dụng, mở **Test Explorer**, tìm `PreviewShellAndDialogsWhenDebuggingSelectedTest`, nhấp phải **Debug Selected Tests**. Test mở `MainWindow` và cửa sổ điều khiển riêng của Test Project. Bấm **Mở Admin Shell** hoặc **Mở Customer Shell** để xem DataTemplate, bấm **Dialog xác nhận/thông báo** để kiểm tra modal, Owner, focus, Enter/Esc; bấm **Đăng xuất** để kiểm tra trở về LoginView. Thử đổi kích thước, DPI và xem **Debug → Windows → XAML Binding Failures**. Đóng cửa sổ điều khiển để kết thúc test. Khi chạy **Run All** thông thường, fixture này kết thúc ngay và không xác nhận kiểm tra trực quan.

Sidebar Admin và Customer dùng logo Aurafarming đã duyệt cùng icon vector WPF do chủ dự án cho phép vẽ ở M06. Rê chuột lên từng icon khoảng 300 ms để xem Tooltip bên phải, dùng Tab để kiểm tra focus và bấm các nút để kiểm tra điều hướng/Selected. Các icon là `Geometry` trong `Resources/SidebarIcons.xaml`, không lấy ảnh mockup làm tài nguyên ứng dụng.

## Kiểm tra M06 bằng Visual Studio 2022 và SSMS

M06 chỉ migration/seed trên `SingleStoreSupermarket_Test`, không thay đổi database chính. Trên máy hiện tại đã chạy `05_MigrateProductsForM06_Test.sql`, `06_SeedCatalogSamples_Test.sql`, repair Unicode có guard `07_RepairCatalogSeedUnicode_Test.sql` do lần seed đầu sai code page và `SeedCatalogImages_Test.ps1`. Có 7 bảng, 6 danh mục, 9 sản phẩm; 5 ảnh mẫu trong SQL, 4 giá nhập legacy giữ NULL. Máy khác cần xác nhận instance/database test và kiểm tra script trước khi chạy; dùng `sqlcmd -f 65001` cho script UTF-8. Không chạy `01_CreateDatabase.sql` bản gốc trên database đang có dữ liệu.

Trong Visual Studio, đặt `SUPERMARKET_DB_CONNECTION_STRING` trỏ **database test**, mở lại IDE rồi F5. Đăng nhập Admin bằng tài khoản seed đã cấp; mở **Quản lý sản phẩm** và kiểm tra:

1. ADM-02: danh sách, tìm tên, lọc danh mục/tồn kho, các trạng thái còn hàng/sắp hết/hết hàng/ngừng bán, loading và dữ liệu trống; kiểm tra không có panel sửa bên phải.
2. ADM-D01: thêm/sửa với tên, danh mục, giá nhập/bán, tồn kho tuyệt đối và nút +/-; giá bán thấp hơn giá nhập phải cảnh báo nhưng vẫn cho lưu. Sản phẩm cũ chưa có giá nhập được để trống, không tự đổi thành 0.
3. Chọn ảnh JPG/PNG/WebP thật, xem preview, Lưu, đóng/mở lại ứng dụng rồi sửa lại sản phẩm để kiểm tra ảnh vẫn còn. Ảnh trống/hỏng hiện khung “Chưa có ảnh”. File tối đa 5 MiB; ảnh được tối ưu tối đa 2 MiB rồi ghi vào `Products.ImageData`.
4. ADM-D02: thêm/đổi tên danh mục, thử xóa danh mục có sản phẩm (phải bị từ chối), thử xóa danh mục rỗng. Chọn sản phẩm, điều chỉnh tồn, ngừng kinh doanh và khôi phục bằng form sửa; dữ liệu phản ánh sau khi tải lại.
5. Kiểm tra resize, DPI, Tab/focus, thông báo lỗi, **Debug → Windows → XAML Binding Failures**. Đăng xuất khi ở trang sản phẩm rồi đăng nhập lại; không còn dữ liệu phiên cũ. Không dùng database chính cho thử nghiệm ghi.

WPF chỉ thêm `Imazen.WebP 11.0.0` và `Imazen.WebP.NativeRuntime.win-x64 1.6.1` để giải mã WebP thật trên Windows x64; JPEG/PNG dùng WPF sẵn. WebP được chuẩn hóa JPEG/PNG trước khi lưu SQL. Ảnh mẫu `ảnh gạo.webp` trong repository có nội dung JPEG theo chữ ký file. NuGet Audit online lúc M06 không báo gói dễ tổn thương; kết quả này không thay thế kiểm tra ở thời điểm triển khai.

## Kiểm tra LoginView M05.4 bằng F5

Để thử đăng nhập mà không tác động database chính, cấu hình `SUPERMARKET_DB_CONNECTION_STRING` trỏ tới `SingleStoreSupermarket_Test` trên instance đã xác nhận, rồi khởi động lại Visual Studio từ phiên Windows nhận biến môi trường đó. Dùng tài khoản seed và mật khẩu đã được cấp riêng; không ghi mật khẩu vào repository hoặc ảnh chụp màn hình.

1. Nhấn F5: kiểm tra ảnh quầy rau, logo, màu sắc, chữ tiếng Việt và cửa sổ mở ở Login; thử resize, DPI và xem **Debug → Windows → XAML Binding Failures**.
2. Dùng Tab đi qua Username, PasswordBox, icon con mắt và Đăng nhập; kiểm tra focus. Nhập mật khẩu, bật/tắt icon con mắt rồi nhấn Enter để đăng nhập.
3. Thử sai thông tin: phải ở lại Login và thấy lỗi tiếng Việt; mật khẩu được xóa khỏi ô nhập sau mỗi lần bấm Đăng nhập. Thử Username dài hơn 50 ký tự: nút đăng nhập phải bị khóa. Khi đang xử lý, nút và ô nhập phải bị khóa để tránh gửi lặp.
4. Đăng nhập Admin: vào Admin Shell/Dashboard; đăng xuất: quay về Login sạch. Đăng nhập Customer: vào Customer Shell/Mua sắm; đăng xuất và kiểm tra phiên cũ không còn. Nội dung trang nghiệp vụ trong Shell thuộc milestone sau.

Nút hiện/ẩn dùng icon con mắt vẽ bằng WPF; ô Username và Mật khẩu cũng có icon trong ô nhập. Logo Login sử dụng file PNG tách nền do chủ dự án cung cấp. Chủ dự án xác nhận M05.4 đạt 19/20 nội dung thủ công, 0 FAIL; chỉ còn thao tác nhấn đăng nhập lặp chưa thử thủ công. Test tự động M05.5 đã kiểm tra nút bị vô hiệu và Repository chỉ được gọi một lần khi xác thực đang chờ.

M05 **ACCEPTED WITH EXCEPTION** ngày 11/12/2026: 114 test Passed, Build 0 error/0 warning theo lần kiểm tra có thay đổi code; SQL-02 được chủ dự án chấp nhận với ngoại lệ Windows Authentication local. Tài khoản kết nối hiện có quyền `sysadmin`/`db_owner`; việc dùng principal với quyền tối thiểu nằm ở backlog Deployment `DEP-01` trong Implementation-Plan.md. Không dùng kết nối quyền cao này làm cấu hình triển khai ngoài demo local đã duyệt.

Chủ dự án đã kiểm tra trực quan M04.4 với 12 PASS/0 FAIL; **DPI Scaling chưa kiểm tra** và được chuyển sang giai đoạn UI cùng logo/icon chính thức, nội dung View và tinh chỉnh mockup. M04.5 không chạy lại F5 thủ công; mở Test Explorer và Run All để nghiệm thu lại 60 test nếu cần.

Các phần còn lại sau M04: hoàn thiện sidebar icon-only cho Admin/Customer bằng logo/icon chính thức, Tooltip trên icon thật, nội dung các View và kiểm thử DPI trong giai đoạn UI; kiểm thử ánh xạ SQL–enum khi Repository thật được triển khai. Không dùng ảnh mockup làm asset runtime khi chưa được duyệt.

## Cấu hình kết nối local (M03)

Ứng dụng đọc `SUPERMARKET_DB_CONNECTION_STRING` khi cần tạo kết nối tới database được cấu hình; khi nghiệm thu Login M05, biến này phải trỏ tới `SingleStoreSupermarket_Test` như phần hướng dẫn F5 ở trên. Integration Test ưu tiên `SUPERMARKET_TEST_DB_CONNECTION_STRING`; nếu biến này thiếu, Test Project đọc file local `tests/Supermarket.Tests/database-test.local.txt`. Test luôn từ chối database không tên `SingleStoreSupermarket_Test`. Biến môi trường và file local không được lưu trong Git. Nếu dùng file `.env` để tự quản lý biến môi trường, file đó đã được `.gitignore` loại trừ; ứng dụng không tự nạp `.env`.

Ví dụ cho máy SQL Server local đã được chủ dự án xác nhận, dùng Windows Authentication và không chứa mật khẩu:

```powershell
$env:SUPERMARKET_DB_CONNECTION_STRING = 'Server=.\SQLEXPRESS01;Database=SingleStoreSupermarket;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
$env:SUPERMARKET_TEST_DB_CONNECTION_STRING = 'Server=.\SQLEXPRESS01;Database=SingleStoreSupermarket_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
```

SQL Server local hiện dùng chứng chỉ chưa được Windows tin cậy. `Encrypt=True` vẫn mã hóa đường truyền, nhưng `TrustServerCertificate=True` bỏ bước xác thực danh tính server; chỉ dùng cách này trong demo local/LAN tin cậy. Trên máy khác hoặc môi trường thật, cài chứng chỉ được tin cậy và dùng `TrustServerCertificate=False`. Nếu chọn biến môi trường, Visual Studio cần được mở từ phiên shell đã đặt biến hoặc khởi động lại sau khi thiết lập biến cho tài khoản Windows; cửa sổ đang mở không tự nhận biến mới.

Để Test Explorer chạy integration test khi mở Visual Studio từ Start Menu, tạo `tests/Supermarket.Tests/database-test.local.txt` với **một dòng** connection string cho database test. Ví dụ trên máy đã xác nhận:

```text
Server=localhost\SQLEXPRESS01;Database=SingleStoreSupermarket_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=True
```

File này đã được tạo trên máy phát triển hiện tại, nằm trong `.gitignore` và được Build sao chép vào output của **Test Project**. Sau khi chỉnh file, Build Solution rồi Run All trong Test Explorer; không cần đặt biến môi trường. Trên máy khác phải tạo file local tương ứng hoặc đặt biến môi trường. Nếu thiếu cả hai, các integration test cần kết nối SQL sẽ Skipped với thông báo cấu hình thiếu; nếu trỏ sai database, test thất bại trước khi mở kết nối.

Chạy test không cần SQL bằng `dotnet test SingleStoreSupermarket.sln --filter "Category!=Integration"`. Chạy integration bằng `dotnet test SingleStoreSupermarket.sln --filter "Category=Integration"` sau khi database test đã được tạo và seed. Không chạy script 01–02 nguyên bản trên database chính để chuẩn bị test.

Trên máy khác, xác nhận lại instance, quyền Windows Authentication và tên database chính trước khi cấu hình. Database test cần tên chính xác `SingleStoreSupermarket_Test`, schema `dbo` từ **bản sao** của `database/script/01_CreateDatabase.sql` và dữ liệu mẫu từ **bản sao** của `02_SeedData.sql`, trong đó mọi tham chiếu `SingleStoreSupermarket` đã đổi thành `SingleStoreSupermarket_Test`. Kiểm tra các lệnh `CREATE DATABASE`, `USE` và ghi dữ liệu trước khi chạy; không chạy bản gốc để chuẩn bị test. Nếu dùng `sqlcmd` với script UTF-8, thêm `-f 65001` để giữ đúng tên tiếng Việt trong seed; `-C` chỉ dùng cho chứng chỉ local chưa được tin cậy. Sau khi đặt biến môi trường, mở lại Visual Studio 2022 để Test Explorer nhận cấu hình mới.
