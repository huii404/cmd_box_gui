# Xử lý nền

- `ProcessRunner.cs` — Chạy tiến trình và thu stdout, stderr.
- `Logger.cs` — Xếp log cho Terminal chung.
- `SystemCore.cs` — Kiểm tra quyền và định dạng dung lượng.
- `NativeMethods.cs` — Khai báo API Windows.
- `NativeImageEnhancer.cs` — Đọc ảnh, khử nhiễu, phóng to và chỉnh màu.
- `PhotoAI.cs` — Chạy các model ONNX.
- `PhotoDevice.cs` — Chọn CPU/GPU và quản lý phiên chạy.
- `PhotoGpuPacer.cs` — Điều tiết GPU giữa các ô ảnh.

---

**Lưu ý** ProcessRunner trả mã thoát hoặc `-1` khi lỗi. Khi hủy, ném `OperationCanceledException` và không thử lại. Xem [chi tiết](docs/README.md).
