# Nhận diện thư mục còn sót

- `GhostFolderScanner.cs` — Quét và kiểm tra lại ứng viên.
- `InstalledAppIndex.cs` — Đối chiếu với ứng dụng còn cài.
- `Models.cs` — Định nghĩa ứng viên, độ tin cậy và kết quả quét.

---

**Lưu ý** Giữ `ScanAsync` và `StillMatches` đồng bộ. Mục `ReviewOnly` chỉ để xem.
