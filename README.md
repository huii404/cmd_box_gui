# CMD BOX GUI v1.6.0

- [Danh sách tính năng và cách dùng](docs/FEATURES.md)
- [Hướng dẫn phát triển, quy chuẩn UI và phát hành](docs/DEVELOPMENT.md)

---

## 1. Tổng quan kiến trúc

- **Nền tảng**: C#, .NET 10 (`net10.0-windows10.0.19041.0`), WPF (Windows Presentation Foundation).
- **Giao diện**: Flat Modern Dark/Light theme, hỗ trợ chuyển đổi theme thời gian thực (`Colors.xaml` / `Controls.xaml`), thiết kế khối card chữ nhật đồng bộ.
- **Xử lý**: Asynchronous Task-based, Win32 P/Invoke, Native Image Enhancer (`unsafe`), tích hợp FFmpeg & Windows `powercfg`.

## 2. Cấu trúc thư mục mã nguồn

```text
CMD_BOX_GUI/
├── build_release/      # Script đóng gói phát hành (build-release.ps1)
├── Core/               # Tầng lõi: Logger đa luồng, Win32 P/Invoke, ProcessRunner, NativeImageEnhancer, SystemCore
├── Models/             # Mô hình dữ liệu và các đối tượng Observable (AppModels.cs)
├── Services/           # Tìm kiếm, media, tài liệu, dọn dẹp, cập nhật và lưu trữ
├── tests/Performance/  # Đo hiệu năng trên dữ liệu mẫu
├── UI/
│   ├── Controls/       # Controls dùng chung: FileQueuePopup, StatusBanner
│   ├── Styles/         # Resource dictionaries: Colors.xaml, Controls.xaml
│   └── Views/          # UserControls giao diện chính (OptimizerView, UtilitiesView, FileProcessingView, MediaView, FileToolsView, ReviewView, FileTabView)
├── MainWindow.xaml     # Shell điều hướng, Tab Workspace và Console Log Terminal
└── App.xaml            # Điểm khởi chạy ứng dụng
```

---

## 3. Yêu cầu hệ thống & Biên dịch

- Cài .NET 10 SDK để build. Dùng FFmpeg cho video và âm thanh. Chuyển đổi tài liệu (Word ⇄ PDF) cần Microsoft Word hoặc LibreOffice.

```powershell
# Biên dịch Debug
dotnet build CMD_BOX_GUI.slnx

# Build -->chạy
dotnet run --project CMD_BOX_GUI.csproj

# Đóng gói .exe độc lập & nén .zip cho GitHub Release
.\build_release\build-release.ps1
```
