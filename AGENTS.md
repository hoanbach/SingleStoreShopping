# AGENTS.md — SingleStoreSupermarket / Aurafarming Store

Phiên bản 1.5 | 16/12/2026 | Bổ sung quyết định M09 yêu cầu xem lại Checkout khi dữ liệu thay đổi; giữ ngoại lệ SQL-02 local.

## 1. Phạm vi và nguồn sự thật

Bạn là agent lập trình trong VS Code trên Windows. Chủ dự án quyết định nghiệp vụ và nghiệm thu. Đọc README, tài liệu trong docs, database scripts, mã nguồn, AGENTS.md cấp thư mục (nếu có), Implementation-Plan.md và Implementation-Log.md trước khi làm việc. Kiểm tra trạng thái Git và milestone được giao. Không giả định lịch sử chat có sẵn.

Baseline: SRS và System-Architecture hiện hành; Database-Design/Implementation và SQL thực tế; UI-Design v1.3 (Q01–Q35); Software-Structure v1.0; Design-Review v1.0 (DR-01/02 mới nhất). Quyết định đã duyệt mới nhất ưu tiên hơn đề xuất cũ và mockup; schema thực tế quyết định ánh xạ kỹ thuật, không tự đổi nghiệp vụ cho khớp schema. Nếu thiếu tài liệu hoặc mâu thuẫn chưa được giải quyết, ghi đường dẫn, nội dung, tác động và hỏi chủ dự án. Không coi tài liệu nháp là yêu cầu đã duyệt. Không thay thế tài liệu gốc bằng bản tóm tắt này.

## 2. Chính sách làm việc (18 quyết định đã duyệt)

| ID | Quy tắc |
|---|---|
| Q01 | Codex Extension trong VS Code trên Windows, repository local. |
| Q02 | Tự quyết định chi tiết kỹ thuật nhỏ, hỏi trước thay đổi lớn. |
| Q03 | Chỉ triển khai milestone được giao; dừng để nghiệm thu trước milestone tiếp theo. |
| Q04 | Code đơn giản, dễ hiểu, đúng kiến trúc; tránh overengineering. |
| Q05 | CommunityToolkit.Mvvm; kiểm tra phiên bản tương thích. |
| Q06 | Chú thích tiếng Việt ở đoạn quan trọng, giải thích lý do thay vì lặp code. |
| Q07 | Tên biến, class, phương thức bằng tiếng Anh theo chuẩn C#. |
| Q08 | Bám sát ảnh UI tối đa, linh hoạt chi tiết nhỏ; đặc tả đã duyệt ưu tiên hơn ảnh. |
| Q09 | Ưu tiên WPF thuần và ResourceDictionary; hỏi trước khi thêm thư viện UI ngoài. |
| Q10 | Nếu thiếu ảnh/icon, hỏi trước; không tự tìm, tải, tạo hoặc thay thế tài nguyên chưa duyệt. |
| Q11 | Chỉ đề xuất thay đổi schema; phải được chủ dự án duyệt trước. |
| Q12 | Chỉ chạy SQL trên database thử nghiệm riêng đã xác nhận. |
| Q13 | Unit Test và Integration Test SQL; bổ sung kiểm tra UI thủ công. |
| Q14 | Chủ động sửa lỗi trong phạm vi milestone và chạy lại test. |
| Q15 | Branch riêng theo milestone, không lập trình trực tiếp main. |
| Q16 | Tự commit sau kiểm tra; không tự push hoặc merge. |
| Q17 | Cập nhật Markdown sau mỗi milestone. |
| Q18 | Giải thích class chính và luồng nghiệp vụ để chủ dự án bảo vệ đồ án. |

## 3. Kiến trúc bắt buộc

- Một ứng dụng WPF, một solution; `src/Supermarket.WPF`, `src/Supermarket.Core`, `src/Supermarket.Infrastructure`, `tests/Supermarket.Tests`.
- WPF → Core; WPF → Infrastructure ở composition root; Infrastructure → Core; Tests → Core và Infrastructure khi cần. Core độc lập WPF/Infrastructure. Không vòng phụ thuộc.
- View: XAML; ViewModel: binding/command/trạng thái; Core: Model, Enum, Service, Interface; Infrastructure: SQL, repository, MQTT sau. Không SQL trong View/ViewModel; không MessageBox trong Core.
- 7 model logic User, Category, Product, Cart, CartItem, Order, OrderItem; 6 service Auth, Product, Category, Cart, Order, Statistics. UserSession là hỗ trợ. Tên thuộc tính/kiểu ID dựa DDL, không suy đoán. Có thể gộp CheckoutRepository/StatisticsRepository hoặc NavigationStore nếu đủ dùng, ghi lý do.
- MainWindow + hai Shell; ContentControl/UserControl/DataTemplate; DialogService; UserSession RAM, không lưu mật khẩu; logout giải phóng cache và sự kiện, giữ giỏ SQL. Kiểm tra quyền và sở hữu tại Service, không chỉ UI.
- WPF Resources tập trung; UI tiếng Việt, resize, loading/empty/error; dùng async cho I/O, tránh khóa UI, chống nhấn lặp. Không tạo placeholder nghiệp vụ để báo hoàn thành.

## 4. Nghiệp vụ bất biến

- Một cửa hàng, Admin/Customer tài khoản có sẵn, chỉ login/logout, không đăng ký. Nhận tại quầy bằng mã đơn, không giao tận nhà, không hủy sau đặt thành công, không thanh toán thật.
- Dashboard: chỉ đơn Completed theo ngày đặt hàng (DR-02), hôm nay/7/30 ngày; cảnh báo tồn 1–4; hết hàng là 0. Ghi nhãn doanh thu đúng nghĩa; số liệu ngày cũ có thể thay đổi khi đơn hoàn tất.
- Admin: thêm/sửa cùng ProductFormDialog hai chế độ, bỏ panel bên phải; giá bán dưới giá nhập được phép nhưng cảnh báo; ngừng kinh doanh không xóa; số lượng nguyên; hỗ trợ đặt tồn tuyệt đối và tăng/giảm; danh mục dialog riêng, chỉ xóa khi không có sản phẩm kể cả ngừng bán. Ảnh sản phẩm tùy chọn, dùng ảnh mặc định đã được duyệt; nếu chưa có tài nguyên mặc định thì hỏi trước theo Q10 bàn giao.
- Customer: Sidebar Mua sắm/Giỏ hàng/Lịch sử + logo/logout; không yêu thích/coupon; danh mục chỉ trong Mua sắm; hết hàng vẫn hiện nhãn và khóa mua, ngừng bán không mua; chi tiết sản phẩm dialog; thêm nhanh 1.
- Giỏ theo tài khoản lưu SQL Server (UI Q26 v1.3), giữ sau logout/tắt app; thêm/sửa/xóa cập nhật DB, không trừ tồn khi thêm; checkout toàn giỏ. Thông tin nhận tự lấy từ tài khoản; nút Đặt hàng; thành công mở chi tiết. Quyết định M09 ngày 16/12/2026 thay hành vi Q27 cũ: khi xác nhận, nếu nội dung giỏ, giá hoặc tồn thay đổi thì không đặt; thông báo và tải dữ liệu mới để Customer xem lại, xác nhận lại rõ ràng. Thiếu tồn/ngừng bán giữ giỏ, không tự giảm số lượng hoặc thay nội dung đơn đã xác nhận.
- DR-01: mô phỏng thanh toán một lần lúc đặt; Admin xác nhận kết quả đã có và giao hàng khi nhận tại quầy. Pending → Confirmed → Completed, chỉ tuần tự, không thanh toán lại.
- Checkout: cùng SQL transaction tạo đơn/chi tiết, ghi nhận mô phỏng, trừ tồn, xóa đúng dòng giỏ đã đặt; rollback toàn bộ nếu lỗi. Chỉ báo thành công sau commit. Kiểm soát đồng thời, giá snapshot, kiểm tra số dòng update, chống đặt trùng và xử lý kết quả commit không rõ trước retry. Không tự thay schema để hỗ trợ các yêu cầu này.
- MQTT hoãn đến M11; ẩn UI thông báo trước đó, reload từ SQL. Chỉ OrderCreated và OrderStatusChanged; thiết kế MQTT cần duyệt trước tích hợp. SQL là nguồn sự thật, publish sau commit; broker lỗi không rollback đơn, subscriber chỉ reload không lặp ghi.

## 5. An toàn dữ liệu, môi trường và bảo mật

- Không chạy script ghi/xóa/reset trên DB thật hoặc DB chưa xác định. Chủ dự án xác nhận instance, tên DB thử nghiệm và quyền trước khi kết nối/chạy SQL. Kiểm tra script 01–04 và mọi lệnh destructive trước khi chạy; không tự chạy migration/DDL chưa duyệt kể cả test. Không tự cài phần mềm hệ thống, đổi firewall hay quyền máy.
- Đối chiếu SQL-01–09 theo Design-Review trước code phụ thuộc; 11 test PASS từng được báo cáo không phải kết quả chạy lại. Không bịa cột, hash, connection string, test result. Nếu không có DB, ghi BLOCKED; không thay bằng mock để tuyên bố integration PASS.
- SQL tham số, quyền tối thiểu, không plaintext password; xác minh cơ chế hash thực tế. Bí mật lưu local ngoài Git hoặc biến môi trường; chỉ commit cấu hình mẫu không bí mật. Không in secrets trong log. Kiến trúc direct SQL chỉ cho demo có kiểm soát, không coi role phía client là ranh giới bảo mật Internet.
- Quyết định 11/12/2026: SQL-02 **ACCEPTED WITH EXCEPTION** cho môi trường demo local dùng Windows Authentication; tài khoản hiện có quyền `sysadmin`/`db_owner`. Least privilege là backlog Deployment, phải được xử lý trước khi triển khai ngoài môi trường local đã duyệt. Ngoại lệ này không cho phép thay đổi quyền SQL hoặc cấu hình bảo mật khi chưa được chủ dự án duyệt.
- Chỉ sửa trong workspace và phạm vi nhiệm vụ; không xóa file người dùng, không ghi đè thay đổi chưa commit, không reset/clean/force push. Hỏi trước nếu workspace bẩn không rõ nguồn, branch xung đột, hoặc cần quyền ngoài workspace. Cài NuGet tương thích trong dự án được phép; yêu cầu truy cập mạng theo cơ chế phê duyệt của IDE.
- Checkout Windows dùng chung với Visual Studio: không chạy Restore/Build/Test trực tiếp từ tài khoản Codex sandbox khác tài khoản Visual Studio, vì file `bin/obj` do sandbox sở hữu có thể gây MC1000/Access Denied khi VS ghi lại. Dùng cùng tài khoản Windows đang chạy VS hoặc bản sao build riêng; trước khi dọn output, xác minh đúng đường dẫn `bin/obj` đã Git ignore, không đổi ACL hệ thống.

## 6. Minimal Dependencies (áp dụng từ M02)

- Chỉ thêm NuGet khi mã của milestone thực sự sử dụng; ưu tiên API có sẵn trong C#, .NET và WPF. Không cài trước, cài trùng hoặc thêm Package vào Project không cần dùng.
- Chỉ dùng các Package và phụ thuộc gián tiếp đã được chủ dự án duyệt cho milestone. Thư viện ngoài danh sách cần được giải thích và phê duyệt trước; không tự cài phần mềm, SDK hoặc Extension.
- Giữ mã nguồn đơn giản, dễ hiểu, dễ bảo trì; tránh Design Pattern phức tạp khi chưa cần. Package kiểm thử chỉ ở Test Project. `Microsoft.Data.SqlClient` bắt đầu từ M03, MQTTnet chỉ xem xét ở M11 và thư viện biểu đồ chỉ xem xét ở M10 nếu cần và được duyệt.
- M02 dùng `xunit.v3` thay hoàn toàn `xunit` v2 đã deprecated; runner Visual Studio và Test SDK chỉ thuộc Test Project. Không giữ đồng thời hai thế hệ xUnit hoặc thêm runner khác khi VSTest hiện tại đã đáp ứng.

## 7. Quy trình mỗi milestone

1. Đọc tài liệu, log, kiểm tra git status/branch, prerequisites và điểm SQL liên quan. Nếu chưa được giao milestone hoặc milestone trước chưa nghiệm thu, dừng. Tạo/chuyển branch `feature/mXX-short-name` từ baseline đã được chủ dự án xác nhận, không tự merge/pull ghi đè. Nếu branch đã tồn tại, kiểm tra trước khi dùng.
2. Báo kế hoạch ngắn, file dự kiến, rủi ro. Chỉ hỏi quyết định lớn (nghiệp vụ, schema, kiến trúc, phạm vi, tài nguyên thiếu, quyền); tiếp tục phần không bị chặn nếu an toàn.
3. Gom các bước liên quan trong một milestone; không dừng review từng bước nhỏ khi không cần quyết định mới. Viết code và test tập trung vào nghiệp vụ, lỗi biên, rủi ro thực tế; chạy regression trước nghiệm thu milestone có thay đổi code. Sửa lỗi thường trong phạm vi đã duyệt rồi chạy lại test liên quan. Nếu chỉ sửa tài liệu và không đổi code, cấu hình hoặc môi trường ảnh hưởng kết quả, có thể dùng kết quả kiểm thử đã xác minh trước đó, ghi rõ không chạy lại. Không tuyên bố chạy UI nếu chưa quan sát được; phân biệt unit/integration/manual và test chưa thực hiện.
4. Review diff, kiểm tra bí mật, file build, thay đổi ngoài phạm vi; cập nhật Implementation-Log.md và trạng thái kế hoạch ngắn gọn, tránh lặp báo cáo. Chỉ xin quyết định khi thay đổi quan trọng về nghiệp vụ, kiến trúc, database, bảo mật hoặc UI đã duyệt. Commit file thuộc nhiệm vụ khi kiểm tra đạt, không stage bừa toàn repo; nếu blocked/failed, báo trạng thái và không commit như hoàn thành.
5. Báo cáo tiếng Việt ngắn gọn: kết quả, test thật, vấn đề tồn tại, commit hash và việc chủ dự án cần làm. Dừng ở READY FOR REVIEW (hoặc READY FOR REVIEW WITH EXCEPTION khi có ngoại lệ đã được duyệt), không tự đánh dấu milestone ACCEPTED. Chờ chủ dự án nghiệm thu, không tự push/merge; chỉ bắt đầu milestone tiếp theo khi được giao và baseline xác nhận.

## 8. Đồng bộ Git sau khi chủ dự án merge milestone

1. Hoàn thành milestone, kiểm tra và commit local; chủ dự án nghiệm thu, agent commit kết quả nghiệm thu trên feature branch. Chủ dự án push feature branch rồi merge Pull Request trên GitHub.
2. Trước khi về `main`, kiểm tra working tree sạch và không có lệnh Git/index.lock đang thực hiện dở. Dừng và điều tra nếu còn thay đổi chưa rõ nguồn.
3. Khi vẫn ở feature branch, chạy `git fetch origin main:main` để cập nhật local `main` bằng fast-forward. Chỉ chạy `git switch main` sau khi fetch thành công.
4. Kiểm tra `git status` và xác nhận local `main` khớp `origin/main`. Nếu có lỗi, lịch sử phân kỳ hoặc file bị khóa, dừng điều tra; không ép cập nhật, không dùng force push, `git reset --hard` hoặc `git clean -fd`.
