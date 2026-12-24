using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Models;
using CMD_BOX_GUI.Services;
using Microsoft.Win32;

namespace CMD_BOX_GUI.UI.Views
{
    public partial class SettingsView : UserControl
    {
        private sealed class SkinOption : INotifyPropertyChanged
        {
            public required ThemeSkin Skin { get; init; }
            public string Id => Skin.Id;
            public string Name => Skin.Name;
            public string Description => Skin.Description;
            public Brush PreviewBgBrush => Skin.PreviewBgBrush;
            public Brush PreviewCardBrush => Skin.PreviewCardBrush;
            public Brush PreviewAccentBrush => Skin.PreviewAccentBrush;

            private bool _isSelected;
            public bool IsSelected
            {
                get => _isSelected;
                set
                {
                    if (_isSelected == value) return;
                    _isSelected = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BorderBrush));
                    OnPropertyChanged(nameof(BorderThickness));
                }
            }

            public Brush BorderBrush => IsSelected
                ? Application.Current.Resources["AccentCyan"] as Brush ?? Brushes.DeepSkyBlue
                : Application.Current.Resources["BorderSubtle"] as Brush ?? Brushes.Gray;

            public Thickness BorderThickness => new(IsSelected ? 2 : 1);

            public void NotifyPaletteChanged() => OnPropertyChanged(nameof(BorderBrush));

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged([CallerMemberName] string? name = null)
                => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private sealed class HotkeyRow : INotifyPropertyChanged
        {
            public required HotkeyDefinition Definition { get; init; }
            public string Id => Definition.Id;
            public string Label => Definition.Label;
            public string Description => Definition.Description;

            private string _gesture = string.Empty;
            public string Gesture
            {
                get => _gesture;
                set
                {
                    _gesture = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DisplayGesture));
                }
            }

            private bool _isRecording;
            public bool IsRecording
            {
                get => _isRecording;
                set
                {
                    _isRecording = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DisplayGesture));
                }
            }

            public string DisplayGesture => IsRecording
                ? "Nhấn phím..."
                : string.IsNullOrWhiteSpace(Gesture) ? "(Chưa gán)" : Gesture;

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged([CallerMemberName] string? name = null)
                => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private readonly ObservableCollection<SkinOption> _skins = new();
        private readonly ObservableCollection<HotkeyRow> _hotkeys = new();
        private readonly Func<MediaService> _getMediaService;
        private readonly Func<DocumentService> _getDocumentService;
        private HotkeyRow? _recordingRow;
        private bool _initializing = true;
        private int _ffmpegVersion;
        private int _docVersion;
        internal bool IsRecordingHotkey => _recordingRow != null;
        internal event Action? RecordingStarted;
        internal ProfileView Profile => field ??= new();

        public event Action? HotkeysChanged;
        public event Action<double>? TerminalFontSizeChanged;

        internal SettingsView(
            Func<MediaService> getMediaService,
            Func<DocumentService> getDocumentService)
        {
            InitializeComponent();
            _getMediaService = getMediaService;
            _getDocumentService = getDocumentService;

            foreach (var skin in ThemeService.Skins)
            {
                _skins.Add(new SkinOption
                {
                    Skin = skin,
                    IsSelected = skin.Id.Equals(ThemeService.CurrentSkinId, StringComparison.OrdinalIgnoreCase)
                });
            }
            SkinList.ItemsSource = _skins;

            HotkeyList.ItemsSource = _hotkeys;
            LoadHotkeys();

            double fontSize = Math.Clamp(SettingsService.Current.TerminalFontSize, 10, 20);
            SliderTerminalFont.Value = fontSize;
            TxtTerminalFontSize.Text = $"{fontSize:0} px";
            UpdateActiveSkinText();

            Loaded += (_, _) =>
            {
                ThemeService.SkinChanged += OnExternalSkinChanged;
                OnExternalSkinChanged(ThemeService.CurrentSkin);
                SyncTabs();
            };
            Unloaded += (_, _) =>
            {
                ThemeService.SkinChanged -= OnExternalSkinChanged;
                StopRecording();
                _ffmpegVersion++;
                _docVersion++;
            };
            _initializing = false;
        }

        internal void SelectTab(string tabId)
        {
            switch (tabId)
            {
                case "appearance":
                    TabAppearance.IsChecked = true;
                    break;
                case "hotkeys":
                    TabHotkeys.IsChecked = true;
                    break;
                case "tools":
                    TabTools.IsChecked = true;
                    break;
                default:
                    TabProfile.IsChecked = true;
                    break;
            }
            SyncTabs();
        }

        private void Tab_Click(object sender, RoutedEventArgs e) => SyncTabs();

        private void SyncTabs()
        {
            StopRecording();
            ProfileHost.Visibility = TabProfile.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelAppearance.Visibility = TabAppearance.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelHotkeys.Visibility = TabHotkeys.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelTools.Visibility = TabTools.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            if (!IsLoaded) return;
            ProfileHost.Content = TabProfile.IsChecked == true ? Profile : null;
            if (TabTools.IsChecked == true)
            {
                _ = RefreshFfmpegStatusAsync(false);
                _ = RefreshDocEngineStatusAsync(false);
            }
        }

        // ================= GIAO DIỆN & SKIN =================

        private void OnExternalSkinChanged(ThemeSkin skin)
        {
            Dispatcher.InvokeAsync(() =>
            {
                foreach (var option in _skins)
                {
                    option.IsSelected = option.Id.Equals(skin.Id, StringComparison.OrdinalIgnoreCase);
                    option.NotifyPaletteChanged();
                }
                UpdateActiveSkinText();
            });
        }

        private void UpdateActiveSkinText()
            => TxtActiveSkin.Text = $"Đang dùng: {ThemeService.CurrentSkin.Name}";

        private void SkinCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string skinId }) return;
            ThemeService.ApplySkin(skinId, saveSetting: true);
            Logger.Info($"[Cài đặt] Đã chuyển Skin sang: {ThemeService.CurrentSkin.Name}");
        }

        private void SliderTerminalFont_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            double size = Math.Round(e.NewValue);
            if (TxtTerminalFontSize != null)
                TxtTerminalFontSize.Text = $"{size:0} px";
            if (_initializing) return;

            SettingsService.UpdateTerminalFontSize(size);
            TerminalFontSizeChanged?.Invoke(size);
        }

        // ================= PHÍM TẮT =================

        private void LoadHotkeys()
        {
            _hotkeys.Clear();
            var map = SettingsService.Current.Hotkeys ?? AppSettings.CreateDefaultHotkeys();
            foreach (var def in HotkeyService.Definitions)
            {
                string gesture = map.TryGetValue(def.Id, out var saved) ? saved : def.DefaultGesture;
                _hotkeys.Add(new HotkeyRow { Definition = def, Gesture = gesture });
            }
        }

        private void HotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string id } btn) return;
            var row = _hotkeys.FirstOrDefault(r => r.Id == id);
            if (row == null) return;

            StopRecording();
            _recordingRow = row;
            row.IsRecording = true;
            btn.Focus();
            RecordingStarted?.Invoke();
        }

        private void HotkeyButton_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_recordingRow == null) return;
            if (sender is not Button { Tag: string id } || id != _recordingRow.Id) return;

            e.Handled = true;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Escape)
            {
                StopRecording();
                return;
            }

            if (key == Key.Back || key == Key.Delete)
            {
                _recordingRow.Gesture = string.Empty;
                SettingsService.UpdateHotkey(_recordingRow.Id, string.Empty);
                Logger.Info($"[Phím tắt] Đã xóa phím tắt của '{_recordingRow.Label}'.");
                StopRecording();
                return;
            }

            string gesture = HotkeyService.FormatGesture(Keyboard.Modifiers, key);
            if (string.IsNullOrEmpty(gesture)) return;

            var conflict = _hotkeys.FirstOrDefault(r =>
                r.Id != _recordingRow.Id &&
                string.Equals(r.Gesture, gesture, StringComparison.OrdinalIgnoreCase));

            if (conflict != null)
            {
                Logger.Warning($"[Phím tắt] '{gesture}' đang dùng cho '{conflict.Label}'. Hãy chọn tổ hợp khác.");
                return;
            }

            _recordingRow.Gesture = gesture;
            SettingsService.UpdateHotkey(_recordingRow.Id, gesture);
            Logger.Success($"[Phím tắt] '{_recordingRow.Label}' → {gesture}");
            StopRecording();
        }

        private void HotkeyButton_LostFocus(object sender, RoutedEventArgs e) => StopRecording();

        private void StopRecording()
        {
            if (_recordingRow != null)
            {
                _recordingRow.IsRecording = false;
                _recordingRow = null;
                HotkeysChanged?.Invoke();
            }
        }

        private void BtnResetHotkeys_Click(object sender, RoutedEventArgs e)
        {
            StopRecording();
            SettingsService.ResetHotkeys();
            LoadHotkeys();
            HotkeysChanged?.Invoke();
            Logger.Info("[Phím tắt] Đã đặt lại về mặc định.");
        }

        // ================= CÔNG CỤ (FFmpeg / Word / LibreOffice) & DỮ LIỆU =================

        private async void BtnRefreshFfmpeg_Click(object sender, RoutedEventArgs e)
            => await RefreshFfmpegStatusAsync(true);

        private async void BtnBrowseFfmpeg_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp ffmpeg.exe",
                Filter = "FFmpeg Executable (ffmpeg.exe)|ffmpeg.exe|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog(Window.GetWindow(this)) == true && File.Exists(dlg.FileName))
            {
                _getMediaService().SetManualFfmpegPath(dlg.FileName);
                await RefreshFfmpegStatusAsync(true);
            }
        }

        private async Task RefreshFfmpegStatusAsync(bool force)
        {
            int version = ++_ffmpegVersion;
            try
            {
                var status = await _getMediaService().GetFFmpegStatusAsync(force);
                if (version != _ffmpegVersion) return;
                TxtFfmpegPathInfo.Text = status.isAvailable
                    ? $"Sẵn sàng ✓ ({status.path})"
                    : "Chưa tìm thấy ffmpeg.exe trong PATH hoặc thư mục ứng dụng.";
            }
            catch (Exception ex)
            {
                Logger.Error($"[Settings] Ffmpeg: {ex.Message}");
                if (version != _ffmpegVersion) return;
                TxtFfmpegPathInfo.Text = "Không kiểm tra được. Hãy thử lại.";
            }
        }

        private async void BtnRefreshDocEngine_Click(object sender, RoutedEventArgs e)
            => await RefreshDocEngineStatusAsync(true);

        private async void BtnBrowseLibreOffice_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp soffice.exe (LibreOffice)",
                Filter = "LibreOffice (soffice.exe)|soffice.exe|All Files (*.*)|*.*"
            };

            if (dlg.ShowDialog(Window.GetWindow(this)) == true && File.Exists(dlg.FileName))
            {
                _getDocumentService().SetManualLibreOfficePath(dlg.FileName);
                await RefreshDocEngineStatusAsync(true);
            }
        }

        private async Task RefreshDocEngineStatusAsync(bool force)
        {
            int version = ++_docVersion;
            try
            {
                var status = await _getDocumentService().GetEngineStatusAsync(force);
                if (version != _docVersion) return;
                TxtWordEngineInfo.Text = status.IsWordAvailable
                    ? "Microsoft Word (COM): Sẵn sàng ✓"
                    : "Microsoft Word (COM): Chưa cài đặt";
                TxtLibreOfficePathInfo.Text = status.IsLibreOfficeAvailable
                    ? $"LibreOffice (soffice.exe): Sẵn sàng ✓ ({status.LibreOfficePath})"
                    : "LibreOffice (soffice.exe): Không tìm thấy trong PATH hoặc Program Files.";
            }
            catch (Exception ex)
            {
                Logger.Error($"[Settings] DocEngine: {ex.Message}");
                if (version != _docVersion) return;
                TxtWordEngineInfo.Text = "Không kiểm tra được. Hãy thử lại.";
                TxtLibreOfficePathInfo.Text = string.Empty;
            }
        }

        private void BtnOpenDataDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDirectory, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Warning($"[Cài đặt] Không mở được thư mục dữ liệu: {ex.Message}");
            }
        }

        private void BtnCleanMediaTemp_Click(object sender, RoutedEventArgs e)
        {
            int removed = 0;
            try
            {
                string tempRoot = Path.GetTempPath();
                foreach (var dir in Directory.EnumerateDirectories(tempRoot, "cmd_box_media_*"))
                {
                    try
                    {
                        Directory.Delete(dir, recursive: true);
                        removed++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Logger.Warning($"[Cài đặt] Bỏ qua thư mục tạm đang dùng '{dir}': {ex.Message}");
                    }
                }
                Logger.Success($"[Cài đặt] Đã dọn {removed} thư mục tạm Media.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[Cài đặt] Lỗi dọn tệp tạm: {ex.Message}");
            }
        }
    }
}
