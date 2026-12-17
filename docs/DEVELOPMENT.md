# 🛠️ Hướng Dẫn Phát Triển — CMD BOX GUI v1.4.0

## 1. Bản đồ mã nguồn

| Khi sửa | Đọc theo thứ tự |
| :--- | :--- |
| Tìm tính năng | `MainWindow.xaml` → `MainWindow.Search.cs` → `Services/Feature.cs`. Khi thêm card, đăng ký từ khóa, tên vùng và x:Name của đích. |
| Cắt và nối video | `MediaView` → `TrimVideoWindow` / `JoinVideoWindow` → `Services/MediaTrim.cs` / `Services/MediaJoin.cs` |
| Thư mục ma | `GhostFoldersWindow` → `GhostCleanupService` → `Services/GhostFolders/` |
| Cập nhật | `ReviewView` → `Services/AppUpdateService.cs` |
| Điều hướng, tab tệp, console | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView.xaml.cs` → `Core/ProcessRunner.cs`, `Core/Logger.cs` |
| Nén, chuyển đổi, EXIF | `UI/Views/FileProcessingView.xaml(.cs)` → `UI/Views/MediaView.xaml.cs` → `Services/MediaService.cs` → `Core/ProcessRunner.cs`, `Core/NativeImageEnhancer.cs` |
| Xử lý File (Word ➔ PDF) | `UI/Views/FileProcessingView.xaml(.cs)` → `UI/Views/FileToolsView.xaml.cs` → `Services/DocumentService.cs` → `Core/ProcessRunner.cs` |
| Dọn hệ thống, dịch vụ Windows | `UI/Views/OptimizerView.xaml.cs` → `Services/OptimizerService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Auto click, clipboard, báo cáo pin | `UI/Views/UtilitiesView.xaml.cs` → `Services/UtilityService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Theme và tùy chọn | `MainWindow.xaml.cs` → `Services/ThemeService.cs`, `Services/SettingsService.cs` → `Models/AppModels.cs` |
| Thống kê sử dụng (Profile) | `UI/Views/ReviewView.xaml.cs` → `Services/TelemetryDbService.cs` |
| Giao diện & Styles | `UI/Styles/Colors.xaml`, `UI/Styles/Controls.xaml`, `UI/Controls/*` |

## 2. Hợp đồng Core & Lưu trữ

- **`ProcessRunner.RunProcessAsync`**: Trả mã thoát tiến trình hoặc `-1` khi lỗi; khi hủy ném `OperationCanceledException` sau khi thử dừng cây tiến trình (tiến trình quyền cao hơn có thể từ chối dừng; luồng `runas` dùng shell nên không thu stdout/stderr).
- **`RunCommandAndGetOutputAsync`**: Gộp stdout + stderr theo thứ tự nhận; FFmpeg ghi probe vào stderr kể cả khi mã thoát khác 0.
- **Lưu trữ**: `config.json` nằm cạnh ứng dụng (`SettingsService` ghi file tạm rồi thay thế). SQLite thống kê nằm tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db` (ghi bộ đếm và nhật ký trong cùng giao dịch).
- **Luồng bất đồng bộ**: Tác vụ nền chạy ngoài UI thread, hỗ trợ `CancellationToken`, cập nhật WPF control qua `Dispatcher` và ghi log qua `Logger`.

## 3. Quy chuẩn UI/UX

- **Màu sắc & Theme**: Bắt buộc dùng `{DynamicResource ...}` từ `UI/Styles/Colors.xaml` (không hardcode hex trong View) để `ThemeService` chuyển mượt Dark/Light Mode. Mỗi màn hình tối đa 1 `PrimaryButton` (hành động chính); nút phụ dùng `SecondaryButton`; thao tác nguy hiểm dùng `DangerButton`.
- **Cấu trúc Module xử lý tệp**: Top Bar (`SubTabButton` trái + nút hành động phải) → Workspace (`ScrollViewer` chứa các Card) → Bottom Status Bar (`FlatProgressBar` + trạng thái).
- **Card Pattern** (`Border` kế thừa `CardPanel`, hỗ trợ cả Click lẫn Drag & Drop, đổi viền `AccentCyan` qua `SetActiveCard`):
  - **Loại A (có setting phụ)**: `Padding="12,10"`, `Grid` 2 cột — trái là `Button` `CardPickerZone` (tiêu đề + mô tả 1 dòng + badge số tệp), phải là control chỉnh thông số.
  - **Loại B (không có setting phụ)**: `Padding="0"`, phủ 1 `Button` `SingleCardButton` toàn Card.
- **Text ngắn gọn**: Tiêu đề 2–5 từ kèm icon; mô tả tối đa 1 dòng; nhãn nút 2–4 từ; thông báo đi thẳng vào kết quả.

### Tổ chức popup và hộp thoại

- Đặt popup nhỏ gắn với một control ngay trong XAML của trang, như danh sách tìm kiếm trong `MainWindow.xaml`.
- Giữ `FileQueuePopup` trong `UI/Controls/` vì Media và Xử lý file cùng dùng.
- Các cửa sổ mở bằng `ShowDialog()` có trạng thái và kết quả riêng. `TrimVideoWindow` quản lý mốc từng tệp, `JoinVideoWindow` quản lý thứ tự và `GhostFoldersWindow` quản lý lựa chọn dọn. Giữ mỗi cửa sổ cùng tệp code-behind trong `UI/Views/`.

## 4. Phiên bản, Commit & Build

- **SemVer (`vX.Y.Z`)**: `MAJOR` (breaking change kiến trúc/`config.json`/SQLite), `MINOR` (tính năng/module/card mới), `PATCH` (sửa lỗi, tối ưu, UI, docs). Đồng bộ `<Version>` trong `CMD_BOX_GUI.csproj`.
- **Cú pháp Commit**: `vX.Y.Z [loại] Động từ + mô tả ngắn (<= 72 ký tự)` với `[code]`, `[bug]`, `[error]`, `[docs]`, `[ui]`, `[perf]`, `[refactor]`, `[chore]`.
- **Kiểm tra & Phát hành**:

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
git diff --check
dotnet build CMD_BOX_GUI.csproj -c Release
dotnet run --project tests/Performance -c Release
# Chỉ khi phát hành, đồng bộ Version trong csproj và tag
.\build_release\build-release.ps1
git tag -a vX.Y.Z -m "vX.Y.Z: Mô tả ngắn"
```
