# Dịch vụ ứng dụng

- `AppUpdateService.cs` — Kiểm tra GitHub Releases và đồng bộ model.
- `SettingsService.cs` — Đọc và lưu config.json trong thư mục dữ liệu chung của `AppPaths`.
- `ThemeService.cs` — Chuyển bảng màu.
- `DialogService.cs` — Mở hộp thoại với cửa sổ cha.
- `TelemetryDbService.cs` — Đọc, ghi và đặt lại thống kê theo thứ tự trên luồng nền, giữ 200 nhật ký gần nhất.
- `Feature.cs` — Ánh xạ Ctrl+K đến tính năng và cấu hình của từng mục. Đồng bộ tên mục với `MainWindow.Search.cs`.

---

**Lưu ý** Khi thêm tính năng, kiểm tra cả điều hướng trong `MainWindow.Search.cs`.
