# CMD BOX GUI v1.6.1

Ứng dụng desktop WPF (.NET 10, `net10.0-windows10.0.19041.0`) tổng hợp dọn hệ thống, quản lý dịch vụ, tự động hóa và xử lý media/tài liệu.

## Tài liệu

- [Tính năng &amp; cách dùng](docs/FEATURES.md)
- [Hướng dẫn phát triển &amp; quy chuẩn UI](docs/DEVELOPMENT.md)
- [Báo cáo bug &amp; điểm chưa tối ưu (chỉ báo cáo)](docs/AUDIT_REPORT.md)

## Cấu trúc mã nguồn

```text
CMD_BOX_GUI/
├── build_release/      # Script đóng gói phát hành (build-release.ps1)
├── Core/               # Logger, NativeImageEnhancer, NativeMethods, ProcessRunner, SystemCore
├── Models/             # Mô hình dữ liệu & Observable (AppModels.cs)
├── Services/           # Optimizer, GhostFolders, Media, Document, Utility, Settings, Theme, Telemetry, Update
├── UI/
│   ├── Dialogs/        # FormatSettingsWindow, GhostFoldersWindow, JoinVideoWindow, TrimVideoWindow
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

Sau khi debug và chạy thử xong, chỉ cần chạy 1 lệnh:

```powershell
.\build_release\build-release.ps1
```

Script [`build_release/build-release.ps1`](build_release/build-release.ps1) sẽ tự động build & nén `.zip`, đồng bộ tag `GUI_V<version>`, tổng hợp ghi chú phát hành từ git commit (kèm dung lượng & SHA-256), tạo tag và đẩy file lên GitHub Releases.

*(Tùy chọn khi cần: `-NoPublish` chỉ build cục bộ, `-SkipBuild` dùng lại file `.zip` sẵn có, `-DryRun` xem trước ghi chú, `-Token "<GITHUB_PAT>"` truyền token trực tiếp.)*
