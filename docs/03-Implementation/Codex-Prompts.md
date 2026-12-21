# Codex Prompts — SingleStoreSupermarket

v1.0 | 04/12/2026 | Dùng trong Codex Extension của VS Code trên Windows.

## Yêu cầu thực tế M08 → M09 (16/12/2026)

Chủ dự án xác nhận M08 ACCEPTED với 24/24 mục F5 PASS, baseline `9815ab89b7ced4e556cd53c898b02a8ba08df028`; giao Final Review/Restore/Build/full tests/Audit, ghi nghiệm thu, commit/push feature và merge/push main nếu không có blocker; xác minh SHA/working tree, không xóa untracked hoặc đổi ACL khi lỗi Git. Sau đó tạo `feature/m09-checkout` từ main mới nhất.

M09 được giao Checkout & Order Creation (CHK-01), thay phạm vi Quản lý đơn/lịch sử của prompt mẫu P09 cũ. Đọc tài liệu/CheckOut.webp; nối Cart → Checkout với dữ liệu SQL, quyền Customer/sở hữu, nhận tại quầy/thanh toán mô phỏng, yêu cầu xem lại khi giá/tồn/giỏ đổi. Một transaction tạo Order/OrderItems snapshot, trừ tồn an toàn, xóa đúng dòng giỏ, rollback toàn bộ nếu lỗi. Chống oversell/đặt trùng và phân biệt COMMIT với cancellation/mất phản hồi; không tự retry khi chưa rõ kết quả. Dùng MVVM/DI/Session/ADO.NET/resources/cache hiện có, chỉ SingleStoreSupermarket_Test, không schema/package mới nếu không cần. Kiểm thử success/empty/tồn/giá/ngừng bán/quyền/đồng thời/rollback/commit và UI sync, hồi quy M03–M08, Restore/Build/Audit; cập nhật tài liệu, commit local. Dừng **M09 READY FOR REVIEW**, không tự nghiệm thu/push/merge M09 hoặc triển khai milestone tiếp theo. Giữ DEP-01, chưa MQTT/Admin Orders/History đầy đủ. Mẫu P08/P09 bên dưới là lịch cũ; ưu tiên yêu cầu này và Implementation-Plan hiện hành.

## Cách sử dụng

Mở root repository (không chỉ src). Đặt AGENTS.md ở root và ba file bàn giao trong docs/03-Implementation/. Mỗi khối text bên dưới là một prompt để copy vào Codex; không gửi tất cả cùng lúc. M00 chỉ đọc; sau khi chủ dự án duyệt mới gửi M01. Mỗi lần chỉ giao một milestone. Các placeholder trong ngoặc vuông cần thay bằng thông tin thật; không gửi mật khẩu vào prompt.

## P00 — Tiếp nhận repository (gửi đầu tiên)

```text
Bạn là agent triển khai SingleStoreSupermarket (Aurafarming Store). Hãy thực hiện M00, chỉ đọc, theo AGENTS.md và docs/03-Implementation/Implementation-Plan.md. Đọc README, SRS, System Architecture, Database Design/Implementation, SQL scripts, UI Design v1.3 và UI-Assets, Software Structure v1.0, Design Review v1.0 và log. Kiểm tra git status/branch, solution/csproj, dotnet --info và --list-sdks, môi trường Windows và Visual Studio nếu có. Đối chiếu tài liệu, nêu đường dẫn/bằng chứng và SQL-01–09 chưa kiểm chứng. Ưu tiên quyết định đã duyệt mới nhất: giỏ SQL, DR-01/02, MQTT hai event. Kiểm tra tài nguyên UI thiếu thì hỏi trước. Báo cáo kiến trúc, nghiệp vụ, mâu thuẫn, file thiếu, SDK/target LTS đề xuất, khả năng dùng solution hiện tại, blocker và kế hoạch M01. Không chỉnh sửa file, restore/build tạo file, tạo branch, commit, kết nối SQL, push hay merge. Không giả định đã đọc file nếu không mở được. Báo cáo tiếng Việt và dừng chờ duyệt.
```

## P01 — Khởi tạo Solution

```text
Tôi đã duyệt báo cáo M00. Thực hiện M01 theo AGENTS.md và Implementation-Plan.md. Baseline branch/commit đã duyệt: [điền]. Kiểm tra workspace sạch, tạo branch feature/m01-initialization từ baseline. Tái sử dụng solution hợp lệ; tạo 4 project đúng vị trí WPF/Core/Infrastructure/Tests và target .NET tương thích đã xác nhận. Giữ docs/database, kiểm tra .gitignore và reference không vòng. WPF là startup. Restore/build, chạy thử cửa sổ nếu có thể; ghi rõ phần chưa chạy. Không triển khai Login/SQL/MQTT. Cập nhật log, trạng thái plan; review diff, commit local khi đạt. Báo cáo file, lệnh, kết quả thật, cách mở/chạy WPF, commit hash, blocker; dừng READY FOR REVIEW, không push/merge.
```

## P02–P12 — Giao từng milestone

Mỗi prompt bên dưới bao gồm quy tắc chung: đọc AGENTS.md, Plan, Log và tài liệu liên quan; chỉ bắt đầu khi milestone trước được chủ dự án nghiệm thu, xác nhận baseline sạch; tạo branch riêng theo Plan; tự sửa lỗi, build/test, cập nhật log/plan, giải thích class và luồng, commit local nếu đạt; dừng chờ nghiệm thu, không push/merge. Không sửa schema hoặc dùng ảnh/icon thiếu chưa được duyệt. Dùng DB test riêng. Các prompt nhắc lại quy tắc để có thể copy độc lập.

### P02 — NuGet và DI

```text
Tôi giao M02 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Cài CommunityToolkit.Mvvm, SqlClient, DI, test packages tương thích theo Plan; ghi phiên bản/lý do; hoàn thiện reference và composition root tối thiểu; restore/build/smoke test. Không thêm UI library ngoài hoặc nghiệp vụ giả.
Chỉ thực hiện M02, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P03 — Database

```text
M03 được chủ dự án giao ngày 05/12/2026 bằng hai phần prompt. M02 đã ACCEPTED, push/merge và đồng bộ main. Đọc AGENTS.md, SRS, Database-Design/Implementation, Software-Structure, Design-Review, Plan, Log và toàn bộ SQL script 01–04. Xác minh main sạch, đồng bộ origin/main, đủ bốn project và build/test nền; tạo feature/m03-database-connection từ main. Đối chiếu SQL-01/09: database/schema/bảng/cột/kiểu/PK/FK/UQ/CHECK/DEFAULT/NOT NULL/transaction, báo mâu thuẫn trước thay đổi. Kiểm tra SQL Server, instance, database, Windows Authentication và kết nối .NET. Không suy đoán schema hoặc chạy script ghi lên database chính.
Chỉ thêm Microsoft.Data.SqlClient tương thích net8.0 vào Infrastructure. Dùng ADO.NET, cấu hình mẫu không bí mật, tách connection string chính và test, ưu tiên biến môi trường/Windows Authentication; giải thích giới hạn chứng chỉ local. Tạo SqlConnectionFactory mở async, cancellation, dispose đúng vòng đời và connection pooling; đăng ký DI ở App.xaml.cs nhưng không kết nối khi startup. Không tạo repository/service nghiệp vụ hoặc package ngoài danh sách.
Tạo database test riêng sau khi xác định tên, vị trí, thao tác và được chủ dự án xác nhận; kiểm tra CREATE/USE/DROP/DELETE/UPDATE trong script trước khi chạy. Không reset/sửa database chính hoặc schema chưa duyệt. Dùng xUnit v3 hiện có, giữ smoke test; unit test chạy độc lập SQL, integration test chỉ đọc xác minh cấu hình, kết nối, SELECT 1, đúng database test, 7 bảng, seed và lỗi cấu hình; chặn test nhầm database chính. Thiếu DB/config thì ghi Skipped/Blocked thực tế, không báo PASS giả.
Restore/build/test, kiểm tra WPF khởi chạy, reference, cảnh báo NuGet, bí mật và Git. Cập nhật AGENTS.md về quy trình fetch origin main:main rồi switch main sau nghiệm thu/merge; cập nhật Plan, Log, prompt này và hướng dẫn cấu hình. Báo cáo tiếng Việt đầy đủ lệnh/kết quả, schema, class/luồng, test unit/integration riêng, hạn chế, commit và cách nghiệm thu. Chỉ READY FOR REVIEW khi tiêu chí đạt; không tự push/merge, không M04, không thay TargetFramework/ACL/bảo mật máy hoặc dùng reset --hard/clean -fd/force push.
```

#### P03 — Nghiệm thu và tích hợp được chủ dự án ủy quyền (05/12/2026)

Chủ dự án xác nhận Visual Studio 2022 Build 0 Error/Warning, Test Explorer 11 Passed/0 Failed/0 Skipped, F5/MainWindow và đóng ứng dụng bình thường; SSMS thấy 7 bảng test. Kiểm tra lại tiêu chí M03, Unicode `Đồ uống`, Orders 0, CartItems 2, Build/Test/Git. Nếu đạt, đánh dấu ACCEPTED, cập nhật tài liệu và commit; kiểm tra remote/main, push feature, merge vào main không ghi đè thay đổi khác, Build/Test lại trên main rồi push main. Không sửa database chính, không force push, dừng nếu có xung đột ngoài M03; chưa bắt đầu M04. Ghi rõ checkout `COMMIT` thật chưa kiểm thử.

### P04 — Nền tảng

```text
Tôi giao M04 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Dựa trên schema đã xác minh, tạo 7 Model, enums/interfaces cần thiết, UserSession, MVVM toolkit, Resources, navigation/dialog contracts. Core độc lập WPF/Infrastructure. Test mapping và nền tảng; không tự tạo ảnh/icon thiếu.
Chỉ thực hiện M04, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P05 — Login

```text
Tôi giao M05 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Kiểm chứng SQL-02, hash mật khẩu/role/quyền; AuthService/UserRepository, Login, MainWindow, hai Shell, DataTemplate, Session và logout. Không plaintext, không đăng ký; giữ giỏ SQL. Test login đúng/sai, quyền, đổi tài khoản, route trái quyền. UI theo login.webp.
Chỉ thực hiện M05, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P06 — Admin catalog

```text
Tôi giao M06 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Kiểm chứng SQL-03. Sản phẩm, tìm/lọc, dialog Add/Edit chung, ngừng bán không xóa, cảnh báo dưới giá nhập, chỉnh tồn tuyệt đối/delta, quản lý danh mục chỉ xóa rỗng. Test dữ liệu thật và constraint. Bỏ panel phải, thiếu tài nguyên hỏi trước.
Chỉ thực hiện M06, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P07 — Shopping và Cart

```text
Tôi giao M07 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Kiểm chứng SQL-04. Mua sắm, danh mục, dialog chi tiết, thêm nhanh 1, hết hàng vẫn hiện nhưng khóa mua; giỏ SQL theo tài khoản, gộp/sửa/xóa, không trừ kho, giữ sau logout. Test hai tài khoản và khôi phục giỏ; không favorite/coupon.
Chỉ thực hiện M07, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P08 — Checkout

```text
Tôi giao M08 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Kiểm chứng SQL-05–07. Checkout toàn giỏ, giá hiện hành, đủ tồn, thông tin tài khoản, mô phỏng một lần. Cùng transaction tạo đơn/chi tiết, trừ kho, xóa giỏ, rollback; kiểm soát concurrency, double submit/retry và snapshot. Test hai kết nối, lỗi giữa transaction, không đủ tồn, giá đổi; chỉ thành công sau commit. Mở chi tiết đơn; không tự thay schema.
Chỉ thực hiện M08, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P09 — Đơn hàng

```text
Tôi giao M09 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Admin xác nhận và hoàn tất tuần tự Pending→Confirmed→Completed, DR-01 xác nhận kết quả đã thanh toán khi giao, không thanh toán lần hai. Customer lịch sử/chi tiết của mình, mã đơn nhận tại quầy, không hủy. Test ownership, chuyển trạng thái sai, cập nhật đồng thời, snapshot và điều hướng checkout.
Chỉ thực hiện M09, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P10 — Dashboard

```text
Tôi giao M10 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Kiểm chứng SQL-08; DR-02 chỉ Completed theo ngày đặt, hôm nay/7/30; ghi nhãn đúng, kiểm tra ranh giới thời gian; tồn 1–4. Test đơn đặt/hoàn tất khác ngày và tồn 0/1/4/5, empty state.
Chỉ thực hiện M10, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P11 — MQTT

```text
Tôi giao M11 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Trước code, đề xuất bản MQTT Design cập nhật chỉ OrderCreated/OrderStatusChanged, topic/payload/QoS/ACL/reconnect, broker test; dừng xin duyệt thiết kế/môi trường nếu chưa có. Sau duyệt, publish sau commit, subscriber reload SQL không ghi lặp; broker lỗi không hủy đơn. Test hai instance, quyền, duplicate, reconnect, broker tắt; chỉ mở UI MQTT lúc tích hợp.
Chỉ thực hiện M11, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

### P12 — Hoàn thiện

```text
Tôi giao M12 theo Implementation-Plan.md. Đọc AGENTS.md, Plan, Log và tài liệu liên quan. Milestone trước đã được tôi nghiệm thu; baseline: [điền branch/commit đã duyệt]. Kiểm tra Git, prerequisites, tạo branch riêng theo Plan; nếu thiếu điều kiện, báo blocker. Regression T01–18, SQL-09, build Release, kiểm tra UI Windows và 16 ảnh theo đặc tả, quyền và secrets. Sửa lỗi trong phạm vi; cập nhật README, cấu hình mẫu, hướng dẫn chạy/test/demo và giải thích kiến trúc. Ghi test chưa chạy; chỉ đề nghị nghiệm thu khi tiêu chí đạt, không tuyên bố PASS giả.
Chỉ thực hiện M12, không thay đổi nghiệp vụ/kiến trúc/schema hoặc tài nguyên ảnh/icon thiếu nếu chưa được duyệt. Tự build, test và sửa lỗi trong phạm vi; chỉ SQL trên DB test xác nhận. Cập nhật Log/Plan, review diff và commit local khi đạt. Báo cáo tiếng Việt: class, luồng, file, lệnh, kết quả thật, test chưa chạy, hướng dẫn nghiệm thu, commit hash, blocker. Dừng chờ tôi nghiệm thu, không tự push/merge.
```

## P13 — Review độc lập, chỉ đọc

```text
Review diff của milestone [MXX] so với baseline [commit]. Đọc AGENTS.md, Plan, Log, SRS, UI/Structure/Review và SQL liên quan. Tìm lỗi nghiệp vụ, vi phạm kiến trúc, quyền, SQL injection, concurrency, transaction, secret, UI sai đặc tả và thiếu test. Báo cáo theo mức nghiêm trọng kèm file/dòng, bằng chứng, cách tái hiện và đề xuất. Không chỉnh sửa hoặc chạy lệnh có tác động; không coi build thành công là nghiệm thu.
```

## P14 — Sửa lỗi sau nghiệm thu thử

```text
Milestone [MXX] chưa được nghiệm thu. Lỗi: [mô tả, thao tác tái hiện, kết quả mong đợi/thực tế, ảnh hoặc log đã loại secrets]. Kiểm tra nguyên nhân gốc, sửa tối thiểu đúng kiến trúc, giữ nguyên nghiệp vụ khác, bổ sung regression test. Build/test lại, cập nhật log và commit local khi đạt. Nếu cần sửa schema, ảnh/icon thiếu hoặc thay đổi lớn, hỏi trước. Báo cách kiểm tra lại; không push/merge và không chuyển milestone.
```

## P15 — Đối chiếu giao diện

```text
Đối chiếu màn hình [tên] đang triển khai với ảnh [đường dẫn UI-Assets] và UI-Design v1.3, DR-01/02. Tôi cung cấp ảnh thực tế [đính kèm]. Nêu khác biệt, sửa XAML/Resources trong phạm vi milestone đã giao, giữ nguyên logic nghiệp vụ, hỗ trợ resize và tiếng Việt. Không tái tạo cả màn bằng một ảnh nền; dùng WPF controls thật. Nếu thiếu logo/ảnh/icon, hỏi trước. Build và ghi rõ phần UI chưa quan sát trực tiếp.
```

## P16 — Tiếp tục phiên mới

```text
Đọc AGENTS.md, Implementation-Plan.md, Implementation-Log.md, Design-Review.md và git status/log. Xác định milestone thực tế, baseline, branch, file đang sửa, blocker và test còn thiếu. Không làm lại phần đã nghiệm thu, không tự chuyển branch khi có thay đổi chưa lưu. Báo cáo ngắn. Chỉ tiếp tục milestone đang được giao khi tôi xác nhận hoặc yêu cầu hiện tại đã ghi rõ phạm vi; không tự bắt đầu milestone mới.
```

## P17 — Ghi nhận nghiệm thu

```text
Tôi nghiệm thu milestone [MXX], commit [hash], với kết quả kiểm tra [điền]. Hãy ghi đúng nội dung xác nhận vào Implementation-Log.md và trạng thái ACCEPTED trong Plan. Nếu còn ngoại lệ thì ghi rõ, không biến test chưa chạy thành PASS. Chỉ sửa tài liệu tiến độ và commit local theo quyền đã duyệt; không push/merge. Báo commit mới để tôi kiểm tra. Chưa bắt đầu milestone tiếp theo.
```

## P18 — Giải thích để bảo vệ đồ án

```text
Dựa trên mã nguồn thực tế của milestone [MXX], giải thích tiếng Việt: chức năng, class/file, dữ liệu vào/ra, luồng View–ViewModel–Service–Repository–SQL, lý do kiến trúc, ví dụ thao tác và test. Chỉ rõ phần đã triển khai và phần chưa có. Đề xuất câu hỏi bảo vệ và câu trả lời dựa trên code thực tế. Không sửa code.
```

## P19 — Kiểm tra trước khi chủ dự án push/merge

```text
Chỉ đọc git status, branch, log, diff so với baseline và báo cáo file sẽ đưa lên GitHub, commit hash, trạng thái build/test đã ghi, secrets/artifacts hoặc thay đổi ngoài phạm vi. Nêu lệnh push branch dự kiến để tôi tự chạy, không thực thi push/merge/reset/clean. Nếu branch hoặc remote chưa đúng, báo rõ.
```
