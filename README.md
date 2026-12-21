# CMD BOX GUI v1.9.1

Ứng dụng desktop WPF (.NET 10, `net10.0-windows10.0.19041.0`) tổng hợp dọn hệ thống, quản lý dịch vụ, tự động hóa và xử lý media/tài liệu.

## Điểm mới trong 1.9.1

- **Internet** hỗ trợ tải tệp từ liên kết HTTP/HTTPS với 1, 2, 4 hoặc 8 kết nối tùy máy chủ.
- **Media → Làm nét ảnh** tự chọn CPU, GPU tích hợp hoặc GPU rời cho Real-ESRGAN 2×. Lần đầu có thể lâu hơn do đo tốc độ. Terminal hiển thị thiết bị được chọn. Không cần cấu hình GPU hay bản cài riêng.

Xem [ghi chú 1.9.1](build_release/notes/v1.9.1.md) và [kiểm thử hiệu năng](tests/README.md).

## Tài liệu

- [Tính năng &amp; cách dùng](docs/FEATURES.md)
- [Hướng dẫn phát triển &amp; quy chuẩn UI](docs/DEVELOPMENT.md)

## Cấu trúc mã nguồn

```text
CMD_BOX_GUI/
├── build_release/      # Script đóng gói phát hành (build-release.ps1) & notes/
├── Core/               # Logger, NativeImageEnhancer, NativeMethods, PhotoAI, PhotoDevice, ProcessRunner, SystemCore
├── Models/             # AppModels.cs và model ONNX rời (AdaptiveLUT, RealESRGAN, NAFNet)
├── Services/           # Download, Optimizer, GhostFolders, Media/Queue/Trim/Join, Document, Dialog, Utility, Settings, Theme, Telemetry, Update
├── UI/
│   ├── Dialogs/        # EnhanceSettingsWindow, FormatSettingsWindow, GhostFoldersWindow, JoinVideoWindow, TrimVideoWindow
│   ├── Styles/         # Colors.xaml, Controls.xaml
│   └── Views/          # Internet, Optimizer, Utilities, FileProcessing, Media, FileTools, Review, FileTab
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

Chạy từ gốc dự án bằng Windows PowerShell 5.1 hoặc PowerShell 7. Build cục bộ cần .NET 10 SDK và ba tệp không lưu trong Git gồm `Models/NAFNet-SIDD-width32.onnx`, `Models/RealESRGAN/general.onnx` và `Models/AdaptiveLUT/srgb.onnx`. Không cần commit, push hoặc token.

```powershell
.\build_release\build-release.ps1
.\build_release\build-release.ps1 -SkipBuild
```

Lệnh đầu tạo ZIP trong `publish/vX.Y.Z/`. Lệnh sau kiểm tra lại gói đã có. Khi cài, giải nén cả EXE và `Models/vX.Y.Z/` cùng nhau. **Từ 1.8.0 phải tải và giải nén thủ công một lần** vì trình cập nhật cũ chỉ nhận ZIP một tệp. Giữ thư mục model cũ nếu cần quay lại bản sao lưu.

Để phát hành, đặt Version trong csproj, viết `build_release/notes/vX.Y.Z.md`, commit và push lên origin. Xác thực bằng gh, GH_TOKEN hoặc GITHUB_TOKEN. Chạy `.\build_release\build-release.ps1 -Publish` để tạo release `GUI_VX.Y.Z`. Thêm `-Draft` để tạo nháp, `-Overwrite` để thay gói cùng commit hoặc `-SkipBuild` để dùng ZIP từ bản build sạch cùng commit.
