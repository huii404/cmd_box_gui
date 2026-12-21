# Hướng Dẫn Phát Triển — CMD BOX GUI v1.9.1

## 1. Bản đồ mã nguồn

| Khi sửa                    | Luồng đọc                                                                                                                                                  |
| :-------------------------- | :------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Tìm tính năng            | `MainWindow.xaml` → `MainWindow.Search.cs` → `Services/Feature.cs`                                                                                    |
| Cắt & nối video           | `MediaView` → `UI/Dialogs/TrimVideoWindow` / `JoinVideoWindow` → `Services/MediaTrim.cs` / `MediaJoin.cs`                                         |
| Thư mục ma                | `UI/Dialogs/GhostFoldersWindow` → `Services/GhostCleanupService.cs` → `Services/GhostFolders/`                                                        |
| Cập nhật ứng dụng       | `ReviewView` → `Services/AppUpdateService.cs`                                                                                                            |
| Điều hướng, tab, log    | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView.xaml.cs` → `Core/ProcessRunner.cs`, `Core/Logger.cs`                                                 |
| Internet | `InternetView` → `Services/DownloadService.cs` (HTTP Range, kiểm tra ETag) |
| Media & EXIF                | `FileProcessingView` → `MediaView` → `Services/MediaService.cs`, `MediaQueueStore.cs` → `Core/ProcessRunner.cs`, `Core/NativeImageEnhancer.cs` → `Core/PhotoAI.cs` → `Core/PhotoDevice.cs` (NAFNet CPU tùy chọn → Real-ESRGAN 2× tự chọn CPU/DirectML → Adaptive LUT CPU tùy chọn) |
| Hộp thoại (Dialog)        | `UI/Dialogs/*Window` → `Services/DialogService.cs`                                                                                                       |
| Tài liệu (Word ⇄ PDF)    | `FileProcessingView` → `FileToolsView` → `Services/DocumentService.cs` → `Core/ProcessRunner.cs`                                                   |
| Dọn hệ thống & dịch vụ | `OptimizerView` → `Services/OptimizerService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs`                                                    |
| Báo cáo pin               | `MainWindow.xaml.cs` → `Services/UtilityService.cs` → `powercfg /batteryreport`                                                                       |
| Auto click, spam            | `UtilitiesView` → `Services/UtilityService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs`                                                      |
| Theme & tùy chọn          | `MainWindow.xaml.cs` → `Services/ThemeService.cs`, `Services/SettingsService.cs` → `Models/AppModels.cs`                                            |
| Thống kê sử dụng        | `ReviewView` → `Services/TelemetryDbService.cs`                                                                                                          |
| Styles                      | `UI/Styles/Colors.xaml`, `UI/Styles/Controls.xaml`                                                                                                        |

## 2. Hợp đồng Core & Lưu trữ

- **`ProcessRunner.RunProcessAsync`**: Trả mã thoát tiến trình hoặc `-1` khi lỗi; hủy sẽ ném `OperationCanceledException` sau khi thử dừng cây tiến trình.
- **`RunCommandAndGetOutputAsync`**: Gộp stdout + stderr theo thứ tự nhận (FFmpeg ghi probe ra stderr kể cả khi mã thoát ≠ 0).
- **Lưu trữ**: `%LOCALAPPDATA%\CMD_BOX_GUI\config.json` (lần đầu đọc cấu hình cũ cạnh ứng dụng nếu có); SQLite thống kê tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`; hàng đợi Media tại `media-queue.json` cạnh file thực thi (`AppContext.BaseDirectory`).
- **Đa luồng**: Tác vụ nền chạy ngoài UI thread, hỗ trợ `CancellationToken`, cập nhật WPF qua `Dispatcher`, ghi log qua `Logger`.

### Chọn thiết bị ảnh

PhotoDevice dùng DXGI để liệt kê GPU phần cứng theo chỉ số DirectML. Lần làm nét đầu tiên đo một vùng mẫu trên CPU rồi trên từng GPU, kiểm tra sai lệch RGB và lưu chi phí khởi động cùng thời gian mỗi vùng vào `%LOCALAPPDATA%\CMD_BOX_GUI\photo-device.json` nếu mọi thiết bị đạt kiểm tra. Khi phiên bản ứng dụng, thông tin CPU, danh sách GPU hoặc phiên bản driver DXGI thay đổi, ứng dụng đo lại.

Mỗi ảnh chọn chi phí dự kiến thấp nhất theo số vùng 128 × 128. Chỉ giữ một session Real-ESRGAN, tuần tự hóa Run, giải phóng sau khoảng một phút rảnh. Khi GPU lỗi ONNX, bỏ GPU đó trong phiên và chạy lại bước phóng ảnh trên CPU từ dữ liệu gốc. Hủy tác vụ không kích hoạt chạy lại. Xem [bài kiểm thử](../tests/README.md).

## 3. Quy chuẩn UI/UX

- **Theme**: Chỉ dùng `{DynamicResource ...}` từ `UI/Styles/Colors.xaml` (không hardcode hex trong View). Mỗi màn hình tối đa 1 `PrimaryButton`; nút phụ dùng `SecondaryButton`; hành động nguy hiểm dùng `DangerButton`.
- **Card Pattern** (`CardPanel` / `DropFeatureCard`, `Padding="0"`):
  - **Không có setting phụ**: phủ 1 `SingleCardButton`.
  - **Có setting phụ**: chia cột lưới trong Card (nút hành động bên trái, vùng setting ngăn cách ở bên phải).
- **Media Workspace Pattern** (`MediaView` — bố cục 3 cột Hybrid NLE, không thanh trạng thái/note/overlay phụ):
  - **Cột trái (`Hàng đợi`)**: hàng đợi tệp độc lập (`QueueListBox`, `SelectionMode="Extended"`), nạp tệp trước hoặc sau khi chọn tác vụ; hiển thị thumbnail ảnh (hoặc badge loại tệp), chuỗi bước đã gán (`1.Nét → 2.EXIF → 3.Nén`), nút `Chọn hết`, `+ Thêm` và gỡ từng tệp.
  - **Cột giữa (`Xem trước`)**: sân khấu preview ảnh (`BitmapImage` `CacheOption="OnLoad"`, không khóa tệp nguồn) / video (`MediaElement` kèm thanh phát, tắt tiếng, tua và timecode). Không đặt thanh note hay overlay kích thước đè lên ảnh/video.
  - **Cột phải (`Pipeline tác vụ`)**: các thẻ công tắc bật/tắt (`PillToggleSwitch`) dùng `{DynamicResource ...}`; hỗ trợ gán **mỗi tệp 1/nhiều bước theo thứ tự** (`Bước 1/N` + nút `↑/↓`) hoặc **chọn nhiều tệp / nhấn `Áp tất cả`**. Tác vụ biến đổi chạy nối chuỗi qua thư mục tạm (`%TEMP%\cmd_box_media_*`) rồi chỉ xuất kết quả cuối vào `Downloads`; tác vụ xuất phụ (`MP3`, `Cắt ảnh`) và `Nối video` tách riêng an toàn.
  - **Tiến trình & log**: Không đặt thanh tiến trình riêng trong `MediaView`; toàn bộ log chạy/tiến trình/lỗi ghi qua `Logger` ra **Terminal** chung của `MainWindow`.
- **Popup & Dialog**: Popup gắn control đặt trong XAML trang; cửa sổ riêng đặt trong `UI/Dialogs/` (`EnhanceSettingsWindow`, `FormatSettingsWindow`, `TrimVideoWindow`, `JoinVideoWindow`, `GhostFoldersWindow`) và mở qua `DialogService.Show(this, dialog)`. Không xóa dialog chuyên biệt khi thay đổi bố cục trang chính.
- **Text ngắn gọn**: Tiêu đề 2–5 từ kèm icon; mô tả tối đa 1 dòng; nhãn nút 2–4 từ.

## 4. Build, Kiểm tra & Phát hành

- **Commit**: `vX.Y.Z [loại] Động từ + mô tả ngắn (<= 72 ký tự)` với `[code]`, `[bug]`, `[error]`, `[docs]`, `[ui]`, `[perf]`, `[refactor]`, `[chore]`.

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run -c Release --project tests/PhotoGpuBench -- --auto
dotnet run -c Release --project tests/PhotoGpuBench -- --fallback
dotnet run --project CMD_BOX_GUI.csproj
git diff --check
dotnet build CMD_BOX_GUI.csproj -c Release
# Đóng gói local bằng Windows PowerShell 5.1 hoặc PowerShell 7
.\build_release\build-release.ps1
# Sau khi commit & push cùng build_release/notes/vX.Y.Z.md (tạo tag GUI_VX.Y.Z)
.\build_release\build-release.ps1 -Publish
```

## Kiểm tra thư mục ma

Dùng thư mục mẫu và chỉ quét khi phát triển. Kiểm tra thao tác chuyển vào Thùng rác trong máy ảo. Giữ cùng quy tắc cho ScanAsync và StillMatches. Tuổi tệp chỉ dùng để hiển thị. Khi thêm mẫu nhật ký, giới hạn đường dẫn, tên tệp và dấu hiệu gỡ ứng dụng.
