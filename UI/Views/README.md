# Màn hình chức năng

- `ProcessingActions` — Chạy, dừng, xóa danh sách và mở thư mục xuất.
- `FileTabView` — Xem tệp và gửi sang Studio.
- `FileToolsView` — Xử lý file đặt thanh thao tác trên cùng; bên dưới là các card cứng (`Word ⇄ PDF`, `Đổi tên hàng loạt`) không popup, không tab con, không xổ xuống.
- `SettingsView` — Gộp Profile & Cài đặt thành 4 tab con: Profile & Cập nhật, Giao diện (Skin & Terminal), Phím tắt và Công cụ & Dữ liệu (FFmpeg, Word/LibreOffice).
- `OptimizerView` — Dọn hệ thống và quản lý dịch vụ.
- `ProfileView` — Chỉ gắn vào tab Profile khi mở. Tải thống kê bất đồng bộ khi mở Profile và tái sử dụng dòng nhật ký khi cuộn.
- `UtilitiesView` — Nhấp và gửi chữ dùng chung chế độ nền, đếm ngược chọn đích và nút chạy/dừng riêng.
- [Media/](Media/README.md) — Studio ảnh & video, mở trực tiếp từ thanh bên.

---

**Lưu ý** Mỗi view gồm `.xaml` và `.xaml.cs`. Giữ xử lý nghiệp vụ trong `Services/`.
