# 📋 Tính Năng — CMD BOX GUI

## 🧹 System Optimizer (`OptimizerView`)
- **Dọn ổ đĩa & Cache**:
  - **Quick Clean**: `%temp%`, `C:\Windows\Temp`, WER, DirectX Shader Cache, Flush DNS, Thùng rác.
  - **Deep Clean PRO**: `Prefetch`, `WinSxS`, Delivery Optimization, Shader GPU (NVIDIA/AMD), Event Logs.
  - **Windows.old & Dev/Browser Cache**: Xóa `Windows.old`/`$Windows.~BT`/`$Windows.~WS`; dọn cache NPM, Yarn, Pip, NuGet, Gradle, Cargo, Composer và 8 trình duyệt (Chrome, Edge, Brave, Cốc Cốc, Firefox, Opera, Vivaldi, Arc).
  - **Thư mục ma**: Quét thư mục rỗng và cache cũ từ 30 ngày, xem đường dẫn và chọn từng mục để đưa vào Thùng rác. Kiểm tra lại trước khi dọn. Quick Clean sẽ làm trống Thùng rác.
  - **Quét dung lượng**: Đo dung lượng rác từng mục và theo dõi dung lượng trống ổ `C:`.
- **Quản lý Dịch vụ (`Services Manager`)**: Liệt kê dịch vụ kèm mức độ an toàn (`Safe`, `Moderate`, `Complex`), lọc/tìm kiếm, đổi chế độ khởi động (`Disabled`, `Manual`, `Auto`, `Auto Delayed`) đơn lẻ hoặc hàng loạt.

## ⚡ Tiện Ích & Tự Động (`UtilitiesView`)
- **Auto Clicker**: Click theo tọa độ `X, Y` (hỗ trợ lấy tọa độ sau 3 giây), tùy chỉnh số lần, độ trễ (ms) và nút Dừng.
- **Spam Text / Auto Paste**: Gửi lặp văn bản hoặc dán từng dòng qua clipboard theo độ trễ.
- **Báo Cáo Pin**: Xuất `battery-report-*.html` (`powercfg /batteryreport`) vào thư mục chọn trước hoặc mở trực tiếp trên trình duyệt.

## 📁 Xử Lý Tệp (`FileProcessingView`)
- **Media (`MediaView`)**:
  - **Video & Ảnh**: Nén dung lượng (H.264 2-pass / `JPG`, `WEBP`, `PNG`), đổi định dạng (tự động `HEIC/HEIF/AVIF ➔ JPG`, Video ➔ `MP4` hoặc tùy chỉnh), làm nét 3 cấp độ, xóa metadata/EXIF/GPS, tạo khung EXIF (Leica, Điện ảnh, Polaroid; hỗ trợ `.HEIC`/`.AVIF` qua FFmpeg).
  - **Âm thanh & Cắt**: Tách âm thanh (`MP3`, `WAV`, `AAC`, `FLAC`, `OGG`); cắt video nhanh bằng Stream Copy.
  - **Cắt Video Nhanh → Chọn đoạn**: Kéo mốc đầu và cuối, dùng ← → để chỉnh 0,1 giây, xem ảnh tại mốc và thêm nhiều đoạn. Xuất từng đoạn hoặc nối theo thứ tự danh sách cho mỗi video. Mặc định lấy 15 giây đầu. Khi nạp nhiều tệp, xem trước trên tệp đầu và dùng chung bộ mốc. “Đến cuối video” theo thời lượng riêng của từng tệp. Bỏ qua tệp nếu một đoạn bắt đầu ngoài thời lượng. Stream Copy có thể lệch mốc theo khung hình chính.
  - **Cấu hình**: Tự nhận diện hoặc chọn `ffmpeg.exe`; mặc định xuất ra `Downloads`.
- **Tài liệu (`FileToolsView`)**: Chuyển hàng loạt `.docx`, `.doc`, `.rtf`, `.odt` sang `.pdf` (nhấn chọn hoặc kéo thả tệp/thư mục); ưu tiên Microsoft Word (COM), fallback LibreOffice (`soffice.exe --headless`, hỗ trợ chọn bản Portable), xuất ra `Downloads`.

## 📊 Profile & Thống Kê (`ReviewView`)
- **Cập nhật ứng dụng**: Khi mở Profile, kiểm tra bản ổn định trên [GitHub Releases](https://github.com/huii404/cmd_box_gui/releases/latest) tối đa một lần mỗi giờ, hoặc bấm **Kiểm tra lại**. Hỗ trợ tag GUI_V1.2.3, v1.2.3 và 1.2.3.
- Bản portable win-x64 chạy với quyền người dùng có thể tải sau khi xác nhận. Ứng dụng kiểm tra SHA-256 do GitHub cung cấp và phiên bản EXE, lưu bản cũ cạnh ứng dụng dưới tên CMD_BOX_GUI.exe.vX.Y.Z.bak. Mở lại để dùng bản mới. Nếu không thể cài trực tiếp, dùng nút GitHub tải ZIP thủ công.
- Hiển thị cấp bậc, danh hiệu, tổng dung lượng đã dọn, top tính năng, thông tin máy, nhật ký hoạt động gần đây (lưu tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`) và nút làm mới / đặt lại.

## 🖥️ Không Gian Làm Việc (`MainWindow`)
- **Tab & Kéo thả**: Xem tệp văn bản/script chỉ đọc, kéo thả tệp vào cửa sổ để mở tab hoặc nạp vào Media / File.
- **Terminal Log**: Log thời gian thực, hỗ trợ thu gọn/mở rộng, sao chép và xuất file.
- **Menu Hệ Thống**: Mở nhanh Task Manager, Device Manager, Services, Network Connections, Regedit, CMD/PowerShell ngoài.
