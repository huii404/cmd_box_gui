# Services — Logic nghiệp vụ

Các dịch vụ xử lý nghiệp vụ được gọi từ `UI/Views/*` và điều phối xuống `Core/`.

## [MediaService.cs](../MediaService.cs)
- **Nén video (`CompressVideoAsync`)**:
  - Probe trước độ phân giải, bitrate và codec/bitrate âm thanh (`ProbeCompressionDetailsAsync`).
  - Nén nhẹ 10–20% (CRF 19–22, `preset medium`, Pass 2 `preset fast` theo đúng `targetRatio`).
  - Chỉ chèn filter `scale` khi cạnh lẻ; dùng `-c:a copy` nếu âm thanh gốc đã là AAC đủ nhẹ.
  - Kiểm tra tệp đầu ra bằng `VerifyMediaFileAsync` (`-v error -xerror -frames:v 1`) trước khi thay thế; giữ bản gốc nếu tệp đã tối ưu sẵn.
- **Nén ảnh (`CompressImageAsync`)**:
  - Nén nhẹ JPEG (`-q:v 3–5`), WebP (`quality 76–88`), PNG (`-compression_level 6`).
  - Xác thực đầu ra bằng `VerifyMediaFileAsync`, giữ bản gốc nếu không giảm được dung lượng.
- **Tác vụ khác**: đổi định dạng, tách audio, trích khung hình, xóa metadata, tạo khung EXIF và gọi `NativeImageEnhancer`.

## [MediaJoin.cs](../MediaJoin.cs)
- Probe 1 lần thông số của toàn bộ video đầu vào (`JoinProbe`).
- **Luồng nhanh**: nếu tất cả cùng codec, kích thước, `pix_fmt`, góc xoay và cấu hình audio thì nối thẳng bằng `-f concat -c copy -movflags +faststart`.
- **Luồng chuẩn hóa chọn lọc**: khi khác thông số, chỉ re-encode các tệp lệch chuẩn (`MatchesNormalizedTarget`) và giữ nguyên các tệp đã khớp.
- Tự kiểm tra tệp ghép bằng `VerifyMediaFileAsync`; nếu ghép chọn lọc lỗi sẽ tự chuẩn hóa nốt các tệp còn lại rồi ghép lại.

## [MediaTrim.cs](../MediaTrim.cs)
- Trích khung hình xem trước theo mốc thời gian cho hộp thoại cắt video.
- Cắt theo nhiều đoạn (`VideoSegment`) và ghép các đoạn đã chọn qua `ConcatClipsAsync`.

## [MediaQueueStore.cs](../MediaQueueStore.cs)
- Lưu và khôi phục danh sách hàng đợi Media tại `media-queue.json` cạnh tệp EXE.

## [DownloadService.cs](../DownloadService.cs)
- Tải tệp từ URL hỗ trợ HTTP Range và kiểm tra ETag để tiếp tục tải an toàn.
- Báo tiến độ và hỗ trợ hủy tác vụ qua `CancellationToken`.

## [DocumentService.cs](../DocumentService.cs)
- Chuyển đổi tài liệu Word ⇄ PDF thông qua LibreOffice (`soffice --headless`).

## [OptimizerService.cs](../OptimizerService.cs)
- Dọn rác hệ thống: Quick Clean, Deep Clean PRO, Windows.old, Dev Cache, cache trình duyệt.
- Quét dung lượng rác và bật/tắt dịch vụ Windows trong danh sách an toàn.

## [GhostCleanupService.cs](../GhostCleanupService.cs) & `GhostFolders/`
- Quét thư mục còn sót lại của ứng dụng đã gỡ (`GhostFolderScanner`, `InstalledAppIndex`).
- Đồng bộ điều kiện kiểm tra giữa `ScanAsync` và `StillMatches`, chuyển an toàn vào Thùng rác.

## [UtilityService.cs](../UtilityService.cs)
- Xuất báo cáo pin (`powercfg /batteryreport`).
- Điều khiển Auto Clicker, Spam Text và Auto Paste.

## [AppUpdateService.cs](../AppUpdateService.cs)
- Kiểm tra phiên bản mới qua GitHub Releases và tải gói cập nhật.
- Đồng bộ các tệp model ONNX theo thư mục phiên bản khi nâng cấp.

## [SettingsService.cs](../SettingsService.cs)
- Đọc/ghi cấu hình ứng dụng tại `%LOCALAPPDATA%\CMD_BOX_GUI\config.json`.

## [ThemeService.cs](../ThemeService.cs)
- Nạp và chuyển đổi bộ màu giao diện thông qua `DynamicResource`.

## [DialogService.cs](../DialogService.cs)
- Mở thống nhất các hộp thoại trong `UI/Dialogs/` gắn đúng cửa sổ chủ (`Owner`).

## [TelemetryDbService.cs](../TelemetryDbService.cs)
- Ghi nhận và truy vấn lịch sử, thống kê sử dụng cục bộ trong SQLite (`usage_stats.db`).

## [Feature.cs](../Feature.cs)
- Danh mục tính năng toàn ứng dụng và tìm kiếm không dấu cho bảng lệnh nhanh `Ctrl+K`.
