using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CMD_BOX_GUI.Core
{
    public static class SystemCore
    {
        public static bool IsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        internal static IEnumerable<string> ExpandAndFilterPaths(IEnumerable<string> paths, Func<string, bool> filter)
        {
            foreach (var p in paths)
            {
                if (File.Exists(p) && filter(p))
                {
                    yield return p;
                }
                else if (Directory.Exists(p))
                {
                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(p, "*.*", SearchOption.TopDirectoryOnly);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    foreach (var f in files)
                    {
                        if (filter(f)) yield return f;
                    }
                }
            }
        }


        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int order = 0;
            double size = bytes;
            while (size >= 1024 && order < suffixes.Length - 1)
            {
                order++;
                size /= 1024;
            }
            return $"{size:0.##} {suffixes[order]}";
        }

        public static string RemoveDiacritics(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            foreach (char c in value.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
            }
            return sb.ToString();
        }

        public static void SimulateLeftClick(int x, int y)
        {
            if (!NativeMethods.SetCursorPos(x, y))
                throw new InvalidOperationException("Không đặt được vị trí chuột.");
            var inputs = new NativeMethods.INPUT[]
            {
                new() { type = NativeMethods.INPUT_MOUSE, mi = new() { dwFlags = NativeMethods.MOUSEEVENTF_LEFTDOWN } },
                new() { type = NativeMethods.INPUT_MOUSE, mi = new() { dwFlags = NativeMethods.MOUSEEVENTF_LEFTUP } }
            };
            Send(inputs);
        }

        public static void SimulateCtrlV()
        {
            var inputs = new NativeMethods.INPUT[]
            {
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_CONTROL, dwFlags = NativeMethods.KEYEVENTF_KEYDOWN } },
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_V, dwFlags = NativeMethods.KEYEVENTF_KEYDOWN } },
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_V, dwFlags = NativeMethods.KEYEVENTF_KEYUP } },
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_CONTROL, dwFlags = NativeMethods.KEYEVENTF_KEYUP } }
            };
            Send(inputs);
        }

        public static void SimulateEnter()
        {
            var inputs = new NativeMethods.INPUT[]
            {
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_RETURN, dwFlags = NativeMethods.KEYEVENTF_KEYDOWN } },
                new() { type = NativeMethods.INPUT_KEYBOARD, ki = new() { wVk = NativeMethods.VK_RETURN, dwFlags = NativeMethods.KEYEVENTF_KEYUP } }
            };
            Send(inputs);
        }

        private static void Send(NativeMethods.INPUT[] inputs)
        {
            uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
            if (sent != inputs.Length)
                throw new InvalidOperationException($"Windows chỉ nhận {sent}/{inputs.Length} thao tác nhập.");
        }
    }
}
