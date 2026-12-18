using CMD_BOX_GUI.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace CMD_BOX_GUI;

public partial class MainWindow
{
    private void SearchFocused(object sender, KeyboardFocusChangedEventArgs e) => ShowMatches();
    private void SearchClicked(object sender, MouseButtonEventArgs e)
    {
        if (FeatureQuery.IsKeyboardFocused && !SearchPopup.IsOpen) ShowMatches();
    }

    private void SearchBlurred(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!Matches.IsKeyboardFocusWithin) SearchPopup.IsOpen = false;
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = FeatureQuery.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (FeatureQuery.IsKeyboardFocused) ShowMatches();
    }

    private void ShowMatches()
    {
        var items = Feature.Find(FeatureQuery.Text);
        Matches.ItemsSource = items;
        EmptySearch.Visibility = items.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchPopup.IsOpen = true;
        if (items.Length == 0) return;
        Matches.SelectedIndex = 0;
        Matches.ScrollIntoView(items[0]);
    }

    private bool HandleSearchKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.K)
        {
            FeatureQuery.Focus();
            FeatureQuery.SelectAll();
            if (!SearchPopup.IsOpen) ShowMatches();
            return true;
        }
        if (!FeatureQuery.IsKeyboardFocused) return false;
        switch (e.Key)
        {
            case Key.Escape:
                CloseSearch();
                return true;
            case Key.Down:
            case Key.Up:
                if (!SearchPopup.IsOpen) ShowMatches();
                if (Matches.Items.Count == 0) return true;
                Matches.SelectedIndex = Math.Clamp(Matches.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Matches.Items.Count - 1);
                Matches.ScrollIntoView(Matches.SelectedItem);
                return true;
            case Key.Enter:
                if (SearchPopup.IsOpen && Matches.SelectedItem is Feature feature) NavigateTo(feature);
                return true;
            default:
                return false;
        }
    }

    private void ResultClicked(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Matches, e.OriginalSource as DependencyObject)
            is not ListBoxItem { DataContext: Feature feature }) return;
        e.Handled = true;
        NavigateTo(feature);
    }

    private void CloseSearch()
    {
        Keyboard.ClearFocus();
        FeatureQuery.Clear();
        SearchPopup.IsOpen = false;
    }

    private void NavigateTo(Feature feature)
    {
        CloseSearch();
        FrameworkElement view;
        switch (feature.Section)
        {
            case "Media":
            case "Xử lý file":
            case "Cấu hình":
                SwitchToModule("FileProcessing");
                if (feature.Section == "Cấu hình")
                {
                    _fileProcessingView.ProcessingTabs.SelectedItem = _fileProcessingView.SettingsTab;
                    view = _fileProcessingView;
                }
                else
                {
                    bool media = feature.Section == "Media";
                    _fileProcessingView.ProcessingTabs.SelectedItem = media ? _fileProcessingView.MediaTab : _fileProcessingView.FileToolsTab;
                    view = media ? _fileProcessingView.MediaTools : _fileProcessingView.DocumentTools;
                    if (feature.Target.StartsWith("Card_"))
                    {
                        if (media)
                            _fileProcessingView.MediaTools.SetActiveCard(feature.Target[5..]);
                        else
                            _fileProcessingView.DocumentTools.SetActiveCard(feature.Target[5..]);
                    }
                }
                break;
            case "Profile":
                SwitchToModule("Review");
                view = _reviewView;
                break;
            case "Tiện ích":
            case "Phần cứng":
                SwitchToModule("Utilities");
                view = _utilitiesView;
                SelectSection(feature.Section == "Tiện ích" ? _utilitiesView.TabUtilAuto : _utilitiesView.TabUtilHardware);
                break;
            default:
                SwitchToModule("Optimizer");
                view = _optimizerView;
                SelectSection(feature.Section == "Dọn rác" ? _optimizerView.TabOptGeneral : _optimizerView.TabOptServices);
                break;
        }

        Dispatcher.InvokeAsync(() =>
        {
            if (view.FindName(feature.Target) is not FrameworkElement target || !target.IsVisible) return;
            target.BringIntoView();
            target.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(
                0.45, 1, TimeSpan.FromMilliseconds(450)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        }, DispatcherPriority.Loaded);
    }

    private static void SelectSection(RadioButton tab)
    {
        tab.IsChecked = true;
        tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
