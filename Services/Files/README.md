# Tệp và tài liệu

- `DocumentService.cs` — Chuyển đổi Word và PDF bằng Word trên luồng STA hoặc LibreOffice. Ghi cảnh báo nếu không giải phóng được COM hoặc thư mục tạm.
- `BulkRenameService.cs` — Đổi tên hàng loạt dùng Fast Content Fingerprint (kích thước + 64KB đầu/giữa/cuối → SHA-256), `{type}`, `{datetime}`, `{ms}`, `{size}`, `{seq}`, tự tránh trùng và hoàn tác 2 pha.
