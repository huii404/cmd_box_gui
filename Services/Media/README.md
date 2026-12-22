# Xử lý media

- `MediaPipeline.cs` — Chạy từng lô, nối các bước và dọn tệp tạm.
- `MediaService.cs` — Nhận diện định dạng, tìm FFmpeg và kiểm tra đầu ra.
- `MediaTrim.cs` — Cắt đoạn video và đọc khung xem trước.
- `MediaJoin.cs` — Kiểm tra tương thích và nối video.
- `MediaAudioSpeed.cs` — Chỉnh âm lượng và tốc độ.
- `MediaTransform.cs` — Đổi định dạng, làm nét, tách âm thanh hoặc khung hình và xóa metadata.
- `MediaCompression.cs` — Nén ảnh và video.
- `MediaExifFrame.cs` — Đọc EXIF và dựng khung ảnh.
- `MediaCollage.cs` — Ghép ảnh theo lưới và xuất PNG.
- `MediaQueueStore.cs` — Lưu đường dẫn vào media-queue.json cạnh EXE.

---

**Lưu ý** Giữ `MediaPipeline` độc lập với WPF. Bước cắt có thể trả nhiều tệp. Chuyển tất cả sang bước sau và không ghi đè bản gốc.
