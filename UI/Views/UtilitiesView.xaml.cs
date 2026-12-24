using System.Windows;
using System.Windows.Controls;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;

namespace CMD_BOX_GUI.UI.Views;

public partial class UtilitiesView : UserControl
{
    private readonly UtilityService _utility = new();
    private CancellationTokenSource? _click, _text;

    public UtilitiesView()
    {
        InitializeComponent();
        UpdateHints();
    }

    private void ModeChanged(object sender, RoutedEventArgs e) => UpdateHints();

    private void UpdateHints()
    {
        bool background = BackgroundMode.IsChecked == true;
        ModeHint.Text = background
            ? "Dùng chuột và bàn phím độc lập. Thử 1 lần trước vì một số ứng dụng bỏ qua thao tác nền."
            : "Chế độ trực tiếp dùng chuột thật và clipboard. Giữ nguyên cửa sổ nhập khi gửi.";
        TextHint.Text = $"Bấm bắt đầu rồi chọn ô nhập trong {(background ? 3 : 2)} giây. Tự nhấn Enter sau mỗi lượt.";
    }

    private void ClearPosition(object sender, RoutedEventArgs e)
    {
        TxtClickX.Clear();
        TxtClickY.Clear();
    }

    private void RunClick(object sender, RoutedEventArgs e) => Run(true);
    private void RunText(object sender, RoutedEventArgs e) => Run(false);
    internal void ToggleAutoClick() => Run(true);
    internal void ToggleSpamText() => Run(false);

    private async void Run(bool click)
    {
        var active = click ? _click : _text;
        if (active != null)
        {
            active.Cancel();
            if (click) _utility.StopAutoClick();
            else _utility.StopSpamText();
            Logger.Warning(click ? "Đã yêu cầu dừng nhấp." : "Đã yêu cầu dừng gửi.");
            return;
        }

        bool background = BackgroundMode.IsChecked == true;
        bool byLine = !click && BtnAutoPasteLines.IsChecked == true;
        var button = click ? BtnStartAutoClick : BtnStartSpam;
        var settings = click ? (Panel)ClickSettings : TextSettings;
        var hint = click ? ClickHint : TextHint;
        var content = TxtSpamContent.Text;
        string[] lines = byLine ? content.Split(["\r\n", "\r", "\n"], StringSplitOptions.RemoveEmptyEntries) : [content];
        int count = lines.Length;
        if (!click && string.IsNullOrWhiteSpace(content))
        {
            TxtSpamContent.Focus();
            Logger.Warning("Nhập nội dung trước khi gửi.");
            return;
        }
        if ((!byLine && !int.TryParse((click ? TxtClickCount : TxtSpamCount).Text, out count)) || count <= 0 ||
            !int.TryParse((click ? TxtClickDelay : TxtSpamDelay).Text, out int delay) || delay < 0)
        {
            Logger.Warning("Số lần phải lớn hơn 0 và khoảng cách phải từ 0 ms.");
            return;
        }

        using var operation = new CancellationTokenSource();
        if (click) _click = operation;
        else _text = operation;
        var label = button.Content;
        var originalHint = hint.Text;
        settings.IsEnabled = BackgroundMode.IsEnabled = false;
        button.Content = "Dừng";
        button.SetResourceReference(StyleProperty, "DangerButton");
        try
        {
            int x = 0, y = 0;
            bool pick = click && string.IsNullOrWhiteSpace(TxtClickX.Text) && string.IsNullOrWhiteSpace(TxtClickY.Text);
            if (pick || (!click && background))
            {
                for (int i = 3; i > 0; i--)
                {
                    hint.Text = click ? $"Trỏ chuột vào vị trí cần nhấp · {i} giây" : $"Chọn ô nhập ở cửa sổ đích · {i} giây";
                    await Task.Delay(1000, operation.Token);
                }
                operation.Token.ThrowIfCancellationRequested();
            }
            if (pick)
            {
                if (!NativeMethods.GetCursorPos(out var p)) throw new InvalidOperationException("Không đọc được tọa độ.");
                (x, y) = (p.X, p.Y);
            }
            else if (click && (!int.TryParse(TxtClickX.Text, out x) || !int.TryParse(TxtClickY.Text, out y)))
                throw new InvalidOperationException("Nhập đủ X và Y hoặc để trống cả hai.");

            BackgroundTarget? target = !background ? null : click ? BackgroundTarget.At(x, y) : BackgroundTarget.Focused();
            hint.Text = click ? $"Đang nhấp tại ({x}, {y}) · {count} lần"
                : background ? $"Đang gửi nền · {count} lượt" : "Chọn ô nhập trong 2 giây và giữ nguyên cửa sổ.";
            TelemetryDbService.RecordUsage(click ? "util_autoclick" : byLine ? "util_auto_paste" : "util_spam_text",
                click ? "Nhấp tự động" : byLine ? "Dán từng dòng" : "Gửi lặp văn bản", "Tiện Ích", $"{count} lượt");
            if (target != null) await _utility.RunBackgroundAsync(target, click ? null : lines, count, delay);
            else if (click) await _utility.StartAutoClickAsync(x, y, count, delay);
            else if (byLine) await _utility.AutoPasteMultiLinesAsync(content, delay);
            else await _utility.SpamTextAsync(content, count, delay);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception error) { Logger.Error($"[Tự động] {error.Message}"); }
        finally
        {
            if (click) _click = null;
            else _text = null;
            BackgroundMode.IsEnabled = _click == null && _text == null;
            settings.IsEnabled = true;
            button.Content = label;
            button.SetResourceReference(StyleProperty, click ? "PrimaryButton" : "SecondaryButton");
            hint.Text = originalHint;
        }
    }
}
