using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.IO;

namespace CMD_BOX_GUI.Core;

internal static class PhotoAI
{
    internal static InferenceSession Open(string model, int? adapter = null)
    {
        using var options = new SessionOptions
        {
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };
        var version = typeof(PhotoAI).Assembly.GetName().Version!.ToString(3);
        string path = Path.Combine(AppContext.BaseDirectory, "Models", $"v{version}", model);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Thiếu model AI. Hãy giải nén lại thư mục Models: {path}", path);
        if (adapter.HasValue)
        {
            options.EnableMemoryPattern = false;
            options.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
            options.AppendExecutionProvider_DML(adapter.Value);
        }
        return new InferenceSession(path, options);
    }

    public static byte[] Denoise(byte[] src, int width, int height, CancellationToken ct)
    {
        const int tile = 64, halo = 16, extent = tile + 2 * halo, stride = 8, area = extent * extent;
        ct.ThrowIfCancellationRequested();
        using var session = Open("NAFNet-SIDD-width32.onnx");
        var dst = GC.AllocateUninitializedArray<byte>(src.Length);
        using var input = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,
            TensorElementType.Float, [1, 3, extent, extent]);
        using var output = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,
            TensorElementType.Float, [1, 3, extent, extent]);
        using var options = new RunOptions();
        string[] names = ["rgb"];
        OrtValue[] inputs = [input], outputs = [output];
        var planes = input.GetTensorMutableDataAsSpan<float>();
        var rgb = output.GetTensorDataAsSpan<float>();
        var pixels = MemoryMarshal.Cast<byte, uint>(src);
        for (int top = 0; top < height; top += tile)
        for (int left = 0; left < width; left += tile)
        {
            ct.ThrowIfCancellationRequested();
            for (int y = 0; y < extent; y++)
            {
                int row = Math.Clamp(top + y - halo, 0, height - 1) * width;
                int x = 0;
                int origin = left - halo;
                if (Vector.IsHardwareAccelerated && origin >= 0)
                {
                    int end = Math.Min(extent, width - origin) - Vector<uint>.Count;
                    for (; x <= end; x += Vector<uint>.Count)
                    {
                        var bgra = new Vector<uint>(pixels.Slice(row + origin + x));
                        int pos = y * extent + x;
                        Normalize(bgra >> 16).CopyTo(planes[pos..]);
                        Normalize(bgra >> 8).CopyTo(planes[(area + pos)..]);
                        Normalize(bgra).CopyTo(planes[(2 * area + pos)..]);
                    }
                }
                for (; x < extent; x++)
                {
                    int i = 4 * (row + Math.Clamp(origin + x, 0, width - 1));
                    int pos = y * extent + x;
                    planes[pos] = src[i + 2] / 255f;
                    planes[area + pos] = src[i + 1] / 255f;
                    planes[2 * area + pos] = src[i] / 255f;
                }
            }
            session.Run(options, names, inputs, session.OutputNames, outputs);
            ct.ThrowIfCancellationRequested();
            int copyH = Math.Min(tile, height - top), copyW = Math.Min(tile, width - left);
            for (int y = 0; y < copyH; y++)
            for (int x = 0; x < copyW; x++)
            {
                int srcIndex = 4 * ((top + y) * width + left + x), dstIndex = srcIndex;
                int pos = (y + halo) * extent + (x + halo);
                // Preserve alpha and soften seams between independently processed tiles.
                float weight = 1;
                if (left > 0 && x < stride) weight = Math.Min(weight, (float)x / stride);
                if (top > 0 && y < stride) weight = Math.Min(weight, (float)y / stride);
                dst[dstIndex + 2] = Channel(float.Lerp(src[srcIndex + 2] / 255f, rgb[pos], weight));
                dst[dstIndex + 1] = Channel(float.Lerp(src[srcIndex + 1] / 255f, rgb[area + pos], weight));
                dst[dstIndex] = Channel(float.Lerp(src[srcIndex] / 255f, rgb[2 * area + pos], weight));
                dst[dstIndex + 3] = src[srcIndex + 3];
            }
        }
        return dst;

        static Vector<float> Normalize(Vector<uint> values) =>
            Vector.ConvertToSingle(values & new Vector<uint>(255)) / new Vector<float>(255f);
    }

    private static byte Channel(float value) => (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);

    private static readonly PhotoDevice Device = new();

    public static byte[] Upscale(byte[] src, int width, int height, CancellationToken ct)
        => Device.Run(src, width, height, ct);

    internal static byte[] Upscale(byte[] src, int width, int height, CancellationToken ct,
        InferenceSession session, int pad = 34, PhotoGpuPacer? pacer = null)
    {
        const int size = 196;
        if (pad < 0 || pad >= size / 2) throw new ArgumentOutOfRangeException(nameof(pad));
        int tile = size - 2 * pad;
        ct.ThrowIfCancellationRequested();
        // Every BGRA byte is written before returning, including partial edge tiles.
        var dst = GC.AllocateUninitializedArray<byte>(checked(src.Length * 4));
        const int area = size * size, outputArea = area * 4;
        using var input = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,
            TensorElementType.Float, [1, 3, size, size]);
        using var output = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,
            TensorElementType.Float, [1, 3, size * 2, size * 2]);
        using var options = new RunOptions();
        string[] names = ["rgb"];
        OrtValue[] inputs = [input], outputs = [output];
        var planes = input.GetTensorMutableDataAsSpan<float>();
        var rgb = output.GetTensorDataAsSpan<float>();
        for (int top = 0; top < height; top += tile)
        for (int left = 0; left < width; left += tile)
        {
            ct.ThrowIfCancellationRequested();
            var pixels = MemoryMarshal.Cast<byte, uint>(src);
            for (int y = 0; y < size; y++)
            {
                int row = Math.Clamp(top + y - pad, 0, height - 1) * width;
                int x = 0;
                int origin = left - pad;
                if (Vector.IsHardwareAccelerated && origin >= 0)
                {
                    int end = Math.Min(size, width - origin) - Vector<uint>.Count;
                    for (; x <= end; x += Vector<uint>.Count)
                    {
                        var bgra = new Vector<uint>(pixels.Slice(row + origin + x));
                        int pos = y * size + x;
                        Normalize(bgra >> 16).CopyTo(planes[pos..]);
                        Normalize(bgra >> 8).CopyTo(planes[(area + pos)..]);
                        Normalize(bgra).CopyTo(planes[(2 * area + pos)..]);
                    }
                }
                for (; x < size; x++)
                {
                    int i = 4 * (row + Math.Clamp(origin + x, 0, width - 1));
                    int pos = y * size + x;
                    planes[pos] = src[i+2] / 255f;
                    planes[area + pos] = src[i+1] / 255f;
                    planes[2 * area + pos] = src[i] / 255f;
                }
            }
            long started = pacer == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            session.Run(options, names, inputs, session.OutputNames, outputs);
            ct.ThrowIfCancellationRequested();
            double runMs = pacer == null ? 0 : System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            int copyWidth = 2 * Math.Min(tile, width - left);
            var target = MemoryMarshal.Cast<byte, uint>(dst.AsSpan());
            for (int y = 0; y < 2 * Math.Min(tile, height-top); y++)
            {
                int row = (2*top+y) * 2*width + 2*left;
                int source = (top+y/2)*width + left;
                int offset = (y + 2 * pad) * (2 * size) + 2 * pad;
                int x = 0;
                // Duplicate each source alpha for the two horizontal output pixels.
                if (Vector.IsHardwareAccelerated)
                {
                    for (; x <= copyWidth - Vector<uint>.Count; x += Vector<uint>.Count)
                    {
                        int pos = offset + x;
                        var b = Pack(rgb[(2 * outputArea + pos)..]);
                        var g = Pack(rgb[(outputArea + pos)..]);
                        var r = Pack(rgb[pos..]);
                        (b | (g << 8) | (r << 16)).CopyTo(target[(row + x)..]);
                        for (int j = 0; j < Vector<uint>.Count; j += 2)
                        {
                            byte alpha = src[4*(source+(x+j)/2)+3];
                            dst[4*(row+x+j)+3] = alpha;
                            dst[4*(row+x+j)+7] = alpha;
                        }
                    }
                }
                for (; x < copyWidth; x++)
                {
                    int i = 4 * (row + x), pos = offset + x;
                    dst[i+2] = Channel(rgb[pos]);
                    dst[i+1] = Channel(rgb[outputArea + pos]);
                    dst[i] = Channel(rgb[2 * outputArea + pos]);
                    dst[i+3] = src[4*(source+x/2)+3];
                }
            }
            if (pacer != null && (left + tile < width || top + tile < height))
                pacer.Yield(runMs, pacer.IdleMilliseconds(), ct);
        }

        static Vector<float> Normalize(Vector<uint> values) =>
            Vector.ConvertToSingle(values & new Vector<uint>(255)) / new Vector<float>(255f);

        static Vector<uint> Pack(ReadOnlySpan<float> values) =>
            Vector.ConvertToUInt32(Vector.Round(Vector.Clamp(new Vector<float>(values) * 255f,
                Vector<float>.Zero, new Vector<float>(255f))));
        return dst;
    }

    public static void Color(byte[] pixels, int width, int height, int strength, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var session = Open("AdaptiveLUT/srgb.onnx");
        var input = new DenseTensor<float>(new[] { 1, 3, 256, 256 });
        for (int y = 0; y < 256; y++)
        for (int x = 0; x < 256; x++)
        {
            float u = Math.Max(0, (x+.5f)*width/256-.5f), v = Math.Max(0, (y+.5f)*height/256-.5f);
            int i = ((int)v*width+(int)u)*4;
            int dx = (int)u+1 < width ? 4 : 0, dy = (int)v+1 < height ? width*4 : 0;
            for (int c = 0; c < 3; c++)
            {
                int j = i+2-c;
                input[0,c,y,x] = float.Lerp(
                    float.Lerp(pixels[j], pixels[j+dx], u-(int)u),
                    float.Lerp(pixels[j+dy], pixels[j+dy+dx], u-(int)u), v-(int)v) / 255f;
            }
        }
        using var output = session.Run(new[] { NamedOnnxValue.CreateFromTensor("rgb", input) });
        var lut = output.First().AsTensor<float>().ToArray();
        float amount = Math.Clamp(strength, 0, 100) / 100f;
        // LUT layout is [channel, blue, green, red]. Keep upper edge inside the last cell.
        const float step = 32f / (255 * 1.0001f);
        int rowBytes = checked(width * 4);
        Parallel.For(0, height, new ParallelOptions { CancellationToken = ct }, y =>
        {
            int start = y * rowBytes;
            int end = start + rowBytes;
            for (int i = start; i < end; i += 4)
            {
                float b = pixels[i] * step, g = pixels[i + 1] * step, r = pixels[i + 2] * step;
                int ib = (int)b, ig = (int)g, ir = (int)r;
                float fb = b - ib, fg = g - ig, fr = r - ir;
                int index = (ib * 33 + ig) * 33 + ir;
                float Red(int p) => float.Lerp(lut[p], lut[p + 1], fr);
                float Green(int p) => float.Lerp(Red(p), Red(p + 33), fg);
                for (int c = 0; c < 3; c++, index += 33 * 33 * 33)
                {
                    float result = float.Lerp(Green(index), Green(index + 33 * 33), fb);
                    int j = i + 2 - c;
                    pixels[j] = Channel(float.Lerp(pixels[j] / 255f, result, amount));
                }
            }
        });
    }
}
