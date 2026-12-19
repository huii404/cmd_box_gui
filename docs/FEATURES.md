# Tính Năng — CMD BOX GUI v1.6.1

## System Optimizer (`OptimizerView`)

- **Quick Clean**: `%LOCALAPPDATA%\Temp`, `%SystemRoot%\Temp`, WER, DirectX Shader Cache, Flush DNS, Thùng rác.
- **Deep Clean PRO**: `Prefetch`, `WinSxS`, Delivery Optimization, Shader GPU (NVIDIA/AMD/Intel) và tệp log cũ. Giữ Windows Event Logs.
- **Windows.old & Cache**: Xóa `Windows.old`/`$Windows.~BT`/`$Windows.~WS`; dọn cache NPM, Yarn, Pip, NuGet, Gradle, Cargo, Composer và trình duyệt phát hiện được.
- **Dừng** cho phép ngắt quét hoặc dọn. Các thay đổi đã hoàn thành vẫn được giữ.
- **Thư mục ma**: Quét cây thư mục rỗng/cache cũ ≥ 30 ngày; mục ở gốc ổ đĩa, dấu vết ảnh Windows và dữ liệu chưa xác định chỉ hiện để xem.
- **Quét dung lượng**: Đo dung lượng trống ổ hệ thống và ước lượng rác.
- **Dịch vụ Windows**: Hiển thị mức an toàn (`Safe`, `Moderate`, `Complex`), lọc theo mức độ, đổi chế độ khởi động (`Disabled`, `Manual`, `Auto`, `Auto Delayed`) đơn lẻ hoặc hàng loạt.

## Tiện Ích & Tự Động (`UtilitiesView`)

- **Auto Clicker**: Click tại `(X, Y)` (có lấy tọa độ sau 3 giây), chỉnh số lần, độ trễ (ms) và dừng.
- **Spam Text / Auto Paste**: Gửi lặp văn bản hoặc dán từng dòng qua clipboard theo độ trễ.
- **Báo Cáo Pin**: Xuất `battery-report-*.html` (`powercfg /batteryreport`) hoặc mở trực tiếp trên trình duyệt.

## Xử Lý Tệp (`FileProcessingView`)

- **Media (`MediaView`)**:
  - **Video & Ảnh**: Nén (H.264 2-pass / `JPG`, `WEBP`, `PNG`), đổi định dạng (mặc định `HEIC/HEIF/AVIF → JPG`, Video → `MP4`), làm nét 3 cấp độ, xóa metadata/EXIF/GPS, tạo khung EXIF (Leica, Kính Phản Quang).
  - **Âm thanh & Video**: Tách âm thanh (`MP3`, `WAV`, `AAC`, `FLAC`, `OGG`), cắt ảnh đều từ video.
  - **Cắt video nhanh**: Lưu mốc/cách xuất riêng từng tệp (mặc định 15 giây đầu), kéo mốc hoặc dùng `←/→` (0,1s), `Đến cuối`, `Áp mốc cho tất cả`, hỗ trợ `Nối đoạn` / `Xuất riêng`.
  - **Nối video**: Chọn ≥ 2 video, kéo thả hoặc Lên/Xuống để xếp thứ tự.
  - **Cấu hình**: Tự nhận diện/chọn `ffmpeg.exe`; mặc định xuất ra `Downloads`.
- **Tài liệu (`FileToolsView`)**: Chuyển hàng loạt `.docx/.doc/.rtf/.odt → .pdf` và `.pdf → .docx`, xuất ra `Downloads`. Mỗi lần chuyển bằng Word chờ tối đa 2 phút. Nếu Word quá hạn, ứng dụng thử LibreOffice khi có sẵn.

## Profile & Thống Kê (`ReviewView`)

- **Cập nhật**: Kiểm tra GitHub Releases tối đa 1 lần/giờ hoặc bấm `Kiểm tra lại` (hỗ trợ tag `GUI_V1.2.3`, `v1.2.3`, `1.2.3`). Bản portable `win-x64` xác thực SHA-256 trước khi thay thế và lưu bản sao `.bak`.
- **Thống kê**: Tên người dùng, tên máy, lượt chạy, dung lượng đã dọn và dòng thời gian hoạt động (`%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`).

## Không Gian Làm Việc (`MainWindow`)

- **Tìm tính năng (`Ctrl+K`)**: Gõ từ khóa (vd: `ghep video`, `don rac`, `pdf`), chọn bằng `↑/↓` + `Enter`, đóng bằng `Esc`.
- **Tab & Kéo thả**: Xem tệp văn bản/script chỉ đọc; kéo thả để mở tab hoặc nạp vào Media / Tài liệu.
- **Terminal Log**: Giữ 500 dòng gần nhất; thu gọn, sao chép hoặc xuất tệp.
- **Menu hệ thống**: Mở nhanh Task Manager, Device Manager, Services, Network Connections, Regedit, CMD/PowerShell ngoài.
