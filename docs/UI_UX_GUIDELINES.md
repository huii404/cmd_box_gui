# 🎨 Hướng Dẫn Đồng Bộ UX/UI — CMD BOX GUI

Tài liệu quy chuẩn thiết kế giao diện và trải nghiệm người dùng cho **CMD BOX GUI**, dựa trên hệ thống style hiện tại trong `UI/Styles/Colors.xaml`, `UI/Styles/Controls.xaml`, `Services/ThemeService.cs` và các View chuẩn (`MediaView`, `FileToolsView`).

---

## 1. Triết lý thiết kế

- **Đơn giản & Trực diện**: Mỗi màn hình tập trung vào thao tác chính, không nhồi nhét giải thích dài dòng hay nhiều lớp hộp thoại lồng nhau.
- **Ít màu sắc**: Chỉ dùng bảng màu trung tính (xám/trắng dịu mắt) làm nền và dùng màu nhấn (Accent) một cách tiết chế để báo trạng thái hoặc nút hành động chính.
- **Đồng nhất giữa các Module**: Các module xử lý tệp hàng loạt (`MediaView`, `FileToolsView`, ...) dùng chung cấu trúc:
  1. **Top Bar**: Sub-tab bên trái (`SubTabButton`) + Thanh nút hành động chung bên phải (`▶ Chạy`, `🗑️ Xóa Tệp`, `📂 Mở Thư Mục`).
  2. **Workspace giữa**: Danh sách các Card chức năng trong `ScrollViewer`.
  3. **Bottom Status Bar**: `FlatProgressBar` (ẩn khi rảnh) + dòng trạng thái bên trái + trạng thái Engine/công cụ nền bên phải.

---

## 2. Quy chuẩn Khối Chức Năng Card (Card Pattern)

Mọi Card chức năng đều dùng `Border` kế thừa `CardPanel` (`CornerRadius="8"`, `AllowDrop="True"`), hỗ trợ **cả nhấn chọn tệp lẫn kéo thả tệp/thư mục**, và đổi viền thành `AccentCyan` (`BorderThickness="1.5"`) khi được chọn (`SetActiveCard`).

Tùy theo Card có **setting phụ** hay không mà chọn 1 trong 2 mẫu sau:

### Loại A — Card CÓ setting phụ (Khung bo Button + Setting bên phải)
Áp dụng khi người dùng cần chỉnh nhanh thông số ngay trên Card (ví dụ: mức nén, định dạng xuất, số giây cắt trong `MediaView`).

- **Khung ngoài (`Border`)**: `Padding="12,10"`, chia `Grid` 2 cột (`*` và `Auto`).
- **Cột trái (`*`)**: `Button` dùng style `CardPickerZone` (nền `BgInput`, viền `BorderSubtle`, `CornerRadius="6"`), bên trong gồm tiêu đề, mô tả ngắn 1 dòng và badge đếm số tệp (`0 tệp` / `📂 N tệp`) ở bên phải.
- **Cột phải (`Auto`, `Margin="16,0,0,0"`)**: Chứa các control tùy chỉnh gọn (`ComboBox`, `FlatTextBox`, `SecondaryButton`).

### Loại B — Card KHÔNG có setting phụ (Full Button cho cả Card)
Áp dụng khi chức năng chạy tự động, không cần tùy chọn phụ trên Card (ví dụ: `Card_word_to_pdf` trong `FileToolsView`).

- **Không lồng khung**: Đặt `Padding="0"` trên `Border` ngoài.
- **Full Button**: Đặt 1 `Button` dùng style `SingleCardButton` (`Background="Transparent"`, `BorderThickness="0"`, hover `BgCardHover`, `CornerRadius="7"`, `Padding="14,11"`) phủ toàn bộ diện tích Card.
- Người dùng chỉ thấy **1 khối duy nhất**, nhấn hoặc kéo thả vào bất kỳ điểm nào trên Card đều thao tác được ngay.

---

## 3. Hệ thống Màu Sắc (Ít Màu & Hỗ trợ Dark/Light)

**Bắt buộc** dùng `{DynamicResource ...}` (không hardcode mã màu hex trong `*.xaml` của View) để `ThemeService.SetTheme(...)` chuyển đổi mượt giữa **Dark Mode** (mặc định) và **Light Mode**.

| Nhóm | Resource Key | Mục đích sử dụng |
| --- | --- | --- |
| **Nền & Khối** | `BgPrimary`, `BgSecondary` | Nền chính workspace và thanh Sidebar / Header |
| | `BgCard`, `BgCardHover`, `BgInput` | Nền Card, hiệu ứng hover và ô chọn tệp / input |
| **Viền** | `BorderSubtle` | Viền mặc định cho Card, phân cách khu vực |
| | `BorderActive`, `AccentCyan` | Viền nổi bật khi hover hoặc khi Card đang được chọn |
| **Chữ** | `TextPrimary`, `TextSecondary`, `TextMuted` | Tiêu đề chính, nhãn phụ, mô tả/gợi ý |
| **Màu nhấn (dùng tiết chế)** | `AccentPrimary`, `AccentPrimaryHover` | Chỉ dùng cho nút hành động chính (`PrimaryButton`) |
| | `AccentSuccess` | Trạng thái sẵn sàng (`✓`), đã nạp tệp (`📂 N tệp`) |
| | `AccentWarning`, `AccentDanger` | Cảnh báo, thiếu công cụ (`✕`), nút nguy hiểm (`DangerButton`) |

> **Nguyên tắc ít màu**: Trên 1 màn hình thông thường, tối đa chỉ nên có **1 nút `PrimaryButton`** (nút `▶ Chạy` chính). Các nút phụ trợ (`Xóa Tệp`, `Mở Thư Mục`, `Kiểm Tra Lại`, `Cấu Hình`) dùng `SecondaryButton`.

---

## 4. Text ngắn gọn trên UI

- **Tiêu đề Card / Tab**: Ngắn gọn 2–5 từ, kèm 1 icon đại diện (ví dụ: `📄 Chuyển Word ➔ PDF`, `🗜️ Nén Dung Lượng`).
- **Mô tả phụ (Subtitle)**: Tối đa **1 dòng ngắn**, nêu đúng định dạng hoặc thao tác chính (ví dụ: `.docx, .doc, .rtf, .odt ➔ .pdf • Nhấn hoặc kéo thả`), không viết thành đoạn văn.
- **Nhãn nút bấm**: 2–4 từ chỉ rõ hành động (`▶ Chạy`, `🗑️ Xóa Tệp`, `📂 Mở Thư Mục`, `🔄 Kiểm Tra Lại`).
- **Trạng thái & Thông báo**: Đi thẳng vào kết quả hoặc bước tiếp theo (`Hoàn tất! Thành công: 3 tệp | Thất bại: 0 tệp.`), tránh lặp lại từ ngữ dư thừa.

---

## 5. Quy chuẩn Controls (`UI/Styles/Controls.xaml`)

- **Điều hướng Sidebar**: `SidebarNavButton` trong `MainWindow.xaml` (`NavOptimizer`, `NavUtilities`, `NavFileProcessing`, `NavReview`).
- **Controls dùng chung (`UI/Controls/`)**: `StatusBanner`, `FileQueuePopup`.
- **Tab con trong Module**: `SubTabButton`.
- **Nút bấm**: `PrimaryButton` (hành động chính), `SecondaryButton` (thao tác phụ), `DangerButton` (xóa/dừng khẩn cấp), `IconToolButton` (nút icon nhỏ).
- **Nhập liệu & Tiến trình**: `FlatTextBox`, `FlatComboBox`, `FlatProgressBar`, `FlatDataGrid`.
- **Luồng bất đồng bộ**: Tác vụ chạy nền phải giữ UI phản hồi tốt, cập nhật control WPF trên UI thread (`Dispatcher` nếu cần) và hỗ trợ hủy qua `CancellationToken`.

---

## 6. Checklist nhanh khi thêm Card / Module mới

- [ ] Toàn bộ màu dùng `{DynamicResource ...}` từ `Colors.xaml`, đã kiểm tra cả Dark và Light mode.
- [ ] Card có setting phụ dùng `CardPickerZone` + cột phải; Card không có setting phụ dùng `Padding="0"` + `SingleCardButton`.
- [ ] Card hỗ trợ cả Click (`OpenFileDialog`) và Drag & Drop (`AllowDrop="True"`).
- [ ] Chỉ có 1 nút `PrimaryButton` làm hành động chính; các nút còn lại dùng `SecondaryButton`.
- [ ] Text trên Card, nút bấm và thanh trạng thái ngắn gọn, rõ ý, không dài dòng.
- [ ] Có thanh trạng thái + `FlatProgressBar` phản hồi tiến độ và ghi log qua `Logger`.
