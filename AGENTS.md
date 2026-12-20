# Làm việc với CMD BOX GUI

- Ứng dụng desktop WPF cho Windows (.NET 10, `net10.0-windows10.0.19041.0`). Mở solution từ `CMD_BOX_GUI.slnx`.
- Đọc [hướng dẫn phát triển](docs/DEVELOPMENT.md) trước khi sửa core/UI và [danh sách tính năng](docs/FEATURES.md) để nắm hành vi người dùng.
- Lần theo sự kiện: `UI/Views/*View.xaml.cs` → `Services/` → `Core/`. `MainWindow.xaml(.cs)` và `MainWindow.Search.cs` quản lý điều hướng, tìm kiếm (`Ctrl+K`), tab, terminal log và thanh trạng thái.
- Giữ hợp đồng mã thoát/cancellation của `ProcessRunner`. Callback đọc output chạy ngoài UI thread — luôn dùng `Dispatcher` khi cập nhật control WPF và ghi log qua `Logger`.
- **UI & Theme**: Chỉ dùng `{DynamicResource ...}` (không hardcode màu hex), tuân thủ Card Pattern, bố cục 3 cột Hybrid NLE của `MediaView` (không thêm progress bar/overlay phụ, log ra Terminal) và text ngắn gọn trong [hướng dẫn phát triển](docs/DEVELOPMENT.md).
- **Dialog**: Cửa sổ riêng đặt trong `UI/Dialogs/` và mở qua `DialogService.Show(this, dialog)`.
- **Lưu trữ**: `%LOCALAPPDATA%\CMD_BOX_GUI\` (`config.json`, `usage_stats.db`); hàng đợi Media tại `media-queue.json` cạnh file thực thi (`Services/MediaQueueStore.cs`).
- **An toàn hệ thống**: Thao tác dọn ổ đĩa, thư mục ma, registry, dịch vụ phải kiểm tra an toàn, tránh xóa nhầm dữ liệu người dùng.
- **Phiên bản & Phát hành**: Đồng bộ `<Version>` trong `CMD_BOX_GUI.csproj` (`X.Y.Z`), ghi chú tại `build_release/notes/vX.Y.Z.md`, phát hành qua `pwsh .\build_release\build-release.ps1` (tag `GUI_VX.Y.Z`) và tuân thủ quy tắc commit SemVer.
- **Kiểm tra**: Chạy `dotnet build CMD_BOX_GUI.slnx` và `git diff --check` từ thư mục gốc; dùng tệp mẫu cho media và máy ảo cho thao tác dọn hệ thống/dịch vụ.
