# Hướng Dẫn Phát Triển — CMD BOX GUI v1.9.3

## 1. Bản đồ mã nguồn

| Hạng mục                  | Luồng chính                                                                                                                                                                                                                                   |
| :-------------------------- | :---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Điều hướng, tab, log    | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView` → `Core/ProcessRunner.cs`, `Core/Logger.cs`                                                                                                                                           |
| Tìm kiếm (`Ctrl+K`)     | `MainWindow.xaml` → `MainWindow.Search.cs` → `Services/App/Feature.cs`                                                                                                                                                                  |
| Media & EXIF                | `MainWindow` → `UI/Views/Media/MediaView` (`.xaml.cs`, `.Queue.cs`, `.Preview.cs`, `.Dialogs.cs`, `.Pipeline.cs`) → `Services/Media/` (`MediaPipeline`, `MediaService`, `MediaCompression`, `MediaTransform`, `MediaExifFrame`, `MediaAudioSpeed`, `MediaCollage`, `MediaQueueStore`) → `Core/` |
| Cắt, nối & ghép ảnh     | `UI/Views/Media/MediaView` → `UI/Dialogs/Media/` (`TrimVideoWindow`, `JoinVideoWindow`, `CollageImagesWindow`) → `Services/Media/` (`MediaTrim`, `MediaJoin`, `MediaCollage`) |
| Tài liệu (Word ⇄ PDF)    | `MainWindow` → `FileToolsView` → `Services/Files/DocumentService.cs`                                                                                                                                                            |
| Dọn hệ thống & dịch vụ | `OptimizerView` → `Services/System/OptimizerService.cs` → `Core/SystemCore.cs`, `NativeMethods.cs`                                                                                                                                    |
| Thư mục ma                | `UI/Dialogs/System/GhostFoldersWindow` → `Services/System/GhostCleanupService.cs` → `Services/GhostFolders/`                                                                                                                            |
| Tiện ích & pin            | `UtilitiesView` / `MainWindow` → `Services/System/UtilityService.cs` (`powercfg /batteryreport`)                                                                                                                                       |
| Theme & tùy chọn          | `Services/App/ThemeService.cs`, `SettingsService.cs` → `Models/AppModels.cs`                                                                                                                                                             |
| Thống kê & cập nhật     | `ReviewView` → `Services/App/TelemetryDbService.cs`, `AppUpdateService.cs`                                                                                                                                                               |
| Dialog & Styles             | `UI/Dialogs/*Window` → `Services/App/DialogService.cs` · `UI/Styles/Colors.xaml`, `Controls.xaml`                                                                                                                                     |

## 2. Core, Lưu trữ & PhotoDevice

- **`ProcessRunner`**: `RunProcessAsync` trả mã thoát (`-1` khi lỗi); hủy ném `OperationCanceledException` sau khi dừng cây tiến trình. `RunCommandAndGetOutputAsync` gộp stdout + stderr theo thứ tự (FFmpeg ghi probe ra stderr).
- **Đa luồng**: Chạy nền ngoài UI thread, hỗ trợ `CancellationToken`, cập nhật UI qua `Dispatcher`, log qua `Logger`.
- **Lưu trữ**: `%LOCALAPPDATA%\CMD_BOX_GUI\` (`config.json`, `usage_stats.db`, `photo-device.json`); hàng đợi Media tại `media-queue.json` cạnh EXE (`AppContext.BaseDirectory`).
- **Khôi phục Studio** — Mỗi mục JSON lưu `Path`, `Tasks` theo thứ tự, `Segments` và `Merge`. Vẫn đọc mảng đường dẫn cũ. Bỏ qua tệp thiếu và tác vụ không tương thích. Khi mở lại, kiểm tra thông số xuất chung và bấm Chạy.
- **PhotoDevice & PhotoAI**: Liệt kê GPU qua DXGI `EnumAdapters1` (bỏ `AdapterFlags.Software` nhưng **giữ nguyên chỉ số gốc** cho `AppendExecutionProvider_DML`), lưu kèm `Luid` + `DedicatedVram` vào khóa cache `photo-device.json` (vẫn lưu cache nếu một GPU bị loại). Đo song song bằng session riêng, đo lại tuần tự nếu chênh dưới 20%. Khi render giữ 1 session, tuần tự hóa `Run`, giải phóng sau ~1 phút rảnh; lỗi ONNX trên GPU → loại GPU lỗi và chuyển sang GPU tốt kế tiếp hoặc CPU (không fallback khi bị hủy). DirectML dùng `EnableMemoryPattern = false`, `ORT_SEQUENTIAL`, **không bật** `ep.dml.enable_graph_capture` khi `OrtValue` cấp phát trên CPU allocator (gây lệch ảnh ở các ô sau). `Denoise` (NAFNet) tái sử dụng `OrtValue` + SIMD; `Color` (3D LUT) chạy song song theo hàng (`Parallel.For`). Xem [tests/README.md](../tests/README.md).

## 3. Quy chuẩn UI/UX

- **Theme**: Chỉ dùng `{DynamicResource ...}` từ `UI/Styles/Colors.xaml` (không hardcode hex). Tối đa 1 `PrimaryButton`/màn hình; phụ dùng `SecondaryButton`; nguy hiểm dùng `DangerButton`.
- **Card Pattern** (`CardPanel` / `DropFeatureCard`, `Padding="0"`): Không setting phụ → phủ 1 `SingleCardButton`; có setting phụ → chia cột lưới (hành động trái, setting phải).
- **Điều hướng** — Studio ảnh & video và Xử lý file là hai mục độc lập, không có tab con. Xử lý file đặt thanh thao tác trên cùng và cấu hình Word/LibreOffice dưới các thẻ chuyển đổi. Cả hai dùng `ProcessingActions` cho Chạy/Dừng, Xóa danh sách và Mở thư mục.
- **Studio ảnh & video (MediaView, 3 cột Hybrid NLE)**:
  - **Trái (`Hàng đợi`)**: `QueueListBox` (`Extended`), thumbnail/badge, chuỗi bước (`1.Nét → 2.EXIF`), `Chọn hết`, `+ Thêm`, gỡ từng tệp.
  - **Giữa (`Xem trước`)**: `BitmapImage` (`CacheOption="OnLoad"`, không khóa tệp nguồn) / `MediaElement` + thanh phát. Không thêm overlay hay note đè lên media.
  - **Phải (`Pipeline`)**: `PillToggleSwitch`; gán theo từng tệp (`↑/↓`), nhiều tệp hoặc `Áp tất cả`. Chạy nối chuỗi qua `%TEMP%\cmd_box_media_*`, xuất kết quả cuối vào `Downloads`; `MP3`, `Cắt ảnh`, `Nối video` tách riêng.
  - **Cột phải** — Khung thao tác nằm trên khung tác vụ, luôn dùng được nút Dừng khi đang chạy. Chọn hết và Áp tất cả dùng cùng kiểu nút với + Thêm.
  - **Cấu hình** — Mở FFmpeg ở cuối cột phải hoặc tìm bằng Ctrl+K.
  - **Log**: Không thêm thanh tiến trình riêng trong `MediaView`; ghi toàn bộ qua `Logger` ra Terminal chung.
- **Dialog & Text**: Cửa sổ riêng đặt trong `UI/Dialogs/`, mở qua `DialogService.Show(this, dialog)`. Tiêu đề 2–5 từ kèm icon; mô tả ≤ 1 dòng; nhãn nút 2–4 từ.

## 4. Build, Kiểm tra & Phát hành

Ghi chú phát hành lưu cục bộ tại `docs/notes/vX.Y.Z.md` (Git bỏ qua). Build đọc ghi chú nếu có. Khi dùng `-Publish`, nội dung này bắt buộc và sẽ được đăng lên GitHub Releases.

Commit: `vX.Y.Z [loại] Động từ + mô tả ngắn` (`code`, `bug`, `error`, `docs`, `ui`, `perf`, `refactor`, `chore`).

```powershell
# Build solution
dotnet build CMD_BOX_GUI.slnx
# Chạy ứng dụng
dotnet run --project CMD_BOX_GUI.csproj
# Kiểm tra whitespace
git diff --check
dotnet run -c Release --project tests/PhotoGpuBench -- --auto
dotnet run -c Release --project tests/PhotoGpuBench -- --fallback
# Tạo ZIP tại publish/vX.Y.Z/
.\build_release\build-release.ps1
# Phát hành tag GUI_VX.Y.Z
.\build_release\build-release.ps1 -Publish
```

**Thư mục ma**: Dùng thư mục mẫu khi dev, kiểm tra chuyển vào Thùng rác trên VM. Giữ cùng quy tắc cho `ScanAsync` và `StillMatches`; tuổi tệp chỉ để hiển thị; giới hạn chặt đường dẫn/tên tệp/dấu hiệu gỡ ứng dụng khi thêm mẫu nhật ký.
