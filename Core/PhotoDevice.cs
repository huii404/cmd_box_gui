using Microsoft.ML.OnnxRuntime;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Vortice.DXGI;

namespace CMD_BOX_GUI.Core;

// DirectML permits only one Run at a time per session.
internal sealed class PhotoDevice : IDisposable
{
    internal record Adapter(int Index, string Name, long Driver, long Luid = 0, ulong DedicatedVram = 0);
    internal record Cost(int? Index, double Startup, double Tile);
    private record Profile(string Key, Cost[] Costs);
    private const string Model = "RealESRGAN/general.onnx";
    private readonly SemaphoreSlim gate = new(1);
    private readonly Func<Adapter[]> detect;
    private readonly string cache;
    private readonly Timer idle;
    private Profile? profile;
    private InferenceSession? session;
    private int? active;
    private long lastUse;

    internal PhotoDevice(Func<Adapter[]>? detect = null, string? cache = null)
    {
        this.detect = detect ?? Enumerate;
        this.cache = cache ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CMD_BOX_GUI", "photo-device.json");
        idle = new Timer(_ =>
        {
            if (!gate.Wait(0)) return;
            try
            {
                if (Environment.TickCount64 - lastUse >= 60000) Release();
            }
            finally { gate.Release(); }
        });
    }

    private static Adapter[] Enumerate()
    {
        var list = new List<Adapter>();
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; factory.EnumAdapters1(i, out var gpu).Success; i++)
        {
            using (gpu)
            {
                var desc = gpu.Description1;
                if ((desc.Flags & AdapterFlags.Software) != 0) continue;
                gpu.CheckInterfaceSupport(typeof(IDXGIDevice).GUID, out long driver);
                long luid = ((long)desc.Luid.HighPart << 32) | (uint)desc.Luid.LowPart;
                // Keep original DXGI EnumAdapters1 index (i) because AppendExecutionProvider_DML resolves device_id via EnumAdapters1.
                list.Add(new((int)i, desc.Description, driver, luid, (ulong)desc.DedicatedVideoMemory));
            }
        }
        return list.ToArray();
    }

    internal static Cost Choose(IEnumerable<Cost> costs, long tiles, int? warm, bool loaded)
        => costs.MinBy(c => c.Tile * tiles + (loaded && warm == c.Index ? 0 : c.Startup))!;

    internal byte[] Run(byte[] src, int w, int h, CancellationToken ct)
    {
        gate.Wait(ct);
        try
        {
            Adapter[] adapters;
            try { adapters = detect(); }
            catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException)
            {
                Logger.Warning($"[AI ảnh] Không đọc được DXGI, dùng CPU. {e.Message}");
                adapters = [];
            }
            string key = $"ort-dml-v2|{typeof(PhotoAI).Assembly.GetName().Version}|{Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")}|{Environment.ProcessorCount}|{JsonSerializer.Serialize(adapters)}";
            if (profile?.Key != key)
            {
                Release();
                profile = null;
                foreach (var gpu in adapters)
                    Logger.Info($"[AI ảnh] GPU #{gpu.Index} {gpu.Name} ({gpu.DedicatedVram >> 20} MiB VRAM), driver {gpu.Driver:X}");
                profile = adapters.Length == 0 ? new(key, [new(null, 0, 1)])
                    : Load(key, adapters) ?? Benchmark(key, adapters, ct);
            }
            long tiles = ((w + 127L) / 128) * ((h + 127L) / 128);
            while (true)
            {
                int? id = Choose(profile.Costs, tiles, active, session != null).Index;
                try
                {
                    return Process(id);
                }
                catch (Exception e) when (id.HasValue && ProviderError(e) && !ct.IsCancellationRequested)
                {
                    Release();
                    var remaining = profile.Costs.Where(c => c.Index != id).ToArray();
                    if (remaining.Length == 0) remaining = [new(null, 0, 1)];
                    profile = profile with { Costs = remaining };
                    int? next = Choose(profile.Costs, tiles, active, false).Index;
                    string fallbackTarget = next.HasValue ? $"GPU #{next}" : "CPU";
                    Logger.Warning($"[AI ảnh] GPU #{id} lỗi, chuyển sang {fallbackTarget}. {e.Message}");
                }
            }

            byte[] Process(int? index)
            {
                ct.ThrowIfCancellationRequested();
                if (session == null || index != active)
                {
                    Release();
                    session = PhotoAI.Open(Model, index);
                    active = index;
                }
                string name = index == null ? "CPU" : $"DirectML #{index} {adapters.First(a => a.Index == index).Name} · Cân bằng";
                Logger.Info($"[AI ảnh] Real-ESRGAN 2× · {name}");
                return PhotoAI.Upscale(src, w, h, ct, session, pacer: index.HasValue ? new PhotoGpuPacer() : null);
            }
        }
        finally
        {
            lastUse = Environment.TickCount64;
            idle.Change(61000, Timeout.Infinite);
            gate.Release();
        }
    }

    private static bool ProviderError(Exception e) =>
        e is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    private Profile Benchmark(string key, Adapter[] adapters, CancellationToken ct)
    {
        Logger.Info("[AI ảnh] Đang đo tốc độ CPU và GPU...");
        var costs = new List<Cost>();
        var sample = new byte[128 * 128 * 4];
        new Random(42).NextBytes(sample);
        byte[]? baseline = null;
        foreach (int? index in adapters.Select(a => (int?)a.Index).Prepend(null))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var watch = Stopwatch.StartNew();
                using var test = PhotoAI.Open(Model, index);
                var result = PhotoAI.Upscale(sample, 128, 128, ct, test);
                double first = watch.Elapsed.TotalMilliseconds;
                baseline ??= result;
                if (result.Where((v, i) => Math.Abs(v - baseline[i]) > 3).Any())
                {
                    Logger.Warning($"[AI ảnh] Bỏ GPU #{index} do sai lệch màu.");
                    continue;
                }
                watch.Restart();
                PhotoAI.Upscale(sample, 128, 128, ct, test);
                double tile = watch.Elapsed.TotalMilliseconds;
                costs.Add(new(index, Math.Max(0, first - tile), tile));
                Logger.Info($"[AI ảnh] {(index == null ? "CPU" : $"GPU #{index}")} {tile:F1} ms/vùng");
            }
            catch (Exception e) when (index.HasValue && ProviderError(e))
            {
                Logger.Warning($"[AI ảnh] Bỏ GPU #{index}. {e.Message}");
            }
        }
        ct.ThrowIfCancellationRequested();
        var resultProfile = new Profile(key, costs.ToArray());
        if (costs.Count > 0)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
                File.WriteAllText(cache, JsonSerializer.Serialize(resultProfile));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Logger.Warning($"[AI ảnh] Không lưu được kết quả đo. {e.Message}");
            }
        }
        return resultProfile;
    }

    private Profile? Load(string key, Adapter[] adapters)
    {
        try
        {
            if (!File.Exists(cache)) return null;
            var data = JsonSerializer.Deserialize<Profile>(File.ReadAllText(cache));
            var validGpuIndices = adapters.Select(a => a.Index).ToHashSet();
            if (data?.Key == key && data.Costs is { Length: > 0 } costs &&
                costs.All(c => c != null && c.Tile > 0 && c.Startup >= 0 && (!c.Index.HasValue || validGpuIndices.Contains(c.Index.Value))) &&
                costs.Any(c => !c.Index.HasValue) &&
                costs.Select(c => c.Index).Distinct().Count() == costs.Length)
                return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warning($"[AI ảnh] Đo lại thiết bị. {e.Message}");
        }
        return null;
    }

    private void Release()
    {
        session?.Dispose();
        session = null;
        active = null;
    }

    public void Dispose()
    {
        idle.Dispose();
        Release();
    }
}
