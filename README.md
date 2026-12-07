Định tuyến trong MVC
Định tuyến (Routing) là cơ chế giúp ASP.NET Core MVC xác định URL của người dùng sẽ được xử lý bởi Controller và Action nào
MVC sẽ gọi bộ điều khiển (Controller) và các hành động bên trong (Action) thông qua URL
Logic định tuyến MVC sử dụng dạng: /Controller/Action/Parameters VD: https://localhost:5001/Home/Index trong đó: Home là Controller, Index là Action
Định tuyến được cấu hình trong file Program.cs: app.MapControllerRoute( name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
ViewBag, ViewData, TempData
ViewBag, ViewData và TempData đều được dùng để truyền dữ liệu giữa Controller và View, nhưng phạm vi lưu trữ và thời gian tồn tại của chúng khác nhau

ViewBag là 1 đối tượng động dùng để truyền dữ liệu từ Controller sang View VD: Controller: public IActionResult Index() { ViewBag.Name = "Nguyễn Văn A"; ViewBag.Age = 20;

return View(); } View:

@ViewBag.Name
Tuổi: @ViewBag.Age

- ViewData là một dictionary có kiểu: ViewDataDictionary VD: Controller: public IActionResult Index() { ViewData["Name"] = "Nguyễn Văn A"; ViewData["Age"] = 20;
return View();
} View:

@ViewData["Name"]
Tuổi: @ViewData["Age"]

hoặc: @((string)ViewData["Name"]) - TempData dùng để truyền dữ liệu từ request này sang request tiếp theo, thường được dùng sau khi: Redict, Submit Form, thông báo thành công hoặc thất bại VD: Controller: public IActionResult Save() { TempData["Message"] = "Lưu dữ liệu thành công";
return RedirectToAction("Index");
}

public IActionResult Index() { return View(); } View:

@TempData["Message"]
=> Kết quả trả về: Lưu dữ liệu thành công Sau khi đọc 1 lần:
@TempData["Message"]
sẽ bị xóa, nếu muốn giữ lại: TempData.Keep(); hoặc TempData.Keep("Message");

## Identity, phân quyền và email

Ứng dụng dùng ASP.NET Core Identity trên cùng SQLite database hiện tại. Các role được khởi tạo idempotent: `Administrator`, `Manager`, `Lecturer`, `Employee`, `Student`. Người tự đăng ký nhận role `Student`; chỉ `Administrator` và `Manager` được truy cập các màn hình quản lý Product, Student và Faculty. Việc phân quyền được kiểm tra ở Controller, không dựa vào việc ẩn menu.

### Cập nhật database

Migration `20261119064138_AddIdentityTables` chỉ tạo các bảng `AspNet*`; migration không tạo lại, sửa hoặc xóa bảng nghiệp vụ. Đã áp dụng migration trên database hiện tại và kiểm tra lại số bản ghi, `integrity_check` cùng khóa ngoại.

Khi triển khai một bản database khác, sao lưu trước rồi chạy từ thư mục dự án:

```powershell
dotnet ef database update
```

Không xóa `ptpmql.db`. Migration không tự chạy khi ứng dụng khởi động.

### Cấu hình tài khoản khởi tạo

User Secrets đã được bật cho dự án. Thiết lập mật khẩu an toàn (không dùng mật khẩu mẫu trong tài liệu):

```powershell
dotnet user-secrets set "BootstrapAdmin:Email" "admin@example.com"
dotnet user-secrets set "BootstrapAdmin:Password" "<mật-khẩu-mạnh-riêng>"
```

Các tài khoản role khác là tùy chọn; mỗi role có thể cấu hình qua các key `BootstrapAccounts:<Role>:Email` và `BootstrapAccounts:<Role>:Password`, ví dụ `<Role>` là `Manager`, `Lecturer`, `Employee` hoặc `Student`. Nếu chưa cấu hình tài khoản Administrator, ứng dụng ghi cảnh báo và không tạo tài khoản/mật khẩu mặc định. Tài khoản được tạo từ cấu hình đáng tin cậy được xác nhận email khi provision; mật khẩu của tài khoản đã tồn tại không bị thay đổi.

### Cấu hình SMTP

Đặt các giá trị bằng User Secrets trong Development hoặc biến môi trường ở môi trường triển khai:

```powershell
dotnet user-secrets set "Email:Smtp:Host" "<smtp-host>"
dotnet user-secrets set "Email:Smtp:Port" "587"
dotnet user-secrets set "Email:Smtp:UseSsl" "false"
dotnet user-secrets set "Email:Smtp:UserName" "<smtp-user>"
dotnet user-secrets set "Email:Smtp:Password" "<smtp-password>"
dotnet user-secrets set "Email:Smtp:FromEmail" "<sender-email>"
dotnet user-secrets set "Email:Smtp:FromName" "PTPMQL_MVC"
```

Port 587 dùng STARTTLS; `UseSsl=true` dùng TLS ngay khi kết nối (thường là port 465). Ứng dụng không giả lập gửi email thành công. Nếu SMTP chưa cấu hình, xác minh email, gửi lại email, quên mật khẩu và đổi email sẽ thông báo lỗi phù hợp; SMTP thật cần được kiểm tra bằng tài khoản gửi hợp lệ.

### Luồng tài khoản

- Đăng ký: `/Account/Register`; tài khoản phải xác minh email trước khi đăng nhập.
- Đăng nhập/đăng xuất: `/Account/Login` và nút Đăng xuất trên thanh điều hướng.
- Gửi lại xác minh: `/Account/ResendConfirmation`.
- Quên/đặt lại mật khẩu: `/Account/ForgotPassword` và liên kết gửi qua email.
- Đổi mật khẩu/email: yêu cầu đăng nhập; đổi email chỉ có hiệu lực sau khi xác nhận địa chỉ mới.
- Các thao tác ghi dùng Anti-forgery Token; login có lockout sau 5 lần thất bại trong 15 phút.

Sau khi cập nhật cấu hình và database, chạy `dotnet build` rồi `dotnet run`. Không chia sẻ hoặc commit giá trị User Secrets/SMTP.

## Nhập dữ liệu từ Excel

Chức năng nằm tại `/Import/Index` (liên kết **Nhập Excel** trên thanh điều hướng). Người dùng cần đăng nhập và có quyền `Import:<Action>`; Administrator có toàn quyền, role Manager được cấp các quyền Import khi ứng dụng khởi động. Có thể cấp quyền cho role khác tại màn hình quản lý Role.

Các bảng nghiệp vụ được đăng ký để nhập:

| Bảng | Template | Tham chiếu |
|---|---|---|
| Products | `Import_Products.xlsx` | Không |
| Faculties | `Import_Faculties.xlsx` | Không |
| TrainingSystems | `Import_TrainingSystems.xlsx` | Không |
| Majors | `Import_Majors.xlsx` | `FacultyId` phải tồn tại |
| Students | `Import_Students.xlsx` | `SystemCode` và `MajorCode` phải tồn tại |

Tải mẫu tương ứng, nhập dữ liệu trong sheet `Data`, giữ nguyên tên/thứ tự cột, rồi tải lên để xem Preview. Sheet `HuongDan` ghi quy tắc và ví dụ. Mã nghiệp vụ nên nhập dạng văn bản để giữ số 0 ở đầu. Với sản phẩm, để trống `Id` để hệ thống tự tăng; nhập `Id` chỉ khi cần dùng mã cụ thể.

Preview kiểm tra Data Annotations, khóa ngoại, dữ liệu trùng trong file và database. Phiên được lưu trong bộ nhớ của ứng dụng, gắn với tài khoản, hết hạn sau 30 phút và mất khi ứng dụng khởi động lại. Giới hạn mỗi file là 10 MB và 10.000 dòng; công thức và macro bị từ chối.

- **Ghi bổ sung:** không xóa hoặc sửa bản ghi cũ. Mặc định dừng toàn bộ nếu có dữ liệu trùng; có thể chọn bỏ qua dòng trùng. Muốn bỏ qua các dòng lỗi khác phải chủ động chọn thêm tùy chọn tương ứng.
- **Ghi đè:** cần xác nhận bằng checkbox và nhập đúng tên bảng. Chỉ thực hiện khi Preview hợp lệ và số bản ghi hiện tại chưa thay đổi. Ghi đè `Faculties`, `Majors` hoặc `TrainingSystems` bị từ chối nếu có bản ghi con đang tham chiếu; không tự xóa dữ liệu liên quan. `Products` và `Students` được thay thế trong transaction.
- Kết quả ghi rõ số dòng thành công/thất bại/bỏ qua; nếu có lỗi, có thể tải báo cáo Excel. Bảng Identity và bảng hệ thống không được đăng ký và không thể chọn để nhập.

Danh sách allow-list, kiểm tra workbook, template và xử lý transaction nằm trong `Services/ExcelImportService.cs`; các thao tác MVC và Anti-forgery nằm trong `Controllers/ImportController.cs`.