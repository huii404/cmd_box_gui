# CMD BOX GUI

Ứng dụng desktop WPF cho Windows (`.NET 10`, `net10.0-windows10.0.19041.0`) tích hợp dọn hệ thống, quản lý dịch vụ, tự động hóa và xử lý media/tài liệu.

**Phiên bản hiện tại:** `v1.9.1` — [Ghi chú phát hành](build_release/notes/v1.9.1.md) · [Hướng dẫn phát triển](docs/DEVELOPMENT.md) · [Kiểm thử hiệu năng](tests/README.md)

## Tính năng chính

| Nhóm | Mô tả |
| :--- | :--- |
| **Hệ thống & Dịch vụ** | Dọn nhanh/sâu, `Windows.old`, cache dev/trình duyệt, DNS, quét dung lượng, thư mục ma (chuyển vào Thùng rác), đổi chế độ khởi động dịch vụ. |
| **Media & Ảnh** | Hàng đợi + xem trước ảnh/video, chạy pipeline FFmpeg (JPG, WEBP, PNG, HEIC, AVIF, MP4, MP3), cắt/nối video, xóa/tạo khung EXIF, AI làm nét 2× (tự chọn CPU/iGPU/GPU rời). |
| **Tài liệu & Internet** | Chuyển đổi `DOC/DOCX/RTF/ODT ⇄ PDF` (Word / LibreOffice); tải HTTP/HTTPS đa kết nối (1/2/4/8). |
| **Tiện ích & Shell** | Auto click, gửi lặp, báo cáo pin HTML, tìm nhanh `Ctrl+K`, kéo thả, Terminal 500 dòng, tự kiểm tra cập nhật GitHub Releases. |

## Yêu cầu & Biên dịch

- **.NET 10 SDK** (build) · **FFmpeg** (media) · **Microsoft Word** hoặc **LibreOffice** (Word ⇄ PDF).

```powershell
dotnet build CMD_BOX_GUI.slnx
dotnet run --project CMD_BOX_GUI.csproj
```

## Đóng gói & Phát hành

Cần 3 model ONNX cục bộ (không lưu Git): `Models/NAFNet-SIDD-width32.onnx`, `Models/RealESRGAN/general.onnx`, `Models/AdaptiveLUT/srgb.onnx`.

```powershell
.\build_release\build-release.ps1            # Tạo ZIP trong publish/vX.Y.Z/
.\build_release\build-release.ps1 -SkipBuild # Kiểm tra ZIP sẵn có
.\build_release\build-release.ps1 -Publish   # Phát hành GitHub (tag GUI_VX.Y.Z)
```

> Khi cài, giải nén EXE cùng thư mục `Models/vX.Y.Z/`. Từ `1.8.0` cần cập nhật thủ công một lần do đổi cấu trúc gói.
> Tùy chọn phát hành: `-Draft`, `-Overwrite`, `-SkipBuild`. Chi tiết kiến trúc xem [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
