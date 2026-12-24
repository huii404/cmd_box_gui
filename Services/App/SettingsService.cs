using System;
using System.IO;
using System.Text.Json;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Models;

namespace CMD_BOX_GUI.Services
{
    public static class SettingsService
    {
        private static readonly string ConfigFilePath = Path.Combine(AppPaths.DataDirectory, "config.json");
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private static readonly object _lock = new();

        public static AppSettings Current { get; private set; } = new();

        static SettingsService()
        {
            LoadSettings();
        }

        public static void LoadSettings()
        {
            lock (_lock)
            {
                try
                {
                    string source = File.Exists(ConfigFilePath) ? ConfigFilePath : Path.Combine(AppContext.BaseDirectory, "config.json");
                    if (File.Exists(source))
                    {
                        string json = File.ReadAllText(source);
                        var settings = JsonSerializer.Deserialize<AppSettings>(json);
                        if (settings != null)
                        {
                            Current = settings;
                            if (source != ConfigFilePath) SaveSettings();
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warning($"Không thể đọc config.json, khôi phục cài đặt mặc định: {ex.Message}");
                }

                // Nếu không có file hoặc file bị lỗi, tự động reset về mặc định
                Current = new AppSettings();
                SaveSettings();
            }
        }

        public static void SaveSettings()
        {
            lock (_lock)
            {
                string tempPath = $"{ConfigFilePath}.{Guid.NewGuid():N}.tmp";
                DateTime previousSaveTime = Current.LastSavedTime;
                try
                {
                    Current.LastSavedTime = DateTime.Now;
                    Directory.CreateDirectory(Path.GetDirectoryName(ConfigFilePath)!);
                    string json = JsonSerializer.Serialize(Current, JsonOptions);
                    File.WriteAllText(tempPath, json);
                    File.Move(tempPath, ConfigFilePath, overwrite: true);
                }
                catch (Exception ex)
                {
                    Current.LastSavedTime = previousSaveTime;
                    Logger.Error($"Lỗi khi ghi tệp config.json: {ex.Message}");
                }
                finally
                {
                    try { File.Delete(tempPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static void UpdateTheme(bool isDark)
        {
            lock (_lock)
            {
                Current.IsDarkMode = isDark;
                Current.SkinId = isDark ? "dark" : "light";
                SaveSettings();
            }
        }

        public static void UpdateSkin(string skinId, bool isDark)
        {
            lock (_lock)
            {
                Current.SkinId = skinId;
                Current.IsDarkMode = isDark;
                SaveSettings();
            }
        }

        public static void UpdateTerminalFontSize(double size)
        {
            lock (_lock)
            {
                Current.TerminalFontSize = Math.Clamp(size, 10, 20);
                SaveSettings();
            }
        }

        public static void UpdateHotkey(string actionId, string gesture)
        {
            lock (_lock)
            {
                Current.Hotkeys ??= CMD_BOX_GUI.Models.AppSettings.CreateDefaultHotkeys();
                Current.Hotkeys[actionId] = gesture;
                SaveSettings();
            }
        }

        public static void ResetHotkeys()
        {
            lock (_lock)
            {
                Current.Hotkeys = CMD_BOX_GUI.Models.AppSettings.CreateDefaultHotkeys();
                SaveSettings();
            }
        }
    }
}
