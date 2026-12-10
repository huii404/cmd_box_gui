# CMD BOX GUI

Bộ công cụ tối ưu hệ thống Windows, tiện ích tự động hóa và xử lý đa phương tiện hiệu năng cao trên nền tảng WPF (.NET 10).

Xem [danh sách tính năng](docs/FEATURES.md), [bản đồ mã nguồn &amp; kiểm tra](docs/DEVELOPMENT.md), [quy chuẩn UX/UI](docs/UI_UX_GUIDELINES.md) và [quy tắc nâng cấp &amp; commit](docs/RELEASE_RULES.md).

---

## 1. Tổng quan kiến trúc

- **Nền tảng**: C# 13, .NET 10 (`net10.0-windows10.0.19041.0`), WPF (Windows Presentation Foundation).
- **Giao diện**: Flat Modern Dark/Light theme, hỗ trợ chuyển đổi theme thời gian thực (`Colors.xaml` / `Controls.xaml`), thiết kế khối card chữ nhật đồng bộ.
- **Xử lý**: Asynchronous Task-based, Win32 P/Invoke, Native Image Enhancer (`unsafe`), tích hợp FFmpeg & Windows `powercfg`.

---

## 2. Phân hệ chính (Tóm tắt)

| Phân hệ                            | Mô tả ngắn                                                                                                                                                                                                                                                                             |
| :----------------------------------- | :---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **🧹 System Optimizer**        | Dọn rác đa tầng (Quick Clean, Deep Clean PRO, `Windows.old`, Dev/Browser Cache) & quản lý dịch vụ nền Windows.                                                                                                                                                                 |
| **⚡ Tiện Ích & Tự Động** | Auto Clicker theo tọa độ, Spam Text / Auto Paste dòng, và xuất/mở báo cáo pin Laptop (`powercfg`).                                                                                                                                                                             |
| **📁 Xử lý tệp**            | Tab **Media** hỗ trợ nén, đổi định dạng, làm nét, xóa metadata, tạo khung EXIF, tách âm thanh và cắt video. Tab **Xử lý file** chuyển đổi hàng loạt tệp Word (`.docx`, `.doc`, `.rtf`, `.odt`) sang PDF qua Microsoft Word hoặc LibreOffice. |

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

- **Hệ điều hành**: Windows 10 / Windows 11 (x64).
- **Môi trường phát triển**: .NET SDK 10.0 trở lên, Visual Studio 2022+ / VS Code.
- **Công cụ phụ trợ**: `ffmpeg.exe` cho tab Media, Microsoft Word hoặc LibreOffice `soffice.exe` cho chuyển đổi Word ➔ PDF trong tab Xử lý file.

```powershell
# Biên dịch Debug
dotnet build CMD_BOX_GUI.slnx

# Build -->chạy
dotnet run --project CMD_BOX_GUI.csproj

# Đóng gói .exe độc lập & nén .zip cho GitHub Release
.\build_release\build-release.ps1 -Version v1.2.2
```
