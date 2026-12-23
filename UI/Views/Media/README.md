# Studio ảnh & video

- `MediaView.xaml` — Ba cột. Cột phải gồm khung thao tác phía trên và khung tác vụ kèm cấu hình FFmpeg phía dưới.
- `MediaView.xaml.cs` — Gắn điều khiển với các bước trong [MediaSteps.cs](../../../Services/Media/MediaSteps.cs).
- `MediaView.Queue.cs` — Lưu và khôi phục tệp, thứ tự tác vụ, mốc cắt và tùy chọn gộp đoạn.
- `MediaView.Preview.cs` — Hiển thị ảnh và điều khiển phát video.
- `MediaView.Dialogs.cs` — Mở hộp thoại cắt, nối và ghép ảnh. Lưu mốc cắt sau khi xác nhận.
- `MediaView.Pipeline.cs` — Chạy hàng đợi và ghi nhớ thư mục xuất gần nhất.

---

**Lưu ý** Sửa thứ tự thực thi ở [MediaPipeline.cs](../../../Services/Media/MediaPipeline.cs). Giữ bố cục ba cột và log ở Terminal chung.

- Ghép khung dùng loại tệp đang chọn khi mở trực tiếp, tách ảnh và video khi chạy hàng đợi.
