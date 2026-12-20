# CMD BOX GUI v1.8.0

Ứng dụng desktop WPF (.NET 10, `net10.0-windows10.0.19041.0`) tổng hợp dọn hệ thống, quản lý dịch vụ, tự động hóa và xử lý media/tài liệu.

## Tài liệu

- [Tính năng &amp; cách dùng](docs/FEATURES.md)
- [Hướng dẫn phát triển &amp; quy chuẩn UI](docs/DEVELOPMENT.md)

## Cấu trúc mã nguồn

```text
CMD_BOX_GUI/
├── build_release/      # Script đóng gói phát hành (build-release.ps1) & notes/
├── Core/               # Logger, NativeImageEnhancer, NativeMethods, PhotoAI, ProcessRunner, SystemCore
├── Models/             # Mô hình dữ liệu (AppModels.cs) & model ONNX nhúng (AdaptiveLUT, RealESRGAN, NAFNet)
├── Services/           # Optimizer, GhostFolders, Media/Queue/Trim/Join, Document, Dialog, Utility, Settings, Theme, Telemetry, Update
├── UI/
│   ├── Dialogs/        # EnhanceSettingsWindow, FormatSettingsWindow, GhostFoldersWindow, JoinVideoWindow, TrimVideoWindow
│   ├── Styles/         # Colors.xaml, Controls.xaml
│   └── Views/          # Optimizer, Utilities, FileProcessing, Media, FileTools, Review, FileTab
├── MainWindow.xaml(.cs)# Shell điều hướng, tìm kiếm (Ctrl+K), tab & terminal log
└── App.xaml(.cs)       # Điểm khởi chạy
```

## Yêu cầu & Biên dịch

- **.NET 10 SDK** để build. **FFmpeg** cho xử lý media/âm thanh. **Microsoft Word** hoặc **LibreOffice** cho Word ⇄ PDF.

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
```

## Đóng gói & Phát hành

Yêu cầu **PowerShell 7.2+ (`pwsh`)**, **.NET 10 SDK**, **Git** và **FFmpeg** trong `PATH` (chạy từ thư mục chứa `CMD_BOX_GUI.slnx`).

1. Đặt `<Version>` trong `CMD_BOX_GUI.csproj` (`X.Y.Z`).
2. Viết ghi chú phát hành vào `build_release/notes/vX.Y.Z.md` (xem [mẫu v1.8.0](build_release/notes/v1.8.0.md); file trống hoặc thiếu sẽ dừng). Script tự thêm tên ZIP, dung lượng, SHA-256 và commit.
3. Commit & push lên `origin`. Xác thực bằng GitHub CLI (`gh`), `GH_TOKEN`/`GITHUB_TOKEN` (hoặc `.env` cục bộ).
4. Chạy `.\build_release\build-release.ps1` để kiểm thử, đóng gói, xác minh và tạo release thật với tag `GUI_VX.Y.Z` (dừng nếu working tree còn thay đổi hoặc `HEAD` lệch `origin`).

| Tùy chọn                                  | Hành vi                                                                                    |
| :------------------------------------------ | :------------------------------------------------------------------------------------------ |
| `-DryRun`                                 | Xem ghi chú & thông tin Git cục bộ, không build/ghi file/kết nối GitHub.             |
| `-NoPublish`                              | Kiểm thử và đóng gói cục bộ (cho phép thay đổi chưa commit).                    |
| `-NoPublish -SkipBuild`                   | Kiểm tra lại ZIP/manifest sẵn có và chạy lại kiểm thử.                             |
| `-SkipTests`                              | Bỏ qua bước kiểm thử `tests/Regression` khi đóng gói (có thể chạy kiểm thử Media AI bằng `dotnet run --project tests/MediaAI/Smoke.csproj`). |
| `-Draft` / `-Prerelease`                | Tạo bản nháp hoặc bản thử nghiệm.                                                    |
| `-Overwrite`                              | Cập nhật release đã có (dùng `-Overwrite -Draft:$false` để công bố bản nháp). |
| `-NotesFile <path>` / `-Notes "<text>"` | Ghi đè nội dung ghi chú cho lần chạy này.                                            |
