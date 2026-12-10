# Bản đồ mã nguồn và kiểm tra

| Khi sửa | Đọc theo thứ tự |
| --- | --- |
| Điều hướng, tab tệp, console | `MainWindow.xaml(.cs)` → `UI/Views/FileTabView.xaml.cs` → `Core/ProcessRunner.cs`, `Core/Logger.cs` |
| Nén, chuyển đổi, EXIF | `UI/Views/FileProcessingView.xaml(.cs)` → `UI/Views/MediaView.xaml.cs` → `Services/MediaService.cs` → `Core/ProcessRunner.cs` hoặc `Core/NativeImageEnhancer.cs` |
| Xử lý File (Word ➔ PDF) | `UI/Views/FileProcessingView.xaml(.cs)` → `UI/Views/FileToolsView.xaml.cs` → `Services/DocumentService.cs` → `Core/ProcessRunner.cs` |
| Dọn hệ thống, dịch vụ Windows | `UI/Views/OptimizerView.xaml.cs` → `Services/OptimizerService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Auto click, clipboard, báo cáo pin | `UI/Views/UtilitiesView.xaml.cs` → `Services/UtilityService.cs` → `Core/SystemCore.cs`, `Core/NativeMethods.cs` |
| Theme và tùy chọn | `MainWindow.xaml.cs` → `Services/ThemeService.cs`, `Services/SettingsService.cs` → `Models/AppModels.cs` |
| Thống kê sử dụng (Profile) | `UI/Views/ReviewView.xaml.cs` → `Services/TelemetryDbService.cs` |
| Đồng bộ giao diện UX/UI | `docs/UI_UX_GUIDELINES.md` → `UI/Styles/Colors.xaml`, `UI/Styles/Controls.xaml`, `UI/Controls/*` |

## Hợp đồng cần giữ

- `ProcessRunner.RunProcessAsync` trả mã thoát của tiến trình hoặc `-1` khi thực thi lỗi. Khi hủy, phương thức ném `OperationCanceledException` sau khi thử dừng cây tiến trình. Windows có thể từ chối dừng tiến trình chạy ở mức quyền cao hơn. Luồng `runas` dùng shell nên không thu stdout/stderr.
- `RunCommandAndGetOutputAsync` gộp stdout và stderr. Thứ tự giữa hai luồng phụ thuộc thời điểm nhận dữ liệu. FFmpeg ghi thông tin probe vào stderr, kể cả khi lệnh probe trả mã khác 0.
- `config.json` nằm cạnh ứng dụng. `SettingsService` ghi tệp tạm cùng thư mục rồi thay thế tệp đích. Cơ sở dữ liệu thống kê nằm tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`. Bộ đếm và nhật ký của một lượt dùng được ghi trong cùng giao dịch.

## Build và kiểm tra

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
git diff --check
```

- Dùng lệnh con vô hại để kiểm tra stdout, stderr, mã thoát và hủy. Kiểm tra riêng đường dẫn chứa khoảng trắng.
- Dùng ảnh/video mẫu để thử thành công, tệp đầu vào lỗi, thiếu FFmpeg và hủy giữa chừng. Kiểm tra cả tệp đầu ra lẫn trạng thái hiển thị.
- Đổi một tùy chọn, khởi động lại và kiểm tra giá trị được giữ. Thử cấu hình hỏng trên bản chạy riêng. Dùng hồ sơ Windows thử nghiệm để kiểm tra Review nếu cần xóa thống kê.
- Dùng máy ảo để xác minh dọn hệ thống, thay đổi dịch vụ và hành vi UAC.
