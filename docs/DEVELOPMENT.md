# Hướng Dẫn Phát Triển — CMD BOX GUI v1.6.1

## 1. Bản đồ mã nguồn

| Khi sửa | Luồng đọc |
| :--- | :--- |
| Tìm tính năng | `MainWindow.xaml` → `MainWindow.Search.cs` → `Services/Feature.cs` |
| Cắt & nối video | `MediaView` → `UI/Dialogs/TrimVideoWindow` / `JoinVideoWindow` → `Services/MediaTrim.cs` / `MediaJoin.cs` |
| Thư mục ma | `UI/Dialogs/GhostFoldersWindow` → `Services/GhostCleanupService.cs` → `Services/GhostFolders/` |
| Cập nhật ứng dụng | `ReviewView` → `Services/AppUpdateService.cs` |
| Điều hướng, tab, log | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView.xaml.cs` → `Core/ProcessRunner.cs`, `Core/Logger.cs` |
| Media & EXIF | `FileProcessingView` → `MediaView` → `Services/MediaService.cs` → `Core/ProcessRunner.cs`, `Core/NativeImageEnhancer.cs` |
| Tài liệu (Word ⇄ PDF) | `FileProcessingView` → `FileToolsView` → `Services/DocumentService.cs` → `Core/ProcessRunner.cs` |
| Dọn hệ thống & dịch vụ | `OptimizerView` → `Services/OptimizerService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Auto click, spam, pin | `UtilitiesView` → `Services/UtilityService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Theme & tùy chọn | `MainWindow.xaml.cs` → `Services/ThemeService.cs`, `Services/SettingsService.cs` → `Models/AppModels.cs` |
| Thống kê sử dụng | `ReviewView` → `Services/TelemetryDbService.cs` |
| Styles | `UI/Styles/Colors.xaml`, `UI/Styles/Controls.xaml` |

## 2. Hợp đồng Core & Lưu trữ

- **`ProcessRunner.RunProcessAsync`**: Trả mã thoát tiến trình hoặc `-1` khi lỗi; hủy sẽ ném `OperationCanceledException` sau khi thử dừng cây tiến trình.
- **`RunCommandAndGetOutputAsync`**: Gộp stdout + stderr theo thứ tự nhận (FFmpeg ghi probe ra stderr kể cả khi mã thoát ≠ 0).
- **Lưu trữ**: `%LOCALAPPDATA%\CMD_BOX_GUI\config.json` (lần đầu đọc cấu hình cũ cạnh ứng dụng nếu có); SQLite thống kê tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`.
- **Đa luồng**: Tác vụ nền chạy ngoài UI thread, hỗ trợ `CancellationToken`, cập nhật WPF qua `Dispatcher`, ghi log qua `Logger`.

## 3. Quy chuẩn UI/UX

- **Theme**: Chỉ dùng `{DynamicResource ...}` từ `UI/Styles/Colors.xaml` (không hardcode hex trong View). Mỗi màn hình tối đa 1 `PrimaryButton`; nút phụ dùng `SecondaryButton`; hành động nguy hiểm dùng `DangerButton`.
- **Card Pattern** (`CardPanel` / `DropFeatureCard`, `Padding="0"`):
  - **Loại A (có setting phụ)**: 2 cột — trái `SplitCardButton` (tiêu đề + mô tả 1 dòng + badge), phải vùng setting ngăn cách `BorderThickness="1,0,0,0"`.
  - **Loại B (không có setting phụ)**: phủ 1 `SingleCardButton`.
- **Popup & Dialog**: Popup gắn control đặt trong XAML trang; cửa sổ riêng đặt trong `UI/Dialogs/` và mở qua `DialogService.Show(this, dialog)`.
- **Text ngắn gọn**: Tiêu đề 2–5 từ kèm icon; mô tả tối đa 1 dòng; nhãn nút 2–4 từ.

## 4. Build, Kiểm tra & Phát hành

- **Commit**: `vX.Y.Z [loại] Động từ + mô tả ngắn (<= 72 ký tự)` với `[code]`, `[bug]`, `[error]`, `[docs]`, `[ui]`, `[perf]`, `[refactor]`, `[chore]`.

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
git diff --check
dotnet build CMD_BOX_GUI.csproj -c Release
dotnet run --project tests/Regression -- (Get-Command ffmpeg).Source
.\build_release\build-release.ps1
git tag -a vX.Y.Z -m "vX.Y.Z: Mô tả ngắn"
```
