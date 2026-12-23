using System.Runtime.InteropServices;
using Point = CMD_BOX_GUI.Core.NativeMethods.POINT;

namespace CMD_BOX_GUI.Core;

internal sealed class BackgroundTarget
{
    private readonly nint _window;
    private readonly uint _thread;
    private readonly uint _process;
    private readonly nint _position;
    private readonly bool _button;

    private BackgroundTarget(nint window, nint position = 0)
    {
        _window = window;
        _position = position;
        var name = new System.Text.StringBuilder(128);
        GetClassNameW(window, name, name.Capacity);
        _button = name.ToString().Equals("Button", StringComparison.OrdinalIgnoreCase);
        _thread = GetWindowThreadProcessId(window, out _process);
        if (_thread == 0 || _process == Environment.ProcessId || !IsWindowUnicode(window))
            throw new InvalidOperationException("Hãy chọn một cửa sổ khác hỗ trợ thao tác nền.");
    }

    internal static BackgroundTarget At(int x, int y)
    {
        var p = new Point { X = x, Y = y };
        var window = WindowFromPoint(p);
        if (window == 0 || !ScreenToClient(window, ref p) || !GetClientRect(window, out var rect)
            || p.X < 0 || p.Y < 0 || p.X >= rect.Right || p.Y >= rect.Bottom
            || p.X > short.MaxValue || p.Y > short.MaxValue)
            throw new InvalidOperationException("Chọn vị trí bên trong cửa sổ đích.");
        return new(window, (p.Y << 16) | p.X);
    }

    internal static BackgroundTarget Focused()
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (!GetGUIThreadInfo(0, ref info) || info.Focus == 0)
            throw new InvalidOperationException("Không tìm thấy ô nhập đang chọn.");
        return new(info.Focus);
    }

    private void Send(uint message, nuint value, nint data)
    {
        if (GetWindowThreadProcessId(_window, out uint pid) != _thread || pid != _process)
            throw new InvalidOperationException("Cửa sổ đích đã đóng hoặc thay đổi.");
        // Bound each call so an unresponsive window cannot block the worker indefinitely.
        const uint abortIfHungOrExited = 0x02 | 0x20;
        if (SendMessageTimeoutW(_window, message, value, data, abortIfHungOrExited, 350, out _) == 0)
            throw new InvalidOperationException("Cửa sổ đích không phản hồi hoặc chặn thao tác nền.");
    }

    internal void Click()
    {
        if (_button)
        {
            Send(0x00F5, 0, 0); // BM_CLICK for native buttons
            return;
        }
        Send(0x0201, 1, _position); // WM_LBUTTONDOWN
        Send(0x0202, 0, _position); // WM_LBUTTONUP
    }

    internal void Type(string text, CancellationToken token)
    {
        foreach (char ch in text)
        {
            token.ThrowIfCancellationRequested();
            Send(0x0102, ch, 1); // WM_CHAR, one UTF-16 code unit
        }
        token.ThrowIfCancellationRequested();
        Send(0x0100, NativeMethods.VK_RETURN, 0x001C0001);
        try { Send(0x0102, NativeMethods.VK_RETURN, 0x001C0001); }
        finally { Send(0x0101, NativeMethods.VK_RETURN, unchecked((int)0xC01C0001)); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, System.Text.StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowUnicode(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeoutW(nint window, uint message,
        nuint value, nint data, uint flags, uint timeout, out nuint result);
}
