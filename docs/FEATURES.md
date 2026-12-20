# Tính Năng — CMD BOX GUI v1.8.0

## System Optimizer (`OptimizerView`)

- **Quick Clean**: `%LOCALAPPDATA%\Temp`, `%SystemRoot%\Temp`, WER, DirectX Shader Cache, Flush DNS, Thùng rác.
- **Deep Clean PRO**: `Prefetch`, `WinSxS`, Delivery Optimization, Shader GPU (NVIDIA/AMD/Intel) và tệp log cũ. Giữ Windows Event Logs.
- **Windows.old & Cache**: Xóa `Windows.old`/`$Windows.~BT`/`$Windows.~WS`; dọn cache NPM, Yarn, Pip, NuGet, Gradle, Cargo, Composer và trình duyệt phát hiện được.
- **Dừng** cho phép ngắt quét hoặc dọn. Các thay đổi đã hoàn thành vẫn được giữ.
- **Thư mục ma**: Quét thư mục rỗng, cache và nhật ký theo nội dung, không giới hạn tuổi. BlueStacks chỉ được chọn nếu thư mục Local riêng chỉ chứa nhật ký đã nhận diện, có log gỡ và không khớp ứng dụng đang dùng. Quét lại trước khi đưa vào Thùng rác. Các mục ở gốc ổ đĩa, dấu vết ảnh Windows và dữ liệu chưa xác định chỉ hiện để xem.
- **Quét dung lượng**: Đo dung lượng trống ổ hệ thống và ước lượng rác.
- **Dịch vụ Windows**: Hiển thị mức an toàn (`Safe`, `Moderate`, `Complex`), lọc theo nhóm (`Tất cả mức độ`, `An toàn`, `Cần cân nhắc`), đổi chế độ khởi động (`Disabled`, `Manual`, `Auto`, `Auto Delayed`) đơn lẻ hoặc hàng loạt.

## Tiện Ích & Tự Động (`UtilitiesView`)

- **Auto Clicker**: Click tại `(X, Y)` (có lấy tọa độ sau 3 giây), chỉnh số lần, độ trễ (ms) và dừng.
- **Spam Text / Auto Paste**: Gửi lặp văn bản hoặc dán từng dòng qua clipboard theo độ trễ.

## Thanh trạng thái

- **Báo cáo pin**: Nhấn phần trăm pin để chọn nơi lưu báo cáo HTML từ `powercfg /batteryreport`. Explorer chọn tệp sau khi xuất.

## Xử Lý Tệp (`FileProcessingView`)

- **Media (`MediaView`)**:
  - **Khôi phục hàng đợi**: Lưu đường dẫn theo thứ tự vào `media-queue.json` cạnh ứng dụng khi thêm, gỡ hoặc xóa hết. Mở lại Media sẽ bỏ qua tệp không còn tồn tại và không tự bật tác vụ.
  - **Không gian Hybrid 3 cột (log ra Terminal)**: **Hàng đợi** độc lập (trái, nạp ảnh/video bất kỳ lúc nào kèm thumbnail ảnh/video và tiến độ từng tệp), **Xem trước** toàn chiều cao không overlay (giữa, ảnh/video kèm thanh phát, tua và giữ vị trí khi chuyển tab), **Pipeline tác vụ** (phải, công tắc bật/tắt gán **mỗi tệp nhiều bước có sắp xếp `↑/↓`** hoặc **nhiều tệp / `Áp tất cả`** giữ nguyên tệp không tương thích; mặc định nén dung lượng tắt, chạy nối chuỗi qua tệp tạm rồi xuất 1 tệp cuối).
  - **Video & Ảnh**: Nén (H.264 2-pass / `JPG`, `WEBP`, `PNG`), đổi định dạng (mặc định `HEIC/HEIF/AVIF → JPG`, Video → `MP4`), làm nét ảnh AI 2× (Real-ESRGAN) kèm hộp thoại `EnhanceSettingsWindow` để bật khử nhiễu tùy chọn (NAFNet SIDD) và chỉnh màu tự động (Adaptive 3D LUT) chạy offline trên CPU, xóa metadata/EXIF/GPS, tạo khung EXIF (Leica, Kính Phản Quang).
  - **Âm thanh & Video**: Tách âm thanh (`MP3`), cắt ảnh đều từ video.
  - **Cắt video nhanh**: Mở dialog `TrimVideoWindow` để lưu mốc/cách xuất riêng từng tệp (mặc định 15 giây đầu), kéo mốc hoặc dùng `←/→` (0,1s), `Đến cuối`, `Áp mốc cho tất cả`, hỗ trợ `Nối đoạn` / `Xuất riêng`.
  - **Nối video**: Mở dialog `JoinVideoWindow`, chọn ≥ 2 video, kéo thả hoặc Lên/Xuống để xếp thứ tự.
  - **Cấu hình**: Tự nhận diện/chọn `ffmpeg.exe`; mặc định xuất ra `Downloads`.
- **Tài liệu (`FileToolsView`)**: Chuyển hàng loạt `.docx/.doc/.rtf/.odt → .pdf` và `.pdf → .docx`, xuất ra `Downloads`. Mỗi lần chuyển bằng Word chờ tối đa 2 phút. Nếu Word quá hạn, ứng dụng thử LibreOffice khi có sẵn.

## Profile & Thống Kê (`ReviewView`)

- **Cập nhật**: Kiểm tra GitHub Releases tối đa 1 lần/giờ hoặc bấm `Kiểm tra lại` (hỗ trợ tag `GUI_V1.2.3`, `v1.2.3`, `1.2.3`). Bản portable `win-x64` xác thực SHA-256 trước khi thay thế và lưu bản sao `.bak`.
- **Thống kê**: Tên người dùng, tên máy, lượt chạy, dung lượng đã dọn và dòng thời gian hoạt động (`%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`).

## Không Gian Làm Việc (`MainWindow`)

- **Tìm tính năng (`Ctrl+K`)**: Gõ từ khóa (vd: `ghep video`, `don rac`, `pdf`), chọn bằng `↑/↓` + `Enter` (nhảy thẳng tới mục, không tự bật tác vụ Media), đóng bằng `Esc`.
- **Tab & Kéo thả**: Xem tệp văn bản/script chỉ đọc; kéo thả để mở tab hoặc nạp vào Media / Tài liệu.
- **Terminal Log**: Giữ 500 dòng gần nhất; thu gọn, sao chép hoặc xuất tệp.
- **Menu hệ thống**: Mở nhanh Task Manager, Device Manager, Services, Network Connections, Regedit, CMD/PowerShell ngoài.
