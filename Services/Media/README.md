# Xử lý media

- `MediaSteps.cs` — Chọn định dạng, đặt tên và thực thi từng bước từ cấu hình Studio.
- `MediaPipeline.cs` — Chạy từng lô, sắp thứ tự nối/ghép theo tệp gốc trước khi gom các đoạn đã xử lý, nối các bước và dọn tệp tạm.
- `MediaService.cs` — Tìm FFmpeg, đọc thời lượng và thông số nén.
- `MediaFormats.cs` — Nhận diện ảnh và video theo đuôi tệp.
- `MediaTrim.cs` — Cắt đoạn video và đọc khung xem trước.
- `MediaJoin.cs` — Kiểm tra tương thích và nối video.
- `MediaAudioSpeed.cs` — Chỉnh âm lượng và tốc độ.
- `MediaTransform.cs` — Đổi định dạng, cân bằng màu theo ảnh, làm nét và tách nội dung media.
- `MediaCompression.cs` — Nén ảnh và video.
- `MediaExifFrame.cs` — Đọc EXIF và dựng khung ảnh.
- `MediaCollage.cs` — Ghép ảnh theo lưới và xuất PNG.
- `MediaQueueStore.cs` — Lưu đường dẫn, tác vụ theo thứ tự, mốc cắt và gộp đoạn trong `media-queue.json` cạnh EXE. Vẫn đọc mảng đường dẫn cũ.

---

**Lưu ý** Giữ `MediaPipeline` độc lập với WPF. Bước cắt có thể trả nhiều tệp. Chuyển tất cả sang bước sau và không ghi đè bản gốc.

- MediaVideoCollage.cs dùng FFmpeg để ghép MP4 đến hết clip ngắn nhất, lấy âm thanh ô đầu.
