# MediaView

- `MediaView.xaml` — Bố cục hàng đợi, xem trước và chuỗi tác vụ.
- `MediaView.xaml.cs` — Khởi tạo trạng thái và đăng ký tác vụ.
- `MediaView.Queue.cs` — Thêm, gỡ, lưu hàng đợi và gán bước.
- `MediaView.Preview.cs` — Hiển thị ảnh và điều khiển phát video.
- `MediaView.Dialogs.cs` — Mở hộp thoại cắt, nối và ghép ảnh.
- `MediaView.Pipeline.cs` — Đọc cài đặt, tạo job và cập nhật trạng thái.

---

**Lưu ý** Sửa thứ tự thực thi ở [MediaPipeline.cs](../../../Services/Media/MediaPipeline.cs). Giữ bố cục ba cột và log ở Terminal chung.
