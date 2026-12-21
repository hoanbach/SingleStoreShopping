# Implementation Plan — SingleStoreSupermarket

v1.0 | 04/12/2026 | Kế hoạch bàn giao; chưa có kết quả lập trình được xác minh.

## 1. Mục tiêu và điều kiện

Xây dựng Aurafarming Store bằng WPF/C#/SQL Server, MQTT sau; dùng Codex Extension VS Code Windows. Bám AGENTS.md, UI Design v1.3, Software Structure v1.0 và Design Review v1.0. DR-01/02 ưu tiên hơn đề xuất cũ. Mỗi milestone có branch riêng, chủ dự án nghiệm thu trước khi tiếp tục. Không tự push/merge. M00 tiếp nhận chỉ đọc, không tính vào 12 milestone lập trình.

Trạng thái: NOT STARTED → IN PROGRESS → READY FOR REVIEW → ACCEPTED (chỉ khi chủ dự án xác nhận); BLOCKED nếu thiếu điều kiện, FAILED nếu kiểm tra chưa đạt. M00–M04 đã được chủ dự án nghiệm thu. Bản kế hoạch là đề xuất kỹ thuật về trình tự, không bổ sung nghiệp vụ.

## 2. Bảng điều phối

| ID | Branch đề xuất | Phụ thuộc | Trạng thái |
|---|---|---|---|
| M00 | Không cần (chỉ đọc) | Tài liệu local | ACCEPTED |
| M01 | feature/m01-initialization | M00 duyệt | ACCEPTED |
| M02 | feature/m02-dependencies | M01 | ACCEPTED |
| M03 | feature/m03-database-connection | M02, DB test riêng được xác nhận | ACCEPTED |
| M04 | feature/m04-foundation | M03, SQL-01 | ACCEPTED (08/12/2026) — M04.1–M04.5 ACCEPTED |
| M05 | feature/m05-auth-navigation | M04, SQL-02 | ACCEPTED WITH EXCEPTION (11/12/2026); least privilege → DEP-01 |
| M06 | feature/m06-admin-catalog | M05, SQL-03 | ACCEPTED & MERGED (13/12/2026); main đã qua 154 regression tests |
| M07 | feature/m07-customer-catalog | M06, SQL-04 | ACCEPTED & MERGED (15/12/2026); main `fbf82ee39425b1b37b8ba978dd39e0867a1c337e` |
| M08 | feature/m08-shopping-cart | M07, SQL-04 | ACCEPTED & MERGED (16/12/2026); main `42967cd239edb16ed6ab0daf7015df382e7eaa06`, 24/24 F5 PASS |
| M09 | feature/m09-checkout | M08, SQL-05–07, CHK-01 và CUS-03 chỉ đọc | ACCEPTED & MERGED (19/12/2026) · F5 Checkout, Order Detail, Order History đã duyệt · 231 Passed/0 Failed/0 Skipped |
| ORD-01 | feature/ord-01-admin-orders | M09, SQL-05, T02/T14/T15 | ACCEPTED (20/12/2026) · 256 Passed/0 Failed/0 Skipped |
| M10 | feature/m10-dashboard | M09, ORD-01, SQL-08 | NOT STARTED |
| M11 | feature/m11-mqtt | M11 Final Design Baseline được duyệt (M10 tách riêng theo chỉ thị 20/12/2026) | M11.1–M11.4.1 ACCEPTED; M11.4.2 READY FOR REVIEW (284 Non-integration + 23/23 M11 SQL PASS); M11.5 NOT STARTED |
| M12 | feature/m12-final-testing | M11 hoặc ngoại lệ do chủ dự án duyệt | NOT STARTED |

## 3. Chi tiết milestone

### M00 — Tiếp nhận (chỉ đọc)
- Kiểm tra root, Git, file thiết kế, UI-Assets, SQL scripts, solution/csproj, SDK (`dotnet --info`, `dotnet --list-sdks`), môi trường Windows/Visual Studio nếu có. Không restore/build nếu tạo file, không kết nối DB khi chưa cấp phép.
- Đối chiếu SRS/SQL/UI/Structure/Review; ghi đường dẫn và bằng chứng, phân biệt đã đọc với thiếu. Liệt kê SQL-01–09 và mâu thuẫn DR; không sửa tài liệu nguồn.
- Đầu ra: báo cáo tiếp nhận, đề xuất target .NET LTS tương thích SDK/IDE, phương án giữ solution hiện hữu, câu hỏi/blocker. Chủ dự án duyệt trước M01.

### M01 (3.1) — Khởi tạo Solution/Project
- Quyết định chủ dự án ngày 04/12/2026: giữ Visual Studio Community 2022 17.14, target `net8.0-windows` cho WPF và `net8.0` cho ba project còn lại; chấp nhận .NET 8 đã hết hỗ trợ trong demo nội bộ/LAN. Dùng định dạng `.sln`.
- Tái sử dụng solution hợp lệ; tạo 4 project đúng đường dẫn AGENTS, WPF target Windows và thư viện/test target tương thích. Kiểm tra .gitignore, giữ docs/database. Không tạo repo lồng nhau.
- Reference theo kiến trúc; có thể hoàn thiện ở M02 nhưng không vòng phụ thuộc. WPF là startup project. Build bộ khung; chạy cửa sổ mặc định trên Windows nếu cho phép.
- Nghiệm thu: một solution, 4 project, build thành công, kiểm tra startup thủ công hoặc ghi chưa kiểm chứng, không nghiệp vụ/SQL/MQTT. Ghi rõ SDK/target và lệnh.

### M02 (3.2) — NuGet, DI và reference
- Quyết định chủ dự án ngày 04/12/2026: dùng `Microsoft.Data.SqlClient` và ADO.NET thuần, không dùng EF Core. Software-Structure.md cùng Design-Review.md và UI-Design .md v1.3 thay System-Architecture bị thiếu.
- Quyết định M02 ngày 05/12/2026 thay lịch cài package cũ: WPF chỉ dùng CommunityToolkit.Mvvm và Microsoft.Extensions.DependencyInjection; Tests dùng `xunit.v3` thay hoàn toàn xUnit v2 theo phê duyệt bổ sung, cùng xunit.runner.visualstudio và Microsoft.NET.Test.Sdk. Core và Infrastructure không thêm NuGet; `Microsoft.Data.SqlClient` chỉ cài ở M03. Áp dụng Minimal Dependencies cho các milestone tiếp theo.
- Composition root trong WPF, đăng ký những thành phần đã có; không thêm nghiệp vụ giả. Xác minh reference và restore/build/test smoke. Ghi bảng package/version/lý do.
- Nghiệm thu: restore/build đạt, không vòng reference, smoke test chạy thật; không bí mật hoặc dependency không cần.

| Project | Package trực tiếp | Phiên bản M02 | Mục đích |
|---|---|---|---|
| WPF | CommunityToolkit.Mvvm | 8.4.2 | ObservableObject và Command cho ViewModel ở các mốc UI sau |
| WPF | Microsoft.Extensions.DependencyInjection | 8.0.1 | Composition root trong `App.xaml.cs`, tạo và quản lý MainWindow |
| Tests | xunit.v3 | 3.2.2 | Viết và chạy unit test; thay hẳn xUnit v2 deprecated |
| Tests | xunit.runner.visualstudio | 3.1.5 | VSTest adapter cho `dotnet test` và Test Explorer VS 2022 |
| Tests | Microsoft.NET.Test.Sdk | 17.14.1 | Test platform tương ứng VS 2022 17.14 |

Package hoãn: `Microsoft.Data.SqlClient` đến M03; thư viện biểu đồ chỉ xem xét M10 nếu cần và được duyệt; `MQTTnet` chỉ xem xét M11 sau duyệt thiết kế. Không cài các thư viện ngoài danh sách M02. Package gián tiếp do năm package trên yêu cầu được chấp nhận, không thêm trực tiếp trùng lặp.

### M03 (3.3) — Database test và kết nối
- Đọc DDL, seed, test, transaction scripts; đối chiếu SQL-01/09. Xác nhận instance, DB test riêng và quyền. Nếu cần tạo DB/test schema, trình kế hoạch xin duyệt trước DDL. Không đụng DB thật.
- Cấu hình local qua biến môi trường/cơ chế an toàn, mẫu không chứa secret; SqlConnectionFactory; truy vấn đọc thử trên DB test, ghi schema mapping thật. Chạy các test script đã được duyệt sau kiểm tra tác động.
- Nghiệm thu: kết nối và truy vấn thật, schema mapping tên/kiểu/nullability/PK/FK/constraints; lưu kết quả SQL test (không mặc định 11 PASS). Thiếu DB hoặc quyền: BLOCKED, không báo đạt.
- Quyết định kỹ thuật M03: chỉ thêm `Microsoft.Data.SqlClient` cho Infrastructure; WPF đọc biến môi trường database chính khi cần kết nối, test dùng biến riêng và chặn database khác `SingleStoreSupermarket_Test` trước khi mở kết nối. Test Integration chỉ SELECT. Database test đề xuất trên cùng instance `localhost\SQLEXPRESS01`, cùng DDL/seed 01–02 sau khi chủ dự án xác nhận; không chạy trực tiếp script gốc vào database chính.
- Nghiệm thu M03 ngày 05/12/2026: 7 bảng và seed test đã xác minh, Restore/Build/Test đạt, chủ dự án xác nhận F5/MainWindow và Test Explorer 11 Passed. SQL-01 đã đối chiếu DDL; Model mapping sẽ kiểm tra khi M04 được giao. Nhánh `COMMIT` checkout thật chưa được kiểm thử, thuộc milestone nghiệp vụ checkout.

### M04 (3.4) — Nền tảng mã nguồn
- 7 Model logic theo mapping, enums/DTO cần thiết, interfaces repository, UserSession, MVVM nền tảng, Resources/Styles, navigation/dialog contracts; triển khai tối thiểu cần thiết, không tạo hàng loạt stub.
- Kiểm thử logic độc lập WPF; xác minh ánh xạ SQL-01; kiểm tra XAML resource merge; tài nguyên thiếu hỏi trước.
- Nghiệm thu: build/test đạt, Core không phụ thuộc WPF/Infrastructure, nền tảng dùng được và giao diện resize.
- Quyết định chia bước ngày 06/12/2026: cùng branch `feature/m04-foundation`, commit riêng từng bước; chỉ chuyển bước khi chủ dự án duyệt bước trước.

| Bước | Phạm vi | Trạng thái |
|---|---|---|
| M04.1 | 7 Domain Models, 2 Enums, đối chiếu DDL/SQL-01 và hồi quy M03 | ACCEPTED (06/12/2026) |
| M04.2 | Interfaces, DTOs cần thiết, UserSession | ACCEPTED (06/12/2026) |
| M04.3 | MVVM Foundation: quy ước Toolkit, xác minh dependency/API và hồi quy; không tạo mã mẫu | ACCEPTED (07/12/2026) |
| M04.4 | Navigation, Dialog, UI Resources; ViewModel, Binding, DataContext và Command thực tế cùng kiểm thử tương ứng | ACCEPTED (08/12/2026); A/B/C/D ACCEPTED |
| M04.5 | Integration và nghiệm thu toàn M04 | ACCEPTED (08/12/2026) |

Theo quyết định chủ dự án ngày 07/12/2026, M04.4 chia thành bốn bước trên cùng `feature/m04-foundation`; không thay phạm vi và tiêu chí nghiệm thu M04 toàn phần. Mỗi bước chờ duyệt trước khi triển khai bước sau.

| Bước | Phạm vi | Trạng thái |
|---|---|---|
| M04.4.A | Navigation Foundation: trạng thái root/page riêng, guard phiên/role, DI và unit test | ACCEPTED (07/12/2026) |
| M04.4.B | Dialog Foundation: modal Window dùng chung, Owner, DI, UI thread và STA tests | ACCEPTED (07/12/2026) |
| M04.4.C | UI Resources & Design System | ACCEPTED (07/12/2026) |
| M04.4.D | MVVM Integration & Testing, gồm ViewModel/Binding/DataContext/Command thật và test đã chuyển từ M04.3 | ACCEPTED (08/12/2026) |

M04.4.A được chủ dự án duyệt triển khai ngày 07/12/2026: `AppRegion`, `PageRoute`, `INavigationService : INotifyPropertyChanged`, `NavigationService : ObservableObject` ở WPF; đăng ký Singleton. Test Project đổi riêng sang `net8.0-windows` và tham chiếu WPF để kiểm thử điều hướng tự động; Core và Infrastructure tiếp tục `net8.0`. Navigation giữ tuyến cấp ứng dụng và trang trong Shell tách biệt, kiểm tra phiên/role/OrderId trước khi cập nhật trạng thái, quay lại danh sách từ chi tiết đơn. Theo nghiệm thu điều chỉnh: luồng Logout gọi `UserSession.Clear()` trước; `ResetToLogin()` chỉ xóa tuyến cũ, không tự xóa phiên; không đụng giỏ SQL. Chưa có ViewModel, View, ContentControl, DataTemplate hoặc Binding thật; các phần này và test MVVM thuộc M04.4.D. Không có đăng nhập thật hoặc nghiệp vụ sản phẩm/đơn hàng ở M04.4.A.

M04.4.B được chủ dự án duyệt triển khai ngày 07/12/2026: `IDialogService` và `DialogService` trong WPF cung cấp Confirm/ShowError/CloseOpenDialogs, dùng modal `Window.ShowDialog()` với MainWindow làm Owner, chỉ gọi trên UI thread. Hai Window dùng chung là ConfirmationDialog và MessageDialog; ViewModel tương lai chỉ phụ thuộc interface, không gọi Window trực tiếp. Chỉ một dialog modal hoạt động tại một thời điểm; CloseOpenDialogs idempotent, đóng khi logout trả hủy và kết quả phiên cũ bị vô hiệu. Bốn dialog nghiệp vụ theo UI Design triển khai ở milestone chức năng, không thuộc B. Chủ dự án nghiệm thu B với 40 test Passed; giao diện cơ bản của dialog hiện chưa dùng UI Resources của M04.4.C, review trực quan chờ M04.4.D.

M04.4.C được chủ dự án duyệt triển khai ngày 07/12/2026 sau khi xử lý lỗi MC1000 của output WPF. Năm màu chính thức là `#162A19`, `#FDF1D3`, `#C5D15C`, `#FF8E3F`, `#F4E2B0`; Segoe UI, cỡ chữ 30/26/20/14/12 DIP, spacing 4/8/12/16/24/32 DIP và radius 8 DIP. Năm dictionary `Colors`, `Dimensions`, `Typography`, `ButtonStyles`, `DialogStyles` được merge theo đúng thứ tự trong App.xaml và áp dụng vào hai Dialog dùng chung. Testhost cần một Application/Dispatcher STA dùng chung để nạp `App.xaml`; 5 test mới kiểm tra resource, style và contrast, cộng 40 test hồi quy. NuGet/target/DI/nghiệp vụ/DB không đổi. Chủ dự án xác nhận F5 MainWindow trống và Run All 45 Passed/0 Failed/0 Skipped trên VS 2022; MC1000 không tái hiện trong lần kiểm tra này. Dialog trực quan, focus và resize/DPI vẫn chưa xác minh; chuyển sang M04.4.D. M04.4.C ACCEPTED.

Thiết kế M04.4.D được duyệt và đã triển khai: `MainViewModel` Singleton theo dõi `INavigationService.CurrentRegion`, cung cấp Shell ViewModel hiện hành cho ContentControl cấp ứng dụng; mỗi phiên tạo một `IServiceScope` qua `IServiceScopeFactory`, lấy `AdminShellViewModel` hoặc `CustomerShellViewModel` Scoped và dispose scope khi rời phiên. Shell theo dõi route cấp trang, nhận lệnh Logout, đóng Dialog, xóa UserSession rồi ResetToLogin; scope được dispose và subscription được hủy. `ViewTemplates.xaml` ánh xạ hai Shell ViewModel tới hai Shell UserControl; vùng Login và nội dung trang chưa có ViewModel giữ null cho đến milestone nghiệp vụ. Không tạo đăng nhập giả trong production. `AsyncRelayCommand`, binding, lỗi và Cancellation được kiểm thử bằng fixture Test Project với `TaskCompletionSource`; chưa có I/O nghiệp vụ thực để cần CTS ở production. Fixture trực quan chỉ ở Test Project; kết quả nghiệm thu thủ công M04.4 ghi bên dưới.

Điều chỉnh hai Shell trước nghiệm thu M04.4.D (08/12/2026): Admin và Customer cùng dùng sidebar nền `#162A19`, rộng 80 DIP, bo góc 8 DIP; vị trí logo trên cùng, ba nút route đúng từng vai trò và Logout dưới cùng. Các nút không có nhãn chữ cố định, dùng Tooltip WPF chung bên phải sau 300 ms, AutomationProperties.Name, trạng thái Normal/Hover/Selected/Pressed/Keyboard Focus. `SidebarFrameStyle`, `SidebarIconButtonStyle`, `SidebarToolTipStyle` và Design Tokens được dùng chung. Ảnh mockup trong `docs/02-System-Design/UI-Assets` là tham chiếu, chưa có file logo/icon runtime được duyệt trong WPF; theo yêu cầu chủ dự án chỉ dựng vị trí và nút, chưa tạo/trích xuất/chọn hình thay thế. Phần nhận diện hình ảnh chờ tài nguyên được duyệt.

Nghiệm thu M04.4 ngày 08/12/2026: chủ dự án xác nhận Build 0 error/0 warning, 60 automated tests Passed/0 Failed/0 Skipped; kiểm tra trực quan 12 PASS/0 FAIL, DPI Scaling chưa kiểm tra. Chủ dự án chuyển logo/icon chính thức, tinh chỉnh sidebar sát mockup, nội dung View và DPI sang giai đoạn UI, không chặn nghiệm thu Foundation. M04.5 rà soát tích hợp toàn M04 và chạy lại Restore/Build/Test/NuGet Audit; chỉ đánh dấu toàn M04 ACCEPTED sau khi chủ dự án nghiệm thu M04.5.

Chủ dự án nghiệm thu M04.5 và toàn M04 ngày 08/12/2026: Restore/Build exit 0, 0 error/0 warning; 60 Passed/0 Failed/0 Skipped, gồm 7 SQL Integration Test; NuGet Audit trực tuyến không báo package dễ tổn thương theo nguồn hiện tại. Việc kiểm tra trực quan 12 PASS/0 FAIL là kết quả chủ dự án xác nhận ở M04.4; DPI Scaling chưa kiểm tra. Chuyển sang milestone UI: DPI Scaling, tài nguyên logo/icon chính thức, hoàn thiện sidebar icon-only của Admin/Customer, Tooltip trên icon thật, nội dung các View và đối chiếu mockup. Kiểm thử ánh xạ SQL–enum bằng Repository thật thuộc milestone truy cập dữ liệu tương ứng; M04 chỉ xác minh tên cột, kiểu và nullability của Model.

#### Quy ước MVVM được duyệt cho M04.3 (07/12/2026)

- WPF dùng trực tiếp `CommunityToolkit.Mvvm` 8.4.2 đã có, target `net8.0-windows`; Core giữ `net8.0`, không tham chiếu Toolkit, WPF hoặc Infrastructure. Không viết lại `INotifyPropertyChanged`, `ICommand`, `BaseViewModel`, Command wrapper hoặc ViewModel mẫu. Chỉ tạo lớp nền nếu ViewModel thật về sau phát sinh trách nhiệm chung mà Toolkit không cung cấp.
- ViewModel thật ở M04.4 và các mốc nghiệp vụ kế thừa `ObservableObject`; property thay đổi dùng `SetProperty` hoặc `[ObservableProperty]`, danh sách cần cập nhật dùng `ObservableCollection<T>`. Không đưa mật khẩu/hash vào ViewModel. Không cập nhật collection bound từ luồng nền sai dispatcher.
- Tác vụ đồng bộ dùng `RelayCommand`, I/O dùng `AsyncRelayCommand` với phương thức trả `Task`, không dùng `async void`. `CanExecute` phản ánh trạng thái như `IsBusy`, dữ liệu đầu vào và quyền; khi điều kiện đổi gọi `NotifyCanExecuteChanged()` hoặc dùng `[NotifyCanExecuteChangedFor]` với property generator. Command async mặc định không cho chạy đồng thời; ViewModel vẫn khóa thao tác có thể được gọi qua đường khác, còn checkout cần kiểm soát trùng ở Service/SQL tại M08.
- Bắt và chuyển lỗi dự kiến thành trạng thái hiển thị bằng tiếng Việt trong ViewModel cụ thể; không nuốt exception bất ngờ, không bật `FlowExceptionsToTaskScheduler` để che lỗi. Hủy chỉ áp dụng khi thao tác có thể hủy an toàn; truyền `CancellationToken`, không ghi kết quả cũ sau khi hủy, giải phóng nguồn token khi hết vòng đời. Checkout có kết quả commit không rõ cần quy tắc riêng ở M08.
- `App.xaml.cs` là composition root; đăng ký ViewModel khi có đối tượng thực sự dùng. View nhận `DataContext` qua DI ở ranh giới khởi tạo hoặc DataTemplate; UserControl không tự tạo DataContext khi template đã cấp. Binding dùng ViewModel, không truy cập SQL từ View/ViewModel. MainWindow, Navigation/Dialog và Resources triển khai ở M04.4, không thuộc M04.3.
- M04.4 phải kiểm thử ViewModel/Binding/DataContext/Command thật: PropertyChanged, CanExecute cập nhật, lệnh bất đồng bộ chống chạy lặp, xử lý lỗi và Cancellation phù hợp; tiếp tục hồi quy test cũ. Không tạo test chỉ kiểm tra lại mã thư viện khi chưa có ViewModel ứng dụng.

### M05 (3.5) — Login, Session, Navigation
- SQL-02: xác minh cơ chế mật khẩu, role, trạng thái tài khoản, quyền; không plaintext hoặc tự đổi hash/schema. AuthService/UserRepository; LoginView, MainWindow, hai Shell, route đúng quyền; logout giải phóng cache/session không xóa giỏ SQL.
- Test đúng/sai tài khoản, role, logout/đổi tài khoản, route trái quyền; kiểm tra SQL tham số và không lộ secrets.
- Nghiệm thu: đăng nhập thật DB test, không đăng ký; Admin tới Dashboard, Customer tới Mua sắm (màn chưa triển khai ghi rõ), UI theo login.webp; T01–03/T17 theo phạm vi.

| Bước M05 đã duyệt | Phạm vi | Trạng thái |
|---|---|---|
| M05.1 — User Repository | ADO.NET đọc đúng năm cột Users, tham số `NVarChar(50)`, ánh xạ Role, DI lazy và test chỉ đọc trên DB test | ACCEPTED; commit `6070c99e6324d7999a93a3078e5642272fede5d9`, 73 Passed |
| M05.2 — Authentication Service | Xác minh hash Identity V3 bằng `Microsoft.Extensions.Identity.Core` đã được chủ dự án duyệt; session chỉ tạo sau xác thực | ACCEPTED; commit `6a46f23c3bd2a0d6018670c8f0f65e22c7b4f8e6`, 97 Passed |
| M05.3 — Login ViewModel | Async command, validation, lỗi, cancellation và điều hướng theo phiên | ACCEPTED (10/12/2026); commit `14d6655586630fe7b5c09b8cd6d3db15f9a28e29`, 107 Passed |
| M05.4 — Login UI | LoginView theo mockup; logo/ảnh nền do chủ dự án cung cấp, hiện/ẩn mật khẩu, binding và kiểm tra F5 | ACCEPTED (11/12/2026); chủ dự án xác nhận 19/20 kiểm tra thủ công PASS, 0 FAIL; chặn đăng nhập lặp chưa kiểm tra thủ công |
| M05.5 — Integration & Acceptance | SQL-02 với ngoại lệ đã duyệt, F5, regression, audit và nghiệm thu M05 | ACCEPTED WITH EXCEPTION (11/12/2026); 114 Passed/0 Failed/0 Skipped, Build 0 lỗi/cảnh báo, NuGet Audit sạch |

DDL Users không có cột trạng thái tài khoản; không tự thêm cột hoặc suy đoán cơ chế khóa tài khoản. SQL-02 đã kiểm chứng đọc Users/Role, ba hash Identity V3 trên DB test và luồng UI. Chủ dự án chốt **SQL-02 ACCEPTED WITH EXCEPTION** ngày 11/12/2026: tiếp tục Windows Authentication cho demo local dù tài khoản kiểm tra có `sysadmin`/`db_owner`; least privilege chuyển sang backlog Deployment. Không coi ngoại lệ local là xác minh quyền tối thiểu hoặc cho phép dùng quyền này khi triển khai ngoài local.
M05.5 dùng nghiệm thu UI M05.4 (19/20 PASS, 0 FAIL), thêm test tự động chặn đăng nhập lặp qua nút WPF và đạt 114 test toàn bộ. Thao tác nhấn lặp chưa được chủ dự án kiểm tra thủ công; test tự động đã đạt. Chủ dự án đã nghiệm thu M05.5 và toàn M05 với ngoại lệ SQL-02 ngày 11/12/2026.
M05.3 chỉ nối LoginViewModel với MainViewModel và Navigation; `CurrentViewModel` ở Login vẫn `null`. M05.4 dùng `ActiveViewModel` để hiển thị LoginView qua DataTemplate mà vẫn giữ trạng thái Shell riêng. Chủ dự án đã nghiệm thu F5/Login UI ở M05.4; M05.5 không tự chạy lại F5 trực quan.

### M06 (3.6) — Admin sản phẩm/danh mục
- SQL-03: giá nhập/bán, tồn nguyên không âm, trạng thái, ảnh, FK; Product/CategoryRepository và Service; quản lý, tìm/lọc, Add/Edit dialog chung, ngừng bán, chỉnh kho tuyệt đối/delta, dialog danh mục.
- Cảnh báo dưới giá nhập không cấm; chỉ xóa danh mục rỗng. Không panel sửa cũ. Ảnh tùy chọn nhưng thiếu tài nguyên hỏi trước.
- Nghiệm thu: thao tác lưu thật, dữ liệu lỗi bị từ chối, kiểm tra danh mục đang dùng, kho đồng thời không ghi đè sai; test T04–06. So sánh ảnh ADM-02 WEBP, ADM-D01, ADM-D02; ảnh lọc cũ chỉ tham khảo filter.

Triển khai M06 đã được chủ dự án giao trên `feature/m06-admin-catalog`. SQL-03 đã kiểm tra trên `SingleStoreSupermarket_Test`: `CostPrice DECIMAL(18,2) NULL CHECK >= 0` và `ImageData VARBINARY(MAX) NULL`, bảo toàn bốn giá nhập cũ NULL; ảnh trực tiếp trong SQL. Form mới bắt buộc giá nhập, form sửa cho phép giữ NULL legacy; cảnh báo bán dưới giá nhập nhưng vẫn lưu. Ảnh đầu vào JPG/JPEG/PNG/WebP tối đa 5 MiB, kiểm tra magic, tối ưu về JPEG/PNG tối đa 2 MiB; tile "Chưa có ảnh" do chủ dự án duyệt. Dùng `Imazen.WebP 11.0.0` và `Imazen.WebP.NativeRuntime.win-x64 1.6.1` chỉ tại WPF theo phê duyệt riêng; Windows x64 là giới hạn runtime.
Chủ dự án cho phép vẽ icon điều hướng/đăng xuất WPF ở M06; `SidebarIcons.xaml` cung cấp Geometry dùng chung cho Admin/Customer, giữ sidebar 80 DIP icon-only, tooltip, focus/selected theo design system và logo đã duyệt. Icon thật vẫn chờ nghiệm thu trực quan trong F5.

Gate kỹ thuật ban đầu 11/12: Restore/Build 0 warning/error; 145/145 automated tests Passed (128 không phụ thuộc SQL, 17 integration trên DB test), NuGet Audit online không báo package vulnerable. SQL-03: giá/tồn/trạng thái/FK, CHECK giá nhập trusted, Category in-use không xóa, stock CAS/delta và ảnh roundtrip được kiểm thử. T04/T05 phần Admin có automated tests; phần Customer của T06 thuộc M07. Startup WPF ẩn đã xác minh process và MainWindowHandle; các mục F5/ảnh, bố cục ADM-02/D01/D02, thao tác lưu sau mở lại ứng dụng, resize/DPI và XAML Binding Failures được theo dõi riêng ở Log.

Nghiệm thu cuối M06 ngày 12/12/2026: chủ dự án duyệt UI quản lý sản phẩm, thêm và sửa sản phẩm, đồng ý hoàn tất M06. Gate mới Restore/Build 0 warning/error, toàn bộ 154/154 test Passed trên DB test có guard, NuGet Audit trực tuyến không báo package vulnerable. UI ADM-02 và ADM-D02 đã được tinh chỉnh ở hai commit riêng. Các mục chưa có xác nhận thủ công cụ thể (ADM-D02 thao tác trực quan, DPI, XAML Binding Failures, lưu ảnh rồi mở lại ứng dụng) tiếp tục ghi trong Log, không được ghi PASS giả.

### M07 (3.7) — Customer mua sắm và giỏ
- SQL-04: giỏ theo tài khoản, unique item, số lượng và quyền sở hữu. Shopping, ProductDetailDialog, Cart; tìm/lọc; hết hàng hiện nhưng khóa mua, ngừng bán không mua. Thêm nhanh 1, gộp dòng, sửa/xóa, tổng tiền, lưu SQL.
- Không trừ kho khi thêm. Logout/tắt app/login lại khôi phục đúng giỏ. Sidebar ba mục; không coupon/favorite.
- Nghiệm thu: test T02/03/06/07, hai tài khoản cách ly, tồn không đổi khi thao tác giỏ; UI theo Shopping/ProductDetail/Cart. Theo quyết định mới, Cart hoàn thiện ở M08; checkout chỉ nối khi CHK-01 được giao.
- Refinement 15/12/2026: đã tái hiện và sửa vòng lặp ItemsSource/SelectedCategory, tách truy vấn lọc sản phẩm khỏi tải danh mục/giỏ, chặn tải đôi khi vào Shell, chuẩn bị thumbnail ngoài UI thread và cache theo nội dung trong phiên. Shopping có banner gradient dùng nguyên ảnh đã duyệt, card toàn chiều rộng và link chi tiết qua ảnh/tên. Gate mới: Build 0 error/0 warning; 170 Passed/0 Failed/0 Skipped; NuGet Audit online không báo vulnerable. Test SQL chỉ đọc đã đổi Tất cả/Rau củ/Trái cây 20 lần, idle 30 giây không phát sinh truy vấn mới. Xem số đo, root cause và checklist F5 tại Log; chưa ACCEPTED.
- Triển khai trên baseline main `e2c3057b6608b23cb9b70d98e73b927ac7815127`: `CustomerCatalogService` dùng lại `ProductRepository` để đọc danh mục/sản phẩm đang kinh doanh, DTO Customer không có giá nhập; `CartService` kiểm tra Role và lấy UserId từ phiên; `CartRepository` thao tác Carts/CartItems bằng SQL tham số, giỏ duy nhất theo UserId, gộp dòng trong transaction và kiểm tra tồn hiện hành khi thêm/sửa. Shopping/Cart ViewModel scoped theo phiên; chi tiết sản phẩm là modal có Owner và đóng khi hết phiên. Không đổi schema, package hoặc DB chính.
- Gate kỹ thuật: Restore/Build exit 0, Build 0 error/0 warning; 160 Passed/0 Failed/0 Skipped (142 không phụ thuộc SQL, 18 integration có guard `SingleStoreSupermarket_Test`); NuGet Audit trực tuyến exit 0 không báo vulnerable. SQL-04 đã kiểm tra bằng integration test trên database test: hai tài khoản tách biệt, thêm đồng thời gộp một dòng, số lượng dương, lưu/đọc qua repository mới, sửa/xóa, từ chối vượt tồn/ngừng bán/hết hàng, tồn không bị trừ. F5 Customer, dialog, resize/DPI, thao tác qua UI và XAML Binding Failures chưa được chủ dự án xác nhận; không đánh dấu ACCEPTED trước nghiệm thu.

### M08 (3.8) — Shopping Cart
- Quyết định chủ dự án ngày 15/12/2026 thay phạm vi M08 cũ: hoàn thiện FR-04/SQL-04 và Cart.webp, tái sử dụng giỏ SQL đã có ở M07. Không triển khai checkout/tạo đơn/thanh toán/trừ kho. Công việc checkout cũ được giữ ở CHK-01 bên dưới, chờ giao riêng; không tự đổi số milestone tiếp theo.
- Giỏ theo Customer đăng nhập; ảnh/tên/giá hiện hành/số lượng/thành tiền/tổng, tăng/giảm/nhập số lượng/xóa. Số lượng tối thiểu 1, tối đa tồn kho hiện hành; dòng cũ vượt tồn/ngừng bán/hết hàng được giữ và cảnh báo, chỉ lưu số hợp lệ hoặc xóa theo thao tác người dùng. Không bịa đơn vị bán nếu DDL không có.
- Chặn ghi đè bằng số lượng kỳ vọng khi UPDATE/DELETE, kiểm tra quyền sở hữu tại SQL và Role tại Service. Chống nhấn lặp, cancellation và kết quả cũ; đọc SQL sau ghi, dùng cùng CartService để mini-cart đọc sau thao tác đang chạy. Giữ giỏ qua logout/tắt app và không trừ kho.
- Cart dùng Design System, formatter vi-VN, thumbnail cache/placeholder và style có sẵn; nút Đặt hàng chưa khả dụng kèm giải thích, không tạo giao dịch giả. Không thay Shell hoặc UI Shopping/ProductDetail đã duyệt.
- Nghiệm thu: CRUD giỏ, giới hạn/biến động tồn và giá, sản phẩm ngừng bán, hai tài khoản tách biệt, CAS đồng thời, lỗi/cancellation/nhấn nhanh, đồng bộ Cart/mini-cart, mở lại qua kết nối/phiên mới, UI/resize/keyboard/Binding và hồi quy M03–M07. SQL chỉ trên SingleStoreSupermarket_Test, không đổi schema/package.
- Gate M08: Restore exit 0; Build exit 0, 0 error/0 warning; 179 Passed/0 Failed/0 Skipped (170 hồi quy + 9 test mới); NuGet Audit online không báo vulnerable. SQL test xác minh số lượng kỳ vọng chặn ghi đè/xóa dòng vừa thay đổi, giá/tồn hiện hành, quyền sở hữu, lưu qua phiên/kết nối mới và không trừ kho/tạo đơn. Test WPF có thao tác nút/Enter/Esc/LostFocus, resize 900×600 và listener Binding. F5 bằng tay, DPI Windows, chạy hai ứng dụng thật và đóng/mở ứng dụng vẫn chờ chủ dự án xác nhận.
- Nghiệm thu cuối 16/12/2026: chủ dự án xác nhận **24/24 mục F5 PASS**, không yêu cầu chỉnh thêm. Final Review chạy lại Restore/Build (0 error/0 warning), 179 Passed/0 Failed/0 Skipped, Audit không báo vulnerable. Commit tài liệu và main/remote M08 cùng `42967cd239edb16ed6ab0daf7015df382e7eaa06`; merge fast-forward không đổi code/config so với bản đã kiểm thử. Ghi nhận này thay trạng thái manual còn chờ ở gate bàn giao phía trên.

### M09 (3.9) — Checkout & Order Creation / CHK-01
- Chủ dự án giao CHK-01 vào M09 trên `feature/m09-checkout` từ main M08 và duyệt bổ sung CUS-03 chỉ đọc ngày 16/12/2026. Phần quản lý đơn của Admin còn ở ORD-01.
- Checkout toàn giỏ Customer, lấy tên người nhận từ tài khoản; chỉ nhận tại quầy và thanh toán mô phỏng một lần. Quyết định mới thay Q27: giá/tồn/nội dung giỏ thay đổi sau khi hiển thị thì từ chối xác nhận cũ, tải mới, yêu cầu “Tôi đã xem lại” rồi xác nhận mới; thiếu tồn/ngừng bán giữ giỏ. Không tự giảm số lượng, không giao hàng/coupon/cổng thanh toán thật.
- `CheckoutService` Scoped phối hợp CartService, IPaymentSimulator và IOrderRepository; guard Role/phiên/sở hữu, số tiền DECIMAL(18,2), khóa thao tác cùng ứng dụng và lưu kết quả từng RequestId trong phiên. Simulator demo mặc định thành công; test thay simulator để xác minh nhánh thất bại, không thêm nút giả lập lỗi vào production.
- `OrderRepository` dùng một connection/Serializable transaction: khóa giỏ/dòng, đối chiếu CartItemId/ProductId/Quantity chính xác; khóa Products theo ID tăng dần, đối chiếu giá/tồn/trạng thái; tạo Order Pending/Paid, OrderItems snapshot, trừ kho có điều kiện và xóa đúng dòng giỏ. Kiểm tra số dòng ghi; lỗi trước COMMIT rollback toàn bộ.
- Nhận OrderId trước COMMIT. Từ lúc gửi COMMIT không hủy theo token UI; lỗi phản hồi được đối soát chỉ đọc theo OrderId + UserId. Chưa rõ kết quả chỉ được “Kiểm tra kết quả”, không tự gửi lại INSERT/thanh toán. CartItemId đã bị xóa sau commit ngăn ứng dụng khác phát lại cùng giỏ; không thêm cột/bảng idempotency.
- `CheckoutDialog` modal dùng Owner/UI thread, thumbnail cache/placeholder/formatter vi-VN và resources hiện có. Đóng khi đang xử lý sẽ yêu cầu hủy rồi đợi kết quả. Thành công đồng bộ Cart/mini-cart và mở chi tiết đơn chỉ đọc, đúng chủ sở hữu.
- Nghiệm thu: SQL-05–07; thành công/empty/không hợp lệ, giá/tồn đổi, ngừng bán, sai quyền/sở hữu, hai Customer tranh tồn, hai kết nối đặt cùng giỏ, Admin đổi giá khi đang khóa, chống nhấn lặp, rollback giữa transaction, hủy trước/sau commit, mất phản hồi và đối soát. Kiểm tra Orders/OrderItems/tồn/giỏ trước–sau, MVVM/DI/Binding/vòng đời/đồng bộ mini-cart; hồi quy M03–M08, Restore/Build/NuGet Audit. Chỉ SQL trên SingleStoreSupermarket_Test; không đổi schema/package.
- Chủ dự án nghiệm thu F5 Checkout, Order Detail và Order History ngày 19/12/2026. DPI Windows chưa có xác nhận riêng và tiếp tục theo dõi ở kiểm thử UI. DEP-01 giữ trong backlog Deployment.
- CUS-04 hiển thị chi tiết chỉ đọc theo `OrderId` và tài khoản. Tên và giá đã chốt lấy từ `OrderItems`. Ảnh hiện hành lấy từ `Products.ImageData` khi xem chi tiết, có khung thay thế khi ảnh thiếu hoặc lỗi. Hiển thị thông tin nhận tại quầy và ba bước theo trạng thái thật. Thao tác chuyển trang chỉ bỏ mã đang xem khỏi điều hướng.
- CUS-03 tải danh sách từ SQL theo Customer khi vào Lịch sử hoặc bấm Làm mới. Sau khi mở lại hoặc đăng nhập lại, Customer xem đơn đã lưu, tìm theo mã, lọc trạng thái, mở chi tiết theo `OrderId` rồi quay lại danh sách. Kiểm tra hai tài khoản tách đơn, lỗi tải và dữ liệu trống. Phần hiển thị tiến trình dựa trên trạng thái đã lưu trong SQL.
- Final Review ngày 19/12/2026 trên `6f65f37e8deec149967ba6fc0de76888ce0e5c83` đạt Restore, Build với 0 lỗi, 0 cảnh báo và **231 Passed/0 Failed/0 Skipped**, gồm 190 ca ngoài SQL và 41 SQL integration. NuGet Audit trực tuyến không báo lỗ hổng ở bốn project. Test WPF kiểm tra cả bố cục rộng/hẹp sau đổi icon. Test Shopping từng timeout đã đạt trong lượt đầy đủ này. CUS-03 và CUS-04 đã hoàn thành và được nghiệm thu trong M09.

### ORD-01 — Quản lý đơn của Admin — ACCEPTED
- Admin xem danh sách và chi tiết, chuyển Pending → Confirmed → Completed tuần tự, xác nhận giao và kết quả thanh toán đã có theo DR-01. Kiểm tra quyền, cập nhật có điều kiện khi cạnh tranh và tải lại UI.
- Kiểm tra T02, T14, T15, quyền chuyển trạng thái và xác nhận không thanh toán hoặc trừ tồn lần hai. Giao diện theo ADM-03/04. CUS-03 và CUS-04 chỉ đọc đã chuyển sang M09.
- Theo phụ thuộc hiện hành, tiếp tục ORD-01 trước M10 Dashboard. OrderHistory thuộc phần M09 đã nghiệm thu.
- Triển khai trên `feature/ord-01-admin-orders` từ baseline `428140a718fb38c1e60bd9778fec333e8b3c7192`. ADM-03 tìm mã/tên khách, lọc trạng thái và tải lại SQL. ADM-04 hiển thị snapshot tên/giá/số lượng, thông tin nhận tại quầy, thanh toán đã ghi nhận và xác nhận bước tiếp theo.
- `OrderService` kiểm tra phiên Admin. `OrderRepository` kiểm tra Role SQL và cập nhật nguyên tử bằng OrderId cùng trạng thái kỳ vọng. Khi xung đột, UI tải lại trạng thái và yêu cầu người dùng kiểm tra trước thao tác mới. Khi lỗi phản hồi, nút cập nhật khóa tới khi Làm mới thành công.
- Restore/Build đạt 0 lỗi, 0 cảnh báo. Toàn bộ **256 Passed/0 Failed/0 Skipped**, gồm 207 ca ngoài SQL và 49 integration. Có 25 ca ORD-01 mới và đủ 231 hồi quy. NuGet Audit online không báo lỗ hổng ở bốn project.
- Chờ chủ dự án nghiệm thu F5 ADM-03/04 theo README, hai phiên Admin cập nhật cùng đơn, Customer làm mới, resize và DPI Windows. Kiểm thử STA và UI Automation đã kiểm tra binding, modal, Hủy/Xác nhận, trạng thái cuối và hai cỡ cửa sổ. DEP-01 tiếp tục trong backlog.
- Ngày 20/12/2026 chủ dự án giao M10 và xác nhận tiếp tục sau khi được hỏi nghiệm thu/tích hợp ORD-01. Ghi ACCEPTED dựa trên kết quả 256 test đã báo cáo. Các mục F5/DPI chưa có kết quả cụ thể tiếp tục được ghi nhận riêng.

### M10 (3.10) — Dashboard
- SQL-08: xác minh cột ngày đặt, trạng thái, tổng tiền, quy ước ngày/múi giờ và ranh giới hôm nay/7/30 ngày; ghi quy ước kỹ thuật. Chỉ Completed theo ngày đặt (DR-02); số liệu lịch sử có thể đổi; tồn 1–4 cảnh báo. Không thêm chart ngoài phạm vi ảnh nếu không cần.
- Nghiệm thu T16, test đơn đặt/hoàn tất khác ngày, biên thời gian, không dữ liệu và tồn 0/1/4/5; UI theo hai ảnh Dashboard.

### M11 (3.11) — MQTT & Transactional Outbox (cổng duyệt riêng)
- Thiết kế chuẩn M11 Final Design Baseline đã được chủ dự án chốt ngày 20/12/2026, chia 5 bước: M11.1 (Outbox Core/DDL/Writer/Repository/Tests), M11.2 (Tích hợp atomic vào `OrderRepository`), M11.3 (MQTTnet Publisher & Dispatcher), M11.4 (Admin Subscriber & UI), M11.5 (E2E & nghiệm thu). Không làm M10 trong phạm vi M11; không triển khai Customer Subscriber hoặc Worker Service độc lập.
- M11.1 đã nghiệm thu trên `SingleStoreSupermarket_Test` (`(local)\SQLEXPRESS`, RCSI OFF): DDL PASS, 9/9 M11.1 SQL Integration Tests PASS, concurrency stress 20/20 PASS.
- M11.2 đã nghiệm thu (PASS Final Code Review).
- M11.3 đã nghiệm thu (PASS Final Code Review).
- M11.4.1 đã nghiệm thu (`PASS — ACCEPT M11.4.1`).
- M11.4.2 triển khai ngày 20/12/2026: sửa triệt để race `StopAsync`/`Start()` của `MqttNetAdminOrderSubscriber` (bỏ lời gọi `DisconnectAndDisposeActiveClientAsync()` thừa để `RunLoopAsync.finally` tự dispose đúng client của vòng lặp cũ); tạo `IUiDispatcher`, `WpfUiDispatcher`, `AdminNotificationItem`, `AdminNotificationViewModel`; tích hợp `EventReceived`/`Reconnected` + reload SQL (đúng màn hình, tôn trọng `!IsUpdating`) + unsubscribe ngay đầu `OnDisposing()` vào `AdminShellViewModel`; bổ sung UI Toast (góc trên phải, tối đa 3, tự ẩn 6s, nút đóng & `"Xem đơn"`) + Notification Drawer (nút chuông, badge chưa đọc, tối đa 50 mục, đánh dấu đã đọc, xóa lịch sử) bằng WPF thuần trên `AdminShellView.xaml`. Release Build 0 lỗi/0 cảnh báo, 201/201 Unit & broker tests PASS, 284/284 Non-integration Tests PASS, 23/23 M11.1–M11.3 SQL Integration Tests PASS. Dừng chờ review M11.4.2 trước M11.5.

### M12 (3.12) — Hoàn thiện và kiểm thử
- Regression toàn bộ T01–18, SQL-09, review kiến trúc/quyền/secret, build Release, kiểm tra UI thật ở Windows (resize, tiếng Việt, lỗi/empty/loading, dialog); sửa lỗi trong phạm vi. Đối chiếu 16 ảnh và đặc tả đã duyệt; không tự thiết kế lại.
- Cập nhật README hướng dẫn chạy, cấu hình mẫu, tài liệu kiểm thử, hướng dẫn demo và giải thích class/luồng; ghi hạn chế direct SQL và MQTT nếu còn.
- Nghiệm thu: tất cả test bắt buộc đạt hoặc ngoại lệ được chủ dự án duyệt rõ ràng; không có lỗi nghiêm trọng còn mở; có hướng dẫn tái lập. Không tuyên bố PASS toàn bộ nếu còn test chưa chạy. Chủ dự án nghiệm thu cuối.

## 4. Cổng kiểm chứng SQL (tất cả chưa kiểm chứng khi bàn giao)

| ID | Kiểm tra | Cổng |
|---|---|---|
| SQL-01 | DDL tên/kiểu/PK/FK/nullability/constraint | M03 trước M04 |
| SQL-02 | Mật khẩu/hash/role/quyền; **ACCEPTED WITH EXCEPTION** cho quyền SQL local | M05; least privilege → Deployment |
| SQL-03 | Giá/tồn/trạng thái/ảnh/danh mục | M06 |
| SQL-04 | Giỏ đúng tài khoản, dòng duy nhất, số lượng | M07 |
| SQL-05 | Đơn/chi tiết/snapshot/thanh toán/nhận hàng | M09 / CHK-01 |
| SQL-06 | Transaction tạo đơn/trừ kho/xóa giỏ, rollback | M09 / CHK-01 |
| SQL-07 | Đồng thời, đặt trùng, retry, giỏ đồng thời | M09 / CHK-01 trước nghiệm thu checkout |
| SQL-08 | Completed theo ngày đặt, ranh giới ngày | M10 |
| SQL-09 | Đối chiếu SRS/script 01–04, chạy lại test trên DB test | M03 và M12 |

## 5. Tiêu chí chung và Git

Mỗi milestone: input đã xác nhận; branch từ baseline đã nghiệm thu; kiểm thử liên quan và regression trước nghiệm thu khi có thay đổi code; ghi test chưa chạy, hướng dẫn manual; diff sạch, không secrets/bin/obj/.vs; cập nhật log và trạng thái; commit local có thông điệp rõ; dừng READY FOR REVIEW hoặc READY FOR REVIEW WITH EXCEPTION đã duyệt. Khi chỉ thay tài liệu và không ảnh hưởng code/cấu hình/môi trường, ghi lại bằng chứng test trước đó thay vì chạy lại. Chủ dự án kiểm tra, chấp nhận hoặc trả lại lỗi, tự push/merge. Không tự tiếp tục. Nếu thiếu điều kiện và chưa có ngoại lệ được duyệt, ghi BLOCKED với phần đã làm và cách gỡ; không thay mục tiêu để vượt cổng.

Thời lượng 8 tuần là mục tiêu dự án, không cam kết ngày hoàn thành khi chưa biết lịch nhóm và môi trường. Ưu tiên M01–M10 trước MQTT; không cắt chức năng đã duyệt nếu chưa có phép.

## 6. Backlog Deployment

| ID | Việc cần làm | Điều kiện hoàn tất |
|---|---|---|
| DEP-01 | Thay tài khoản kết nối demo có `sysadmin`/`db_owner` bằng principal SQL Server riêng với quyền tối thiểu cho các thao tác ứng dụng thật sự sử dụng; tiếp tục bảo vệ cấu hình local ngoài Git | Chủ dự án duyệt phương án danh tính và quyền; kiểm tra quyền thực tế trên môi trường triển khai, xác nhận không có `sysadmin`/`db_owner` hoặc quyền ghi/xóa ngoài nhu cầu, chạy lại các ca tích hợp liên quan. Không sửa quyền ở M05.5. |
