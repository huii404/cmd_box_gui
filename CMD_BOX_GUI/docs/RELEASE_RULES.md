# 🚀 Quy Tắc Nâng Cấp & Commit GitHub — CMD BOX GUI

Tài liệu quy chuẩn quản lý phiên bản, thông điệp commit và quy trình phát hành cho **CMD BOX GUI**.

---

## 1. Quy tắc đặt tên phiên bản (`vX.Y.Z`)

Áp dụng chuẩn **Semantic Versioning**: `vMAJOR.MINOR.PATCH`

| Thành phần                | Khi nào tăng                                                                                                                                                     | Ví dụ                  |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------ |
| **`MAJOR` (`X`)** | Thay đổi kiến trúc lớn, ra mắt hệ thống hoàn toàn mới (vd: LAN P2P) hoặc thay đổi cấu trúc `config.json` / SQLite không tương thích ngược. | `v1.0.0` ➔ `v2.0.0` |
| **`MINOR` (`Y`)** | Thêm tính năng mới, thêm Module hoặc Card mới, vẫn tương thích ngược với cấu hình cũ.                                                             | `v1.1.0` ➔ `v1.2.0` |
| **`PATCH` (`Z`)** | Sửa lỗi (`bug` / `error`), tối ưu nhỏ, dọn code thừa, tinh chỉnh UI hoặc cập nhật tài liệu.                                                       | `v1.2.0` ➔ `v1.2.1` |

- **Bản thử nghiệm (Pre-release, tùy chọn)**: Thêm hậu tố `-alpha.1`, `-beta.1`, `-rc.1` (ví dụ: `v2.0.0-beta.1`).
- Khi tăng `MAJOR` thì đặt `MINOR` và `PATCH` về `0`; khi tăng `MINOR` thì đặt `PATCH` về `0`.

---

## 2. Quy tắc Commit GitHub

### Cú pháp bắt buộc

```text
vX.Y.Z [loại] Nội dung ngắn gọn, rõ việc đã làm
```

### Danh sách `[loại]` chuẩn

| Loại                   | Ý nghĩa                                                  | Ví dụ                                                                 |
| ----------------------- | ---------------------------------------------------------- | ----------------------------------------------------------------------- |
| `[code]`              | Thêm tính năng mới hoặc nâng cấp logic nghiệp vụ  | `v1.2.0 [code] Thêm tính năng gộp và tách trang PDF`            |
| `[bug]`               | Sửa lỗi hành vi sai, hiển thị lệch, sai trạng thái | `v1.1.1 [bug] Giữ đường dẫn soffice.exe khi bấm kiểm tra lại` |
| `[error]`             | Sửa lỗi crash, exception runtime, lỗi build khẩn cấp  | `v1.1.2 [error] Chặn crash khi kéo thả thư mục bị khóa quyền` |
| `[docs]` / `[docx]` | Cập nhật file `.md`, tài liệu hướng dẫn, roadmap  | `v1.1.1 [docs] Đồng bộ FEATURES.md và bổ sung ROADMAP.md`        |
| `[ui]`                | Sửa giao diện XAML, màu theme, bố cục Card            | `v1.1.1 [ui] Chuyển card Nén và Xóa Metadata sang Full Button`    |
| `[perf]`              | Tối ưu tốc độ, RAM, giảm cấp phát bộ nhớ         | `v1.1.2 [perf] Giới hạn hàng đợi log trong Logger.cs`            |
| `[refactor]`          | Dọn code thừa, tái cấu trúc không đổi tính năng  | `v1.1.2 [refactor] Đưa SingleCardButton về Controls.xaml`          |
| `[chore]`             | Cập nhật `.csproj`, NuGet package, cấu hình repo     | `v1.1.0 [chore] Cập nhật package Microsoft.Data.Sqlite`             |

### Quy tắc viết nội dung commit

- **Ngắn gọn 1 dòng** (tối đa ~72 ký tự), bắt đầu bằng động từ rõ ràng (*Thêm, Sửa, Xóa, Tối ưu, Đồng bộ*).
- **1 commit = 1 mục đích**: Không gộp chung sửa bug, đổi UI và viết docs vào 1 commit khó tra cứu.
- **Tránh viết mơ hồ**: Không dùng `update`, `fix`, `test`, `done`, `sua loi`.

---

## 3. Checklist trước khi Commit & Nâng cấp phiên bản

- [X] **Build sạch**: Chạy `dotnet build CMD_BOX_GUI.slnx` đạt `0 Error, 0 Warning`.
- [X] **Kiểm tra diff**: Chạy `git diff --check` không có lỗi khoảng trắng/xung đột.
- [X] **Kiểm tra thực tế**:
  - Thử tệp mẫu thật (đặc biệt đường dẫn có dấu cách / tiếng Việt).
  - Kiểm tra cả **Dark Mode** và **Light Mode**.
  - Kiểm tra hủy tác vụ giữa chừng (`ESC / F6`) với tác vụ hàng loạt.
- [X] **Tuân thủ UI/UX**: Đối chiếu [UI_UX_GUIDELINES.md](UI_UX_GUIDELINES.md) (Full Button Card nếu không có setting phụ, ít màu, text ngắn gọn).
- [X] **Đồng bộ tài liệu**: Cập nhật [FEATURES.md](FEATURES.md), [DEVELOPMENT.md](DEVELOPMENT.md)  nếu có thay đổi tính năng/luồng code.
- [X] **Không lọt tệp rác**: Không commit `bin/`, `obj/`, log tạm, `config.json` cá nhân hay khóa bí mật.

---

## 4. Quy trình chốt bản phát hành (Release Tag)

```powershell
# 1. Kiểm tra trạng thái sạch và build Release
git status
dotnet build CMD_BOX_GUI\CMD_BOX_GUI.csproj -c Release

# 2. Tạo tag phiên bản và đẩy lên GitHub
git tag -a v1.2.0 -m "v1.2.0: Mở rộng Xử Lý File & PDF"
git push origin main --tags
```

- Với bản `MAJOR` có thay đổi cấu trúc cấu hình hoặc SQLite (`%LOCALAPPDATA%\CMD_BOX_GUI\usage_stats.db`), phải viết logic tự nâng cấp schema an toàn và sao lưu tệp cũ trước khi migrate.
- Nếu phát hiện lỗi nghiêm trọng sau khi phát hành, ưu tiên tạo bản `PATCH` (`[error]`) hoặc `git revert` commit gây lỗi thay vì `git push --force`.
