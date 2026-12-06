# 📋 Danh Sách Tính Năng — CMD BOX GUI

Tài liệu chi tiết toàn bộ các tính năng **hiện có** và **đang lên kế hoạch (Roadmap)** của **CMD BOX GUI**.  
Quay lại trang tổng quan dự án: [README.md](README.md)

---

## 1. Tính năng hiện có

### 🧹 System Optimizer (`OptimizerView`)
- **Dọn Dẹp Ổ Đĩa & Bộ Nhớ Đệm (Disk Cleanup)**:
  - **Quick Clean**: Dọn nhanh `%temp%`, `C:\Windows\Temp`, WER, DirectX Shader Cache, Flush DNS và Thùng rác.
  - **Deep Clean PRO**: Quét sâu đa tầng (`Prefetch`, `WinSxS`, `Delivery Optimization`, Shader GPU NVIDIA/AMD, Event Logs...).
  - **Xóa `Windows.old`**: Dọn thư mục nâng cấp Windows cũ (`Windows.old`, `$Windows.~BT`, `$Windows.~WS`).
  - **Dọn Dev Cache**: Xóa cache của NPM, Yarn, Pip, NuGet, Gradle, Cargo, Composer.
  - **Dọn Cache Trình Duyệt**: Hỗ trợ 8 trình duyệt (Chrome, Edge, Brave, Cốc Cốc, Firefox, Opera, Vivaldi, Arc).
  - **Quét dung lượng rác thực tế** trên từng phân mục và theo dõi dung lượng trống ổ `C:`.
- **Quản Lý Dịch Vụ Rác (Services Manager)**:
  - Liệt kê dịch vụ tiêu hao RAM/CPU/Disk kèm mức độ an toàn (`Safe`, `Moderate`, `Complex`).
  - Lọc/tìm kiếm theo tên, đặt 4 chế độ khởi động (`Disabled`, `Manual`, `Auto`, `Auto Delayed`), chạy lẻ hoặc áp dụng hàng loạt trong 1 lần.

### ⚡ Tiện Ích & Tự Động (`UtilitiesView`)
- **Auto Clicker**: Tự động click theo tọa độ `X, Y` (có nút lấy tọa độ sau 3 giây), tùy chỉnh số lần và độ trễ (ms), hỗ trợ ngắt khẩn cấp `ESC / F6`.
- **Spam Text & Auto Paste Dòng**: Gửi lặp lại văn bản hoặc dán lần lượt từng dòng qua clipboard với độ trễ tùy chỉnh.
- **Báo Cáo Pin Laptop (Battery Report)**:
  - **Xuất file `.html`**: Chọn thư mục lưu `battery-report-*.html` qua `powercfg /batteryreport` và mở Explorer trỏ tới file.
  - **Mở trên Web**: Trích xuất và mở trực tiếp báo cáo pin trên trình duyệt.

### 🎬 Xử Lý Media (`MediaView`)
- **Video & Ảnh**:
  - **Nén Dung Lượng**: Nén video (H.264 CRF/Bitrate thích ứng 2-pass) và nén ảnh (`JPG`, `WEBP`, `PNG`) với 3 mức nén.
  - **Đổi Định Dạng**: Chế độ tự động thông minh (`HEIC/HEIF/AVIF ➔ JPG`, Video ➔ `MP4`) hoặc bảng tùy chỉnh định dạng & chất lượng đầu ra.
  - **Làm Nét Media**: Khử nhiễu và tăng độ nét cho video/ảnh với 3 cấp độ.
  - **Xóa Metadata**: Loại bỏ toàn bộ EXIF, GPS, thiết bị, ngày chụp khỏi ảnh và xóa metadata/chapters khỏi video (Stream Copy).
  - **Tạo Khung EXIF Ảnh**: Trích xuất thông số máy ảnh (Model, Tiêu cự, Khẩu độ, Tốc, ISO, Ống kính, Ngày chụp) gắn viền nghệ thuật với 3 kiểu khung (*Trắng Tối Giản Leica*, *Đen Điện Ảnh*, *Polaroid Cổ Điển*), hỗ trợ giải mã `.HEIC`/`.HEIF`/`.AVIF` qua FFmpeg fallback.
- **Âm Thanh & Cắt Video**:
  - **Tách Âm Thanh**: Trích xuất nhạc từ video ra `MP3`, `WAV`, `AAC`, `FLAC`, `OGG`.
  - **Cắt Video Nhanh**: Cắt đoạn theo giây bắt đầu và độ dài bằng Stream Copy tức thì không render lại.
- **Cấu Hình & Lưu Trữ**:
  - Tự động nhận diện hoặc chọn thủ công `ffmpeg.exe`.
  - Mặc định lưu tệp đầu ra vào thư mục **Tải xuống (`Downloads`)** của Windows.

### 🖥️ Không Gian Làm Việc (`MainWindow`)
- **Quản lý Tab & Kéo Thả**: Mở file text/script/nháp, kéo thả tệp trực tiếp vào ứng dụng để mở tab hoặc nạp vào Media.
- **Terminal Log**: Ghi log trực tiếp theo thời gian thực, hỗ trợ thu gọn/mở rộng, sao chép và xuất log ra file.
- **Menu Hệ Thống Nhanh**: Truy cập nhanh Task Manager, Device Manager, Services, Regedit, CMD/PowerShell ngoài.

---

## 2. Tính năng đang lên kế hoạch (Roadmap)

### 🎬 Mở rộng Xử Lý Media
- **Chuyển Video / Ảnh thành GIF & Tạo Thumbnail**: Cắt đoạn video sang GIF tối ưu bảng màu (`palettegen/paletteuse`) và trích xuất ảnh bìa tại mốc giây bất kỳ.
- **Cắt / Ghép & Nối Video (Merge & Join)**: Nối nhiều clip cùng chuẩn tức thì bằng FFmpeg concat demuxer mà không cần encode lại.
- **Chuyển Đổi Tỷ Lệ Khung Hình & Resize Hàng Loạt**: Đổi kích thước ảnh/video nhanh theo preset (`1080p`, `720p`, `1:1`, `9:16` TikTok/Reels, `16:9`).
- **Tạo Khung EXIF Nâng Cao**: Cho phép tùy chỉnh chữ ký/tác giả, bật/tắt chấm đỏ hoặc logo hãng, chọn thêm thông số hiển thị và xem trước (Live Preview) trước khi xuất.
- **Chèn Watermark / Logo Hàng Loạt**: Đóng dấu bản quyền chữ hoặc ảnh PNG trong suốt lên góc ảnh/video.
- **Gỡ Tiếng Video (Mute) & Chuẩn Hóa Âm Lượng (EBU R128)**: Tắt âm thanh video tức thì hoặc cân bằng âm lượng đồng đều giữa các clip.

### ⚡ Mở rộng Hệ Thống & Tiện Ích
- **Kiểm Tra Mã Băm File (MD5 / SHA-256)** và **Đổi Tên File Hàng Loạt (Batch Rename)**.
- **Hẹn Giờ Hệ Thống** (Tắt máy / Sleep / Khởi động lại) và chế độ chống ngủ màn hình (Caffeine).
