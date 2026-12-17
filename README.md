# CMD BOX GUI

Xem [danh sách tính năng](docs/FEATURES.md), [bản đồ mã nguồn &amp; kiểm tra](docs/DEVELOPMENT.md), [quy chuẩn UX/UI](docs/UI_UX_GUIDELINES.md) và [quy tắc nâng cấp &amp; commit](docs/RELEASE_RULES.md).

---

## 1. Tổng quan kiến trúc

- **Nền tảng**: C# 13, .NET 10 (`net10.0-windows10.0.19041.0`), WPF (Windows Presentation Foundation).
- **Giao diện**: Flat Modern Dark/Light theme, hỗ trợ chuyển đổi theme thời gian thực (`Colors.xaml` / `Controls.xaml`), thiết kế khối card chữ nhật đồng bộ.
- **Xử lý**: Asynchronous Task-based, Win32 P/Invoke, Native Image Enhancer (`unsafe`), tích hợp FFmpeg & Windows `powercfg`.

---

## 2. Phân hệ chính (Tóm tắt)

Chi tiết tính năng hiện có nằm trong [FEATURES.md](docs/FEATURES.md).

---

## 3. Cấu trúc thư mục mã nguồn

```text
CMD_BOX_GUI/
├── build_release/      # Script đóng gói phát hành (build-release.ps1)
├── Core/               # Tầng lõi: Logger đa luồng, Win32 P/Invoke, ProcessRunner, NativeImageEnhancer, SystemCore
├── Models/             # Mô hình dữ liệu và các đối tượng Observable (AppModels.cs)
├── Services/           # Tầng nghiệp vụ: OptimizerService, MediaService, DocumentService, UtilityService, ThemeService, SettingsService, TelemetryDbService
├── UI/
│   ├── Controls/       # Controls dùng chung: FileQueuePopup, StatusBanner
│   ├── Styles/         # Resource dictionaries: Colors.xaml, Controls.xaml
│   └── Views/          # UserControls giao diện chính (OptimizerView, UtilitiesView, FileProcessingView, MediaView, FileToolsView, ReviewView, FileTabView)
├── MainWindow.xaml     # Shell điều hướng, Tab Workspace và Console Log Terminal
└── App.xaml            # Điểm khởi chạy ứng dụng
```

---

## 4. Yêu cầu hệ thống & Biên dịch

- **Công cụ phụ trợ**: `ffmpeg.exe` , `soffice.exe`

```powershell
# Biên dịch Debug
dotnet build CMD_BOX_GUI.slnx

# Build -->chạy
dotnet run --project CMD_BOX_GUI.csproj

# Đóng gói .exe độc lập & nén .zip cho GitHub Release
.\build_release\build-release.ps1  # Lấy phiên bản từ CMD_BOX_GUI.csproj
```
