using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services
{
    public sealed record HotkeyDefinition(
        string Id,
        string Label,
        string Description,
        string DefaultGesture,
        bool IsGlobal);

    public sealed class HotkeyService : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public static IReadOnlyList<HotkeyDefinition> Definitions { get; } =
        [
            new("toggle_autoclick", "Bật/Tắt Auto Click", "Hoạt động toàn cục kể cả khi thu nhỏ app", "F6", true),
            new("toggle_spamtext", "Bật/Tắt Gửi văn bản", "Hoạt động toàn cục kể cả khi thu nhỏ app", "F7", true),
            new("toggle_theme", "Đổi Sáng / Tối nhanh", "Dùng trong cửa sổ ứng dụng", "Ctrl+Shift+T", false),
            new("toggle_terminal", "Ẩn / Hiện Terminal", "Dùng trong cửa sổ ứng dụng", "Ctrl+J", false),
            new("toggle_sidebar", "Đóng / Mở thanh Modules", "Dùng trong cửa sổ ứng dụng", "Ctrl+B", false)
        ];

        private readonly Dictionary<int, string> _registeredIds = new();
        private HwndSource? _source;
        private IntPtr _hwnd;
        private Action<string>? _onTriggered;
        private int _nextId = 9000;

        public void Attach(Window window, Action<string> onTriggered)
        {
            _onTriggered = onTriggered;
            _hwnd = new WindowInteropHelper(window).Handle;
            _source = HwndSource.FromHwnd(_hwnd);
            _source?.AddHook(WndProc);
            ReloadGlobalHotkeys();
        }

        public void ReloadGlobalHotkeys()
        {
            UnregisterAll();
            if (_hwnd == IntPtr.Zero) return;

            var hotkeys = SettingsService.Current.Hotkeys ?? Models.AppSettings.CreateDefaultHotkeys();
            foreach (var def in Definitions)
            {
                if (!def.IsGlobal) continue;
                if (!hotkeys.TryGetValue(def.Id, out string? gesture) || string.IsNullOrWhiteSpace(gesture))
                    continue;

                if (!TryParseGesture(gesture, out var modifiers, out var key))
                    continue;

                uint mod = MOD_NOREPEAT;
                if (modifiers.HasFlag(ModifierKeys.Control)) mod |= MOD_CONTROL;
                if (modifiers.HasFlag(ModifierKeys.Alt)) mod |= MOD_ALT;
                if (modifiers.HasFlag(ModifierKeys.Shift)) mod |= MOD_SHIFT;

                uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                if (vk == 0) continue;

                int id = _nextId++;
                if (RegisterHotKey(_hwnd, id, mod, vk))
                {
                    _registeredIds[id] = def.Id;
                }
                else
                {
                    Logger.Warning($"[Phím tắt] Không đăng ký được '{gesture}' cho '{def.Label}' (có thể bị app khác chiếm).");
                }
            }
        }

        internal void UnregisterAll()
        {
            if (_hwnd != IntPtr.Zero)
            {
                foreach (int id in _registeredIds.Keys)
                    UnregisterHotKey(_hwnd, id);
            }
            _registeredIds.Clear();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && _registeredIds.TryGetValue(wParam.ToInt32(), out string? actionId))
            {
                _onTriggered?.Invoke(actionId);
                handled = true;
            }
            return IntPtr.Zero;
        }

        public static string FormatGesture(ModifierKeys modifiers, Key key)
        {
            if (key == Key.System) key = Key.None;
            if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
                return string.Empty;

            var parts = new List<string>(4);
            if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            parts.Add(key.ToString());
            return string.Join("+", parts);
        }

        public static bool TryParseGesture(string? gesture, out ModifierKeys modifiers, out Key key)
        {
            modifiers = ModifierKeys.None;
            key = Key.None;
            if (string.IsNullOrWhiteSpace(gesture)) return false;

            string[] tokens = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tokens.Length == 0) return false;

            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (i < tokens.Length - 1)
                {
                    if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || token.Equals("Control", StringComparison.OrdinalIgnoreCase))
                        modifiers |= ModifierKeys.Control;
                    else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                        modifiers |= ModifierKeys.Alt;
                    else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                        modifiers |= ModifierKeys.Shift;
                    else
                        return false;
                }
                else
                {
                    if (!Enum.TryParse(token, ignoreCase: true, out key) || key == Key.None)
                        return false;
                }
            }
            return key != Key.None;
        }

        public static bool Matches(KeyEventArgs e, string actionId)
        {
            var hotkeys = SettingsService.Current.Hotkeys;
            if (hotkeys == null || !hotkeys.TryGetValue(actionId, out string? gesture))
                return false;

            if (!TryParseGesture(gesture, out var mod, out var key))
                return false;

            Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
            return Keyboard.Modifiers == mod && actualKey == key;
        }

        public void Dispose()
        {
            UnregisterAll();
            _source?.RemoveHook(WndProc);
            _source = null;
        }
    }
}
