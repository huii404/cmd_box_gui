# Dịch vụ ứng dụng

- `AppUpdateService.cs` — Kiểm tra GitHub Releases và đồng bộ model.
- `SettingsService.cs` — Đọc và lưu config.json.
- `ThemeService.cs` — Chuyển bảng màu.
- `DialogService.cs` — Mở hộp thoại với cửa sổ cha.
- `TelemetryDbService.cs` — Lưu thống kê vào usage_stats.db.
- `Feature.cs` — Khai báo tính năng và từ khóa Ctrl+K.

---

**Lưu ý** Khi thêm tính năng, kiểm tra cả điều hướng trong `MainWindow.Search.cs`.
