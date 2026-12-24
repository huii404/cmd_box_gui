# CMD BOX GUI

Ứng dụng desktop WPF cho Windows (`.NET 10`, `net10.0-windows10.0.19041.0`) tích hợp dọn hệ thống, quản lý dịch vụ, tự động hóa và xử lý media/tài liệu.

**Phiên bản hiện tại:** `v1.9.3` — [Ghi chú phát hành](https://github.com/huii404/cmd_box_gui/releases/tag/GUI_V1.9.3) · [Hướng dẫn phát triển](docs/DEVELOPMENT.md)

## Bản đồ mã nguồn

- `App.xaml(.cs)` khởi động WPF và chờ ghi xong thống kê khi thoát. `AssemblyInfo.cs` xác định nơi tìm tài nguyên theme.
- `MainWindow.xaml(.cs)` quản lý tab, điều hướng và Terminal. `MainWindow.Search.cs` xử lý Ctrl+K. Khi ghi phím tắt, ứng dụng tạm ngừng các phím tắt đã đăng ký.
- `CMD_BOX_GUI.slnx` nhóm dự án. `CMD_BOX_GUI.csproj` cấu hình build và phiên bản. `app.manifest` khai báo quyền chạy.
- [UI](UI/README.md) → [Services](Services/README.md) → [Core](Core/README.md) · [Models](Models/README.md) · [Assets](Assets/README.md) · [Đóng gói](build_release/README.md)

---

**Lưu ý** Đọc README tại thư mục cần sửa và cập nhật khi đổi trách nhiệm của tệp.

## Tính năng chính

| Nhóm                            | Mô tả                                                                                                                                                                                                               |
| :------------------------------- | :-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Hệ thống & Dịch vụ** | Dọn nhanh/sâu, `Windows.old`, cache dev/trình duyệt, DNS, quét dung lượng, thư mục ma (chuyển vào Thùng rác), đổi chế độ khởi động dịch vụ.                                                  |
| **Studio ảnh & video**    | Khôi phục tác vụ và mốc cắt theo tệp, xem trước, cấu hình và chạy FFmpeg (JPG, WEBP, PNG, HEIC, AVIF, MP4, MP3), cắt/nối video, xóa/tạo khung EXIF, AI làm nét 2× (tự chọn CPU/iGPU/GPU rời). |
| **Xử lý file**           | Cấu hình Word/LibreOffice và chuyển đổi `DOC/DOCX/RTF/ODT ⇄ PDF`.                                                                                                                                            |
| **Tiện ích & Shell**     | Auto click, gửi lặp, báo cáo pin HTML, tìm nhanh `Ctrl+K`, kéo thả, Terminal 500 dòng, tự kiểm tra cập nhật GitHub Releases.                                                                            |

## Yêu cầu & Biên dịch

- **.NET 10 SDK** (build) · **FFmpeg** (media) · **Microsoft Word** hoặc **LibreOffice** (Word ⇄ PDF).

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
```

## Đóng gói & Phát hành

Lưu ghi chú theo phiên bản trong `docs/notes/vX.Y.Z.md`. Git bỏ qua thư mục này. Script dùng ghi chú khi tạo `release.md` và yêu cầu nội dung không trống khi đăng lên GitHub Releases.

Cần 3 model ONNX cục bộ (không lưu Git): `Models/NAFNet-SIDD-width32.onnx`, `Models/RealESRGAN/general.onnx`, `Models/AdaptiveLUT/srgb.onnx`.

```powershell
.\build_release\build-release.ps1            # Tạo ZIP trong publish/vX.Y.Z/
.\build_release\build-release.ps1 -SkipBuild # Kiểm tra ZIP sẵn có
.\build_release\build-release.ps1 -Publish   # Phát hành GitHub (tag GUI_VX.Y.Z)
```

> Khi cài, giải nén EXE cùng thư mục `Models/vX.Y.Z/`. Từ `1.8.0` cần cập nhật thủ công một lần do đổi cấu trúc gói.
> Tùy chọn phát hành: `-Draft`, `-Overwrite`, `-SkipBuild`. Chi tiết kiến trúc xem [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
