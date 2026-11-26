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