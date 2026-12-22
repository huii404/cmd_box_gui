# Services — Logic nghiệp vụ

Các dịch vụ xử lý nghiệp vụ được gọi từ `UI/Views/*` và điều phối xuống `Core/`. Toàn bộ tệp phân theo thư mục chức năng (giữ chung `namespace CMD_BOX_GUI.Services` trừ `GhostFolders/`).

## `Media/` — Xử lý ảnh, video & hàng đợi
- **[MediaPipeline.cs](../Media/MediaPipeline.cs)** điều phối lô và chuỗi bước, kiểm tra tệp, dọn thư mục tạm, gom đầu ra để nối video hoặc ghép ảnh. View truyền các bước, callback trạng thái và hộp thoại. Service chỉ phụ thuộc .NET và Logger.
- **[MediaService.cs](../Media/MediaService.cs)**: lõi dùng chung — nhận diện định dạng, tìm/kiểm tra `ffmpeg.exe`, probe thông số, xác thực đầu ra (`VerifyMediaFileAsync`), đọc khung ảnh & xoay EXIF.
- **[MediaCompression.cs](../Media/MediaCompression.cs)**: nén video (`CompressVideoAsync`) và nén ảnh (`CompressImageAsync`, `CompressMediaAsync`).
- **[MediaTransform.cs](../Media/MediaTransform.cs)**: đổi định dạng (`ConvertMediaFormatAsync`), làm nét ảnh (`EnhanceImageAsync`), tách âm thanh (`ExtractAudioAsync`), cắt ảnh từ video (`ExtractMultipleFramesAsync`) và xóa metadata (`StripMetadataAsync`).
- **[MediaExifFrame.cs](../Media/MediaExifFrame.cs)**: trích xuất EXIF và dựng khung ảnh Leica / Glass (`CreateExifFrameAsync`, `DrawGlassExifFrame`).
- **[MediaJoin.cs](../Media/MediaJoin.cs)**: nối nhiều video với probe 1 lần (`JoinProbe`), luồng nối nhanh Stream Copy và chuẩn hóa chọn lọc (`MatchesNormalizedTarget`).
- **[MediaTrim.cs](../Media/MediaTrim.cs)**: trích khung xem trước theo mốc thời gian, cắt nhiều đoạn (`VideoSegment`) và ghép đoạn qua `ConcatClipsAsync`.
- **[MediaAudioSpeed.cs](../Media/MediaAudioSpeed.cs)**: tắt âm thanh / chỉnh âm lượng (`AdjustVideoAudioAsync`) và đổi tốc độ chậm/nhanh (`ChangeVideoSpeedAsync`, nối chuỗi `atempo`).
- **[MediaCollage.cs](../Media/MediaCollage.cs)**: ghép N khung ảnh (tự động hoặc lưới `Cột × Hàng` tùy chỉnh, hỗ trợ zoom/pan từng khung, xuất PNG).
- **[MediaQueueStore.cs](../Media/MediaQueueStore.cs)**: lưu và khôi phục hàng đợi Media tại `media-queue.json` cạnh tệp EXE.

## `Files/` — Tài liệu & tải tệp
- **[DownloadService.cs](../Files/DownloadService.cs)**: tải tệp từ URL hỗ trợ HTTP Range, ETag, báo tiến độ và hủy qua `CancellationToken`.
- **[DocumentService.cs](../Files/DocumentService.cs)**: chuyển đổi tài liệu Word ⇄ PDF thông qua LibreOffice (`soffice --headless`).

## `System/` & `GhostFolders/` — Hệ thống, dọn rác & tiện ích
- **[OptimizerService.cs](../System/OptimizerService.cs)**: dọn rác hệ thống (Quick Clean, Deep Clean PRO, Windows.old, Dev Cache, cache trình duyệt), quét dung lượng và bật/tắt dịch vụ Windows an toàn.
- **[GhostCleanupService.cs](../System/GhostCleanupService.cs)** & `GhostFolders/`: quét thư mục còn sót của ứng dụng đã gỡ (`GhostFolderScanner`, `InstalledAppIndex`), đồng bộ `ScanAsync` / `StillMatches`, chuyển an toàn vào Thùng rác.
- **[UtilityService.cs](../System/UtilityService.cs)**: xuất báo cáo pin (`powercfg /batteryreport`), Auto Clicker, Spam Text và Auto Paste.

## `App/` — Hạ tầng ứng dụng
- **[AppUpdateService.cs](../App/AppUpdateService.cs)**: kiểm tra phiên bản mới qua GitHub Releases, tải cập nhật và đồng bộ model ONNX.
- **[SettingsService.cs](../App/SettingsService.cs)**: đọc/ghi cấu hình ứng dụng tại `%LOCALAPPDATA%\CMD_BOX_GUI\config.json`.
- **[ThemeService.cs](../App/ThemeService.cs)**: nạp và chuyển đổi bộ màu giao diện thông qua `DynamicResource`.
- **[DialogService.cs](../App/DialogService.cs)**: mở thống nhất các hộp thoại trong `UI/Dialogs/` gắn đúng `Owner`.
- **[TelemetryDbService.cs](../App/TelemetryDbService.cs)**: ghi nhận và truy vấn lịch sử, thống kê sử dụng trong SQLite (`usage_stats.db`).
- **[Feature.cs](../App/Feature.cs)**: danh mục tính năng toàn ứng dụng và tìm kiếm không dấu cho bảng lệnh nhanh `Ctrl+K`.
