# Dịch vụ ứng dụng

- `AppUpdateService.cs` — Kiểm tra GitHub Releases và đồng bộ model.
- `SettingsService.cs` — Đọc và lưu `config.json` (giao diện, skin, cỡ chữ Terminal, phím tắt) trong thư mục dữ liệu chung của `AppPaths`.
- `ThemeService.cs` — Quản lý các Skin giao diện (Sáng/Tối, Catppuccin, Nord, Dracula, Tokyo Night, Matrix) và cập nhật bảng màu runtime.
- `HotkeyService.cs` — Phân tích, khớp phím tắt tùy chỉnh và đăng ký phím tắt toàn cục Win32 (`RegisterHotKey`). Tạm hủy đăng ký trong lúc ghi tổ hợp mới.
- `DialogService.cs` — Mở hộp thoại với cửa sổ cha.
- `TelemetryDbService.cs` — Đọc, ghi và đặt lại thống kê theo thứ tự trên luồng nền, giữ 200 nhật ký gần nhất.
- `Feature.cs` — Ánh xạ Ctrl+K đến tính năng và cấu hình của từng mục. Đồng bộ tên mục với `MainWindow.Search.cs`.

---

**Lưu ý** Khi thêm tính năng, kiểm tra cả điều hướng trong `MainWindow.Search.cs`.
