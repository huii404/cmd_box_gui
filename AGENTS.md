# Làm việc với CMD BOX GUI

- Ứng dụng desktop WPF cho Windows (.NET 10, `net10.0-windows10.0.19041.0`). Mở solution từ `CMD_BOX_GUI.slnx`.
- Đọc [hướng dẫn phát triển](docs/DEVELOPMENT.md) trước khi sửa core/UI và [danh sách tính năng](docs/FEATURES.md) để nắm hành vi người dùng.
- Lần theo sự kiện: `UI/Views/*View.xaml.cs` → `Services/` → `Core/`. `MainWindow.xaml.cs` quản lý điều hướng, workspace, terminal log và thanh trạng thái.
- Giữ hợp đồng mã thoát/cancellation của `ProcessRunner`. Callback đọc output chạy ngoài UI thread — luôn dùng `Dispatcher` khi cập nhật control WPF.
- **UI & Theme**: Chỉ dùng `{DynamicResource ...}` (không hardcode màu hex), tuân thủ Card Pattern và text ngắn gọn trong [hướng dẫn phát triển](docs/DEVELOPMENT.md).
- **An toàn hệ thống**: Thao tác dọn ổ đĩa, registry, dịch vụ phải kiểm tra an toàn, tránh xóa nhầm dữ liệu người dùng và ghi log qua `Logger`.
- **Phiên bản**: Đồng bộ `<Version>` trong `CMD_BOX_GUI.csproj` và tuân thủ quy tắc SemVer/commit khi phát hành.
- **Kiểm tra**: Chạy `dotnet build CMD_BOX_GUI.slnx` và `git diff --check` từ thư mục gốc; dùng tệp mẫu cho media và máy ảo cho thao tác dọn hệ thống/dịch vụ.
