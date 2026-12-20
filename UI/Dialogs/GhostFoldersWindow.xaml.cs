using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services.GhostFolders;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Dialogs;

public partial class GhostFoldersWindow : Window
{
    internal List<GhostFolderCandidate> Selected { get; } = [];

    internal GhostFoldersWindow(GhostScanResult result)
    {
        InitializeComponent();
        Summary.Text = $"{result.Candidates.Count} thư mục cần xem lại · {SystemCore.FormatBytes(result.TotalReclaimableBytes)}";
        foreach (var item in result.Candidates)
        {
            bool locked = item.Kind == GhostFolderKind.ReviewOnly;
            string kind = item.Kind == GhostFolderKind.EmptyFolder ? "Thư mục rỗng" :
                item.Kind == GhostFolderKind.OrphanApp ? "Nhật ký gỡ BlueStacks" : "Có thể là cache";
            var content = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            content.Children.Add(new TextBlock { Text = item.Path, TextWrapping = TextWrapping.Wrap });
            var detail = new TextBlock
            {
                Text = locked ? $"Chỉ xem · {item.Reason}" :
                    $"{kind}  ·  {SystemCore.FormatBytes(item.SizeBytes)}  ·  Sửa lần cuối {item.LastModifiedUtc.ToLocalTime():dd/MM/yyyy}",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0), FontSize = 11
            };
            detail.SetResourceReference(ForegroundProperty, "TextSecondary");
            content.Children.Add(detail);
            var row = new Border { Style = (Style)FindResource("CardPanel"), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12) };
            Rows.Children.Add(row);
            if (locked)
            {
                row.Child = content;
                continue;
            }
            var check = new CheckBox { Content = content, ToolTip = item.Reason, VerticalContentAlignment = VerticalAlignment.Center };
            row.Child = check;
            check.SetResourceReference(ForegroundProperty, "TextPrimary");
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true) Selected.Add(item);
                else Selected.Remove(item);
                RemoveButton.IsEnabled = Selected.Count > 0;
                Selection.Text = $"Đã chọn {Selected.Count} · {SystemCore.FormatBytes(Selected.Sum(x => x.SizeBytes))}";
            };
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Đưa toàn bộ {Selected.Count} thư mục đã chọn vào Thùng rác?\nQuick Clean sẽ làm trống Thùng rác. Nếu Windows đề nghị xóa vĩnh viễn, hãy chọn Hủy.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            DialogResult = true;
    }
}
