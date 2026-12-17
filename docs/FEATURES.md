# 📋 Tính Năng — CMD BOX GUI v1.4.0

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
  - **Cắt Video Nhanh → Chọn đoạn**: Mỗi video lưu mốc và cách xuất riêng. Tệp mới bắt đầu với 15 giây đầu hoặc toàn bộ nếu ngắn hơn. Kéo hai đầu để chỉnh mốc, kéo giữa để dời đoạn. Dùng ←/→ để chỉnh 0,1 giây hoặc **Đến cuối** để lấy phần còn lại. **Áp mốc cho tất cả** sao chép một lần, giữ cách xuất của từng video. Từ hai đoạn, chọn **Nối đoạn** hoặc **Xuất riêng**. **Lưu mốc** quay lại card, **Cắt ngay** chạy trực tiếp. Nếu mốc bắt đầu của một đoạn vượt hoặc trùng thời lượng, ứng dụng bỏ qua video đó và ghi log. Stream Copy có thể lệch theo khung hình chính.
  - **Nối Video → Xếp thứ tự**: Chọn ít nhất hai video, kéo thả hoặc dùng Lên/Xuống để sắp xếp. Nối ngay xuất một MP4 H.264/AAC 30 fps theo khung hình video đầu, thêm viền khi khác tỷ lệ và chèn khoảng lặng khi thiếu tiếng. Tệp xuất có hậu tố `_joined` trong thư mục tải xuống mặc định.
  - **Cấu hình**: Tự nhận diện hoặc chọn `ffmpeg.exe`; mặc định xuất ra `Downloads`.
- **Tài liệu (`FileToolsView`)**: Chuyển hàng loạt `.docx`, `.doc`, `.rtf`, `.odt` sang `.pdf` (nhấn chọn hoặc kéo thả tệp/thư mục); ưu tiên Microsoft Word (COM), fallback LibreOffice (`soffice.exe --headless`, hỗ trợ chọn bản Portable), xuất ra `Downloads`.

## 📊 Profile & Thống Kê (`ReviewView`)
- **Cập nhật ứng dụng**: Khi mở Profile, kiểm tra bản ổn định trên [GitHub Releases](https://github.com/huii404/cmd_box_gui/releases/latest) tối đa một lần mỗi giờ, hoặc bấm **Kiểm tra lại**. Hỗ trợ tag GUI_V1.2.3, v1.2.3 và 1.2.3.
- Bản portable win-x64 chạy với quyền người dùng có thể tải sau khi xác nhận. Ứng dụng kiểm tra SHA-256 do GitHub cung cấp và phiên bản EXE, lưu bản cũ cạnh ứng dụng dưới tên CMD_BOX_GUI.exe.vX.Y.Z.bak. Mở lại để dùng bản mới. Nếu không thể cài trực tiếp, dùng nút GitHub tải ZIP thủ công.
- Hiển thị tên người dùng, tên máy, lượt chạy, tổng dung lượng đã dọn và nhật ký hoạt động gần đây (lưu tại `%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`) và nút làm mới / đặt lại.

## 🖥️ Không Gian Làm Việc (`MainWindow`)
- **Tìm tính năng**: Nhấn Ctrl+K, nhập tên hoặc từ khóa như `ghep video`, `don rac`, `pdf`. Dùng ↑/↓ rồi Enter hoặc bấm kết quả để đến đúng mục. Esc đóng tìm kiếm. Tác vụ chỉ chạy khi bạn chọn chạy.
- **Tab & Kéo thả**: Xem tệp văn bản/script chỉ đọc, kéo thả tệp vào cửa sổ để mở tab hoặc nạp vào Media / File.
- **Terminal Log**: Hiển thị tối đa 500 mục gần nhất. Có thể thu gọn, sao chép và xuất lịch sử này ra tệp.
- **Menu Hệ Thống**: Mở nhanh Task Manager, Device Manager, Services, Network Connections, Regedit, CMD/PowerShell ngoài.
