# Core — Logic nền tảng

Các thành phần chạy mức thấp, độc lập với giao diện WPF (tiến trình, log, Win32 API và AI ảnh cục bộ).

## [ProcessRunner.cs](../ProcessRunner.cs)
- `RunProcessAsync`: chạy tiến trình ngoài (`ffmpeg`, `soffice`, lệnh hệ thống) và trả mã thoát (`-1` khi lỗi).
- Hủy qua `CancellationToken` sẽ dừng toàn bộ cây tiến trình rồi ném `OperationCanceledException`.
- `RunCommandAndGetOutputAsync`: gộp `stdout` và `stderr` theo thứ tự thực thi.

## [Logger.cs](../Logger.cs)
- Ghi log phân mức (`Info`, `Success`, `Warning`, `Error`) từ mọi luồng nền.
- Đẩy log về Terminal chung trên UI thread an toàn.

## [SystemCore.cs](../SystemCore.cs)
- Kiểm tra quyền Administrator và thông tin môi trường chạy.
- Định dạng dung lượng (`FormatBytes`) và quản lý đường dẫn dữ liệu cục bộ.

## [NativeMethods.cs](../NativeMethods.cs)
- Khai báo P/Invoke Win32 cho Auto Clicker, Spam Text và thao tác cửa sổ.
- Hỗ trợ chuyển tệp/thư mục vào Thùng rác và truy vấn trạng thái hệ thống.

## [NativeImageEnhancer.cs](../NativeImageEnhancer.cs)
- Đọc ảnh bằng `BitmapCacheOption.OnLoad` để không khóa tệp nguồn.
- Kiểm tra giới hạn bộ nhớ trước khi chạy pipeline: `Denoise` → `Upscale` → `Color`.
- Giải phóng bộ đệm `src` sớm trước khi dựng `BitmapSource` và lưu ảnh kèm metadata EXIF / ICC profile (JPEG Q92, PNG, BMP).

## [PhotoAI.cs](../PhotoAI.cs)
- `Open`: khởi tạo ONNX Runtime với `ORT_ENABLE_ALL`; nhánh DirectML tắt `EnableMemoryPattern`, chạy `ORT_SEQUENTIAL`, không bật `ep.dml.enable_graph_capture` khi tensor nằm ở CPU allocator.
- `Upscale`: Real-ESRGAN 2× tái sử dụng `OrtValue`, chuyển đổi BGRA ↔ NCHW bằng SIMD (`Vector<uint>` / `Vector<float>`).
- `Denoise`: NAFNet SIDD tái sử dụng `OrtValue` và chuẩn hóa pixel bằng SIMD.
- `Color`: Adaptive 3D LUT áp màu song song theo từng hàng bằng `Parallel.For`.

## [PhotoDevice.cs](../PhotoDevice.cs)
- Liệt kê GPU qua DXGI `EnumAdapters1`, bỏ `AdapterFlags.Software` nhưng giữ nguyên chỉ số gốc cho DirectML, lưu kèm `Luid` và `DedicatedVram`.
- Benchmark mẫu trên CPU và từng GPU, loại bỏ GPU lệch RGB > 3, lưu kết quả vào `photo-device.json` (vẫn lưu kể cả khi một GPU bị loại).
- Chọn thiết bị tối ưu theo công thức `Startup + Tile × số ô`, giữ 1 session tuần tự và tự giải phóng sau ~60 giây rảnh.
- Lỗi runtime trên GPU sẽ loại GPU lỗi và chuyển sang GPU tốt kế tiếp hoặc CPU (không fallback khi bị hủy).

## [PhotoGpuPacer.cs](../PhotoGpuPacer.cs)
- Đọc thời gian rảnh người dùng qua `GetLastInputInfo` (không đọc nội dung phím/chuột).
- Điều tiết nghỉ giữa các ô DirectML theo mức độ tương tác: nghỉ 25% (< 1,5s), 10% (1,5–5s), 0% (≥ 5s) để tránh giật giao diện Windows.
