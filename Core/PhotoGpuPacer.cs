using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CMD_BOX_GUI.Core;

// One instance per DirectML image. No input contents are read or stored.
internal sealed class PhotoGpuPacer(Func<uint>? idleProvider = null)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Tick;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    private double pendingMs;
    private bool warned;

    internal uint IdleMilliseconds()
    {
        if (idleProvider != null) return idleProvider();
        var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        if (GetLastInputInfo(ref info))
            return unchecked((uint)Environment.TickCount - info.Tick);

        if (!warned)
        {
            warned = true;
            Logger.Warning("[AI ảnh] Không đọc được thời gian rảnh, dùng mức nghỉ trung bình.");
        }
        return 2000;
    }

    internal static double RestRatio(uint idleMs) => idleMs switch
    {
        < 1500 => 0.25,
        < 5000 => 0.10,
        _ => 0
    };

    internal void Yield(double runMs, uint idleMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        double ratio = RestRatio(idleMs);
        if (ratio == 0)
        {
            pendingMs = 0;
            return;
        }

        // Batch short waits on fast GPUs and charge Windows timer overshoot to the next tile.
        pendingMs += Math.Min(40, runMs * ratio);
        if (pendingMs < 8) return;
        long start = Stopwatch.GetTimestamp();
        if (ct.WaitHandle.WaitOne((int)pendingMs)) ct.ThrowIfCancellationRequested();
        pendingMs = Math.Max(-16, pendingMs - Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
}
