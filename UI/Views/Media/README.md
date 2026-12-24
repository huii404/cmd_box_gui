# Studio ảnh & video

- `MediaView.xaml` — Ba cột Hybrid NLE. Cột giữa chia dọc gồm khung Xem trước phía trên và **Inline Tool Dock chiều cao cố định** phía dưới (chỉ giữ nút chính, tối đa 3–4 nút/tab; không popup, không nút chạy lặp).
- `MediaView.xaml.cs` — Gắn điều khiển với các bước trong [MediaSteps.cs](../../../Services/Media/MediaSteps.cs).
- `MediaView.Queue.cs` — Lưu và khôi phục tệp, thứ tự tác vụ, mốc cắt và tùy chọn gộp đoạn.
- `MediaView.Preview.cs` — Hiển thị ảnh và điều khiển phát video.
- `MediaView.Dock.cs` — Quản lý Inline Tool Dock (Cắt video, Nối video, Ghép khung, Định dạng, AI làm nét) trực tiếp ở nửa dưới cột giữa.
- `MediaView.Pipeline.cs` — Chạy hàng đợi và ghi nhớ thư mục xuất gần nhất. Gỡ khỏi Dock chỉ bỏ tác vụ tương ứng. Thứ tự nối, ghép ảnh và ghép video được giữ riêng trong phiên. Tùy chọn dùng chung cả lô trừ mốc cắt và gộp đoạn.

---

**Lưu ý** Sửa thứ tự thực thi ở [MediaPipeline.cs](../../../Services/Media/MediaPipeline.cs). Giữ bố cục ba cột và log ở Terminal chung.

- Ghép khung dùng loại tệp đang chọn khi mở trực tiếp, tách ảnh và video khi chạy hàng đợi.
