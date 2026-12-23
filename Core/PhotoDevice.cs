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
    internal record Cost(int? Index, double Startup, double Tile)
    {
        internal double Estimate(long tiles) => Startup + Tile * tiles;
    }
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
        this.cache = cache ?? Path.Combine(AppPaths.DataDirectory, "photo-device.json");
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
        => costs.MinBy(c => loaded && warm == c.Index ? c.Tile * tiles : c.Estimate(tiles))!;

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
            long tiles = ((w + 127L) / 128) * ((h + 127L) / 128);
            if (profile?.Key != key)
            {
                Release();
                profile = null;
                foreach (var gpu in adapters)
                    Logger.Info($"[AI ảnh] GPU #{gpu.Index} {gpu.Name} ({gpu.DedicatedVram >> 20} MiB VRAM), driver {gpu.Driver:X}");
                profile = adapters.Length == 0 ? new(key, [new(null, 0, 1)])
                    : Load(key, adapters) ?? Benchmark(key, adapters, tiles, ct);
            }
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

    private Profile Benchmark(string key, Adapter[] adapters, long tiles, CancellationToken ct)
    {
        Logger.Info("[AI ảnh] Đo song song CPU và GPU...");
        var sample = new byte[128 * 128 * 4];
        new Random(42).NextBytes(sample);
        int?[] devices = [null, .. adapters.Select(a => (int?)a.Index)];
        var costs = Measure(devices, sample, tiles, ct, parallel: true);
        if (costs.Length > 1 && costs[0].Estimate(tiles) > 0.8 * costs[1].Estimate(tiles))
        {
            ct.ThrowIfCancellationRequested();
            Logger.Info("[AI ảnh] Chênh lệch dưới 20%, đo lại tuần tự.");
            Release();
            costs = Measure(costs.Select(c => c.Index).Order().ToArray(), sample, tiles, ct, parallel: false);
        }

        ct.ThrowIfCancellationRequested();
        var result = new Profile(key, costs);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            File.WriteAllText(cache, JsonSerializer.Serialize(result));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Logger.Warning($"[AI ảnh] Không lưu được kết quả đo. {e.Message}");
        }
        return result;
    }

    private Cost[] Measure(int?[] indices, byte[] sample, long tiles, CancellationToken ct, bool parallel)
    {
        // CPU is always first and supplies the reference image.
        var sessions = new InferenceSession?[indices.Length];
        var outputs = new byte[indices.Length][];
        var timings = new Cost?[indices.Length];
        try
        {
            if (parallel)
                Parallel.For(0, indices.Length, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 2 }, RunTest);
            else
                for (int i = 0; i < indices.Length; i++) RunTest(i);

            ct.ThrowIfCancellationRequested();
            for (int i = 1; i < indices.Length; i++)
            {
                if (timings[i] == null) continue;
                if (outputs[i].Zip(outputs[0]).All(pair => Math.Abs(pair.First - pair.Second) <= 3)) continue;
                Logger.Warning($"[AI ảnh] Bỏ GPU #{indices[i]} do sai lệch màu.");
                timings[i] = null;
            }

            var ranked = timings.OfType<Cost>().OrderBy(c => c.Estimate(tiles)).ToArray();
            active = ranked[0].Index;
            int winner = Array.IndexOf(indices, active);
            session = sessions[winner];
            sessions[winner] = null;
            return ranked;
        }
        finally
        {
            foreach (var test in sessions) test?.Dispose();
        }

        void RunTest(int i)
        {
            ct.ThrowIfCancellationRequested();
            int? index = indices[i];
            try
            {
                var watch = Stopwatch.StartNew();
                var test = PhotoAI.Open(Model, index);
                sessions[i] = test;
                outputs[i] = PhotoAI.Upscale(sample, 128, 128, ct, test);
                double first = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                PhotoAI.Upscale(sample, 128, 128, ct, test);
                double tile = watch.Elapsed.TotalMilliseconds;
                timings[i] = new(index, Math.Max(0, first - tile), tile);
                Logger.Info($"[AI ảnh] {(index == null ? "CPU" : $"GPU #{index}")} {tile:F1} ms/vùng");
            }
            catch (Exception e) when (index.HasValue && ProviderError(e) && !ct.IsCancellationRequested)
            {
                Logger.Warning($"[AI ảnh] Bỏ GPU #{index}. {e.Message}");
            }
        }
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
