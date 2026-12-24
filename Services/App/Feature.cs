using System.Globalization;
using System.Text;

namespace CMD_BOX_GUI.Services;

internal sealed record Feature(string Title, string Section, string Target, string Aliases)
{
    private readonly string _title = Normalize(Title);
    internal const string Studio = "Studio ảnh & video";
    internal const string Files = "Xử lý file";
    private readonly string _terms = Normalize($"{Title} {Section} {Aliases}" + (Section == Studio ? " media" : ""));

    private static readonly Feature[] All =
    [
        new("Cắt video nhanh", Studio, "Card_trim_video", "trim clip chia doan"),
        new("Nối video", Studio, "Card_join_video", "ghep video merge mp4"),
        new("Nén dung lượng", Studio, "Card_compress_media", "giam size anh video compress"),
        new("Đổi định dạng", Studio, "Card_convert_media", "chuyen doi anh video heic jpg png mp4 convert"),
        new("Làm nét ảnh", Studio, "Card_enhance_media", "anh sharpen ai realesrgan"),
        new("Xóa metadata", Studio, "Card_strip_metadata", "exif gps vi tri anh video"),
        new("Tạo khung EXIF ảnh", Studio, "Card_exif_frame", "leica glass kinh phan quang"),
        new("Tách âm thanh", Studio, "Card_extract_audio", "video mp3 audio nhac"),
        new("Cắt ảnh từ video", Studio, "Card_extract_frame", "trich khung hinh frame"),
        new("Âm thanh video", Studio, "Card_video_audio", "tat am thanh mute tang giam am luong volume"),
        new("Tốc độ video", Studio, "Card_video_speed", "toc do cham nhanh slow motion timelapse speed"),
        new("Ghép khung ảnh", Studio, "Card_collage_images", "ghep anh nhieu khung luoi collage grid"),
        new("Word sang PDF", Files, "Card_word_to_pdf", "chuyen doc docx libreoffice"),
        new("PDF sang Word", Files, "Card_pdf_to_word", "chuyen pdf docx word libreoffice"),
        new("Đổi tên hàng loạt", Files, "Card_bulk_rename", "rename bulk doi ten file explorer fingerprint"),
        new("Quick Clean", "Dọn rác", "BtnCleanQuick", "don nhanh xoa rac temp dns thung rac"),
        new("Deep Clean PRO", "Dọn rác", "BtnCleanPro", "don sau windows cache"),
        new("Dọn Windows.old", "Dọn rác", "BtnCleanWindowsOld", "xoa ban cu"),
        new("Dọn Dev Cache", "Dọn rác", "BtnCleanDev", "npm pip nuget yarn"),
        new("Dọn cache trình duyệt", "Dọn rác", "BtnCleanBrowser", "chrome edge firefox browser"),
        new("Thư mục ma", "Dọn rác", "BtnGhostFolders", "ghost folder go ung dung"),
        new("Quét dung lượng", "Dọn rác", "BtnScanJunkSizes", "o dia"),
        new("Quản lý dịch vụ", "Hệ thống", "DgServices", "windows services"),
        new("Auto Clicker", "Tiện ích", "BtnStartAutoClick", "tu dong click chuot"),
        new("Spam Text", "Tiện ích", "TxtSpamContent", "go van ban"),
        new("Auto Paste", "Tiện ích", "BtnAutoPasteLines", "dan clipboard"),
        new("Báo cáo pin", "Thanh trạng thái", "BtnStatusBattery", "battery laptop"),
        new("Cập nhật ứng dụng", "Profile", "BtnCheck", "github update phien ban"),
        new("Thống kê sử dụng", "Profile", "TxtTotalUses", "ho so dung luong"),
        new("Nhật ký hoạt động", "Profile", "IcRecentLogs", "lich su log"),
        new("Skin giao diện", "Cài đặt", "Card_skins", "theme mau sac dark light dracula nord catppuccin matrix"),
        new("Phím tắt tùy chỉnh", "Cài đặt", "Card_hotkeys", "hotkey shortcut phim tat"),
        new("Cỡ chữ Terminal", "Cài đặt", "Card_app_behavior", "terminal font size"),
        new("Cấu hình FFmpeg", "Cài đặt", "Card_ffmpeg", "duong dan ffmpeg media"),
        new("Cấu hình Word & LibreOffice", "Cài đặt", "Card_document_engine", "soffice word libreoffice")
    ];

    internal static Feature[] Find(string query)
    {
        string text = Normalize(query).Trim();
        if (text.Length == 0) return [.. All];
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return All.Where(f => words.All(w => f._terms.Contains(w, StringComparison.Ordinal)))
            .OrderByDescending(f => f._title.StartsWith(text, StringComparison.Ordinal))
            .ThenByDescending(f => f._title.Contains(text, StringComparison.Ordinal)).ToArray();
    }

    private static string Normalize(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (char c in value.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(c == 'đ' ? 'd' : c);
        return result.ToString();
    }
}
