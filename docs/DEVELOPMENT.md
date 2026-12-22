# Hướng Dẫn Phát Triển — CMD BOX GUI v1.9.1

## 1. Bản đồ mã nguồn

| Hạng mục                  | Luồng chính                                                                                                                                                                                |
| :-------------------------- | :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Điều hướng, tab, log    | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView` → `Core/ProcessRunner.cs`, `Core/Logger.cs`                                                                                        |
| Tìm kiếm (`Ctrl+K`)     | `MainWindow.xaml` → `MainWindow.Search.cs` → `Services/Feature.cs`                                                                                                                   |
| Internet                    | `InternetView` → `Services/DownloadService.cs` (HTTP Range, ETag)                                                                                                                       |
| Media & EXIF                | `FileProcessingView` → `MediaView` → `Services/MediaService.cs`, `MediaQueueStore.cs` → `Core/ProcessRunner.cs`, `NativeImageEnhancer.cs`, `PhotoAI.cs`, `PhotoDevice.cs` |
| Cắt & nối video           | `MediaView` → `UI/Dialogs/TrimVideoWindow`, `JoinVideoWindow` → `Services/MediaTrim.cs`, `MediaJoin.cs`                                                                          |
| Tài liệu (Word ⇄ PDF)    | `FileProcessingView` → `FileToolsView` → `Services/DocumentService.cs`                                                                                                               |
| Dọn hệ thống & dịch vụ | `OptimizerView` → `Services/OptimizerService.cs` → `Core/SystemCore.cs`, `NativeMethods.cs`                                                                                        |
| Thư mục ma                | `UI/Dialogs/GhostFoldersWindow` → `Services/GhostCleanupService.cs` → `Services/GhostFolders/`                                                                                       |
| Tiện ích & pin            | `UtilitiesView` / `MainWindow` → `Services/UtilityService.cs` (`powercfg /batteryreport`)                                                                                           |
| Theme & tùy chọn          | `Services/ThemeService.cs`, `SettingsService.cs` → `Models/AppModels.cs`                                                                                                              |
| Thống kê & cập nhật     | `ReviewView` → `Services/TelemetryDbService.cs`, `AppUpdateService.cs`                                                                                                                |
| Dialog & Styles             | `UI/Dialogs/*Window` → `Services/DialogService.cs` · `UI/Styles/Colors.xaml`, `Controls.xaml`                                                                                      |

## 2. Core, Lưu trữ & PhotoDevice

- **`ProcessRunner`**: `RunProcessAsync` trả mã thoát (`-1` khi lỗi); hủy ném `OperationCanceledException` sau khi dừng cây tiến trình. `RunCommandAndGetOutputAsync` gộp stdout + stderr theo thứ tự (FFmpeg ghi probe ra stderr).
- **Đa luồng**: Chạy nền ngoài UI thread, hỗ trợ `CancellationToken`, cập nhật UI qua `Dispatcher`, log qua `Logger`.
- **Lưu trữ**: `%LOCALAPPDATA%\CMD_BOX_GUI\` (`config.json`, `usage_stats.db`, `photo-device.json`); hàng đợi Media tại `media-queue.json` cạnh EXE (`AppContext.BaseDirectory`).
- **PhotoDevice** (Real-ESRGAN 2×): Liệt kê GPU qua DXGI theo chỉ số DirectML. Lần đầu đo mẫu trên CPU/từng GPU, kiểm tra sai lệch RGB rồi lưu cache `photo-device.json` (tự đo lại khi đổi phiên bản app, CPU, GPU hoặc driver). Giữ 1 session, tuần tự hóa `Run`, giải phóng sau ~1 phút rảnh. Lỗi ONNX trên GPU → bỏ GPU trong phiên và chạy lại trên CPU (không chạy lại khi bị hủy). Xem [tests/README.md](../tests/README.md).

## 3. Quy chuẩn UI/UX

- **Theme**: Chỉ dùng `{DynamicResource ...}` từ `UI/Styles/Colors.xaml` (không hardcode hex). Tối đa 1 `PrimaryButton`/màn hình; phụ dùng `SecondaryButton`; nguy hiểm dùng `DangerButton`.
- **Card Pattern** (`CardPanel` / `DropFeatureCard`, `Padding="0"`): Không setting phụ → phủ 1 `SingleCardButton`; có setting phụ → chia cột lưới (hành động trái, setting phải).
- **MediaView (3 cột Hybrid NLE)**:
  - **Trái (`Hàng đợi`)**: `QueueListBox` (`Extended`), thumbnail/badge, chuỗi bước (`1.Nét → 2.EXIF`), `Chọn hết`, `+ Thêm`, gỡ từng tệp.
  - **Giữa (`Xem trước`)**: `BitmapImage` (`CacheOption="OnLoad"`, không khóa tệp nguồn) / `MediaElement` + thanh phát. Không thêm overlay hay note đè lên media.
  - **Phải (`Pipeline`)**: `PillToggleSwitch`; gán theo từng tệp (`↑/↓`), nhiều tệp hoặc `Áp tất cả`. Chạy nối chuỗi qua `%TEMP%\cmd_box_media_*`, xuất kết quả cuối vào `Downloads`; `MP3`, `Cắt ảnh`, `Nối video` tách riêng.
  - **Log**: Không thêm thanh tiến trình riêng trong `MediaView`; ghi toàn bộ qua `Logger` ra Terminal chung.
- **Dialog & Text**: Cửa sổ riêng đặt trong `UI/Dialogs/`, mở qua `DialogService.Show(this, dialog)`. Tiêu đề 2–5 từ kèm icon; mô tả ≤ 1 dòng; nhãn nút 2–4 từ.

## 4. Build, Kiểm tra & Phát hành

Commit: `vX.Y.Z [loại] Động từ + mô tả ngắn` (`code`, `bug`, `error`, `docs`, `ui`, `perf`, `refactor`, `chore`).

```powershell
# Build solution
dotnet build CMD_BOX_GUI.slnx  
# Build Release
dotnet run --project CMD_BOX_GUI.csproj               
# Chạy ứng dụng
git diff --check
# Kiểm tra whitespace
dotnet run -c Release --project tests/PhotoGpuBench -- --auto
dotnet run -c Release --project tests/PhotoGpuBench -- --fallback
# Tạo ZIP tại publish/vX.Y.Z/
.\build_release\build-release.ps1
# Phát hành tag GUI_VX.Y.Z
.\build_release\build-release.ps1 -Publish
```

**Thư mục ma**: Dùng thư mục mẫu khi dev, kiểm tra chuyển vào Thùng rác trên VM. Giữ cùng quy tắc cho `ScanAsync` và `StillMatches`; tuổi tệp chỉ để hiển thị; giới hạn chặt đường dẫn/tên tệp/dấu hiệu gỡ ứng dụng khi thêm mẫu nhật ký.
