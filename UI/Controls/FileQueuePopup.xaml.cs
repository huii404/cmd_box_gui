using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CMD_BOX_GUI.UI.Controls
{
    public partial class FileQueuePopup : UserControl
    {
        private sealed record FileQueueEntry(string FileName, string FullPath);

        private Action<string>? _onRemoveFile;
        private Action? _onClearAll;

        public FileQueuePopup()
        {
            InitializeComponent();
        }

        public void ShowFor(
            UIElement target,
            string cardTitle,
            IReadOnlyList<string> files,
            Action<string> onRemoveFile,
            Action onClearAll)
        {
            _onRemoveFile = onRemoveFile;
            _onClearAll = onClearAll;

            HostPopup.PlacementTarget = target;
            Refresh(cardTitle, files);
            HostPopup.IsOpen = true;
        }

        public void Refresh(string cardTitle, IReadOnlyList<string> files)
        {
            TxtTitle.Text = $"{cardTitle} ({files.Count} tệp)";
            bool isEmpty = files.Count == 0;
            TxtEmpty.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
            ScrollFiles.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
            BtnClearAll.IsEnabled = !isEmpty;

            ListFiles.ItemsSource = files
                .Select(p => new FileQueueEntry(Path.GetFileName(p), p))
                .ToList();
        }

        private void BtnRemoveItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement el && el.Tag is string fullPath)
            {
                _onRemoveFile?.Invoke(fullPath);
            }
        }

        private void BtnClearAll_Click(object sender, RoutedEventArgs e)
        {
            _onClearAll?.Invoke();
            HostPopup.IsOpen = false;
        }
    }
}
