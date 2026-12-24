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
            case Feature.Studio:
                SwitchToModule("Studio");
                view = _studioView;
                break;
            case Feature.Files:
                SwitchToModule("Files");
                view = _fileToolsView;
                if (feature.Target.StartsWith("Card_"))
                    _fileToolsView.SetActiveCard(feature.Target[5..]);
                break;
            case "Profile":
                SwitchToModule("Settings");
                _settingsView.SelectTab("profile");
                view = _settingsView.Profile;
                break;
            case "Cài đặt":
                SwitchToModule("Settings");
                _settingsView.SelectTab(feature.Target switch
                {
                    "Card_hotkeys" => "hotkeys",
                    "Card_ffmpeg" or "Card_document_engine" => "tools",
                    _ => "appearance"
                });
                view = _settingsView;
                break;
            case "Thanh trạng thái":
                view = this;
                break;
            case "Tiện ích":
                SwitchToModule("Utilities");
                view = _utilitiesView;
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
