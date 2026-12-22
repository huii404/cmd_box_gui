# Làm việc với CMD BOX GUI

Ứng dụng desktop WPF cho Windows (`.NET 10`, `net10.0-windows10.0.19041.0`), solution: `CMD_BOX_GUI.slnx`. Đọc [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) trước khi sửa core/UI.

## README
- Trước khi sửa mã, đọc `README.md` của thư mục chứa tệp.
- Khi thêm, xóa tệp hoặc thay đổi logic, cập nhật ngắn gọn `README.md` tương ứng.

## Kiến trúc & Luồng
- Theo dõi luồng: `UI/Views/*View.xaml.cs` → `Services/` → `Core/`. `MainWindow.xaml(.cs)` và `MainWindow.Search.cs` quản lý điều hướng, `Ctrl+K`, tab và Terminal log.
- Giữ hợp đồng `ProcessRunner` (trả mã thoát / `-1`, hủy ném `OperationCanceledException`).
- Tác vụ nền và callback output chạy ngoài UI thread — luôn cập nhật WPF qua `Dispatcher`, ghi log qua `Logger`.
- Lưu trữ: `%LOCALAPPDATA%\CMD_BOX_GUI\` (`config.json`, `usage_stats.db`, `photo-device.json`); hàng đợi Media tại `media-queue.json` cạnh EXE.

## UI & Theme
- Chỉ dùng `{DynamicResource ...}` (không hardcode hex), tuân thủ Card Pattern và text ngắn gọn.
- `MediaView` giữ bố cục 3 cột Hybrid NLE: không thêm progress bar/overlay phụ; mọi log xuất ra Terminal chung.
- Dialog riêng đặt tại `UI/Dialogs/` và mở qua `DialogService.Show(this, dialog)`.

## Quy tắc an toàn
- **Dọn hệ thống & Thư mục ma**: Kiểm tra chặt đường dẫn, tên tệp và điều kiện khớp trước khi xóa/chuyển vào Thùng rác. Giữ đồng bộ quy tắc `ScanAsync` và `StillMatches`; tránh xóa nhầm dữ liệu người dùng.
- **Registry & Dịch vụ**: Không tự động đổi dịch vụ lõi hoặc khóa registry hệ thống ngoài danh sách an toàn đã được xác minh.
- **Media & Tệp người dùng**: Không khóa tệp nguồn (`CacheOption="OnLoad"`), không ghi đè tệp gốc; xử lý trung gian qua `%TEMP%\cmd_box_media_*` và xuất kết quả cuối vào `Downloads`.
- **Hủy & Lỗi**: Tôn trọng `CancellationToken`; dừng tác vụ không được kích hoạt fallback/retry (ví dụ `PhotoDevice`). Không nuốt lỗi âm thầm — luôn log qua `Logger`.
- **Bảo mật & Phát hành**: Không commit tệp model ONNX lớn, token hay dữ liệu cá nhân. Không tự chạy `git push`, tạo tag hay `-Publish` nếu người dùng chưa yêu cầu.

## Kiểm tra & Phiên bản
- Chạy `dotnet build CMD_BOX_GUI.slnx` và `git diff --check` từ thư mục gốc sau khi sửa mã.
- Dùng tệp mẫu cho media và máy ảo khi kiểm thử thao tác dọn hệ thống, thư mục ma hoặc dịch vụ.
- Phát hành: đồng bộ `<Version>` trong `CMD_BOX_GUI.csproj`, ghi chú tại `docs/notes/vX.Y.Z.md`, chạy `.\build_release\build-release.ps1` (tag `GUI_VX.Y.Z`), commit theo chuẩn `vX.Y.Z [loại] mô tả`.
