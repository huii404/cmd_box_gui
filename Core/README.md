# Xử lý nền

- `AppPaths.cs`, `OutputPath.cs` — Đường dẫn dữ liệu và tên tệp xuất.
- `StaRunner.cs` — Chạy công việc cần luồng STA, trả kết quả sau khi dọn tài nguyên.
- `BackgroundTarget.cs` — Gửi thao tác tới đúng cửa sổ nền.
- `ProcessRunner.cs` — Chạy tiến trình và thu stdout, stderr.
- `Logger.cs` — Xếp log cho Terminal chung.
- `SystemCore.cs` — Kiểm tra quyền, định dạng dung lượng, bỏ dấu tiếng Việt và xác nhận số thao tác Windows đã nhận.
- `NativeMethods.cs` — Khai báo API Windows.
- `NativeImageEnhancer.cs` — Xử lý ảnh và giữ metadata khi định dạng hỗ trợ.
- `PhotoAI.cs` — Chạy các model ONNX.
- `PhotoDevice.cs` — Khi thiếu cache, đo song song CPU/GPU. Đo lại tuần tự nếu hai thiết bị nhanh nhất chênh dưới 20% thời gian dự kiến cho ảnh.
- `PhotoGpuPacer.cs` — Điều tiết GPU giữa các ô ảnh.

---

**Lưu ý** ProcessRunner trả mã thoát hoặc `-1` khi lỗi. Khi hủy, ném `OperationCanceledException` và không thử lại. Xem [chi tiết](docs/README.md).
