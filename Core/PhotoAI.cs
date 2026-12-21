using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.IO;

namespace CMD_BOX_GUI.Core;

internal static class PhotoAI
{
    internal static InferenceSession Open(string model, int? adapter = null)
    {
        using var options = new SessionOptions { IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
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
        const int tile = 64, halo = 16, extent = tile + 2 * halo, stride = 8;
        using var session = Open("NAFNet-SIDD-width32.onnx");
        var dst = new byte[src.Length];
        var input = new DenseTensor<float>(new[] { 1, 3, extent, extent });
        var feeds = new[] { NamedOnnxValue.CreateFromTensor("rgb", input) };
        for (int top = 0; top < height; top += tile)
        for (int left = 0; left < width; left += tile)
        {
            ct.ThrowIfCancellationRequested();
            for (int y = 0; y < extent; y++)
            for (int x = 0; x < extent; x++)
            {
                int i = 4 * (Math.Clamp(top+y-halo,0,height-1)*width+Math.Clamp(left+x-halo,0,width-1));
                for (int c=0;c<3;c++) input[0,c,y,x]=src[i+2-c]/255f;
            }
            using var output=session.Run(feeds);
            var rgb=output.First().AsTensor<float>();
            int copyH=Math.Min(tile,height-top), copyW=Math.Min(tile,width-left);
            for(int y=0;y<copyH;y++)
            for(int x=0;x<copyW;x++)
            {
                int srcIndex=4*((top+y)*width+left+x), dstIndex=srcIndex;
                int oy=y+halo, ox=x+halo;
                for(int c=0;c<3;c++)
                {
                    int channelIndex=2-c;
                    float value=rgb[0,c,oy,ox];
                    // Preserve alpha and soften seams between independently processed tiles.
                    float weight=1;
                    if(left>0 && x<stride) weight=Math.Min(weight,(float)x/stride);
                    if(top>0 && y<stride) weight=Math.Min(weight,(float)y/stride);
                    dst[dstIndex+channelIndex]=Channel(float.Lerp(src[srcIndex+channelIndex]/255f,value,weight));
                }
                dst[dstIndex+3]=src[srcIndex+3];
            }
        }
        return dst;
    }

    private static byte Channel(float value) => (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);

    private static readonly PhotoDevice Device = new();

    public static byte[] Upscale(byte[] src, int width, int height, CancellationToken ct)
        => Device.Run(src, width, height, ct);

    internal static byte[] Upscale(byte[] src, int width, int height, CancellationToken ct,
        InferenceSession session, int pad = 34)
    {
        const int size = 196;
        if (pad < 0 || pad >= size / 2) throw new ArgumentOutOfRangeException(nameof(pad));
        int tile = size - 2 * pad;
        ct.ThrowIfCancellationRequested();
        var dst = new byte[checked(src.Length * 4)];
        var input = new DenseTensor<float>(new[] { 1, 3, size, size });
        var feeds = new[] { NamedOnnxValue.CreateFromTensor("rgb", input) };
        for (int top = 0; top < height; top += tile)
        for (int left = 0; left < width; left += tile)
        {
            ct.ThrowIfCancellationRequested();
            var planes = input.Buffer.Span;
            const int area = size * size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = 4 * (Math.Clamp(top + y - pad, 0, height - 1) * width + Math.Clamp(left + x - pad, 0, width - 1));
                int pos = y * size + x;
                planes[pos] = src[i+2] / 255f;
                planes[area + pos] = src[i+1] / 255f;
                planes[2 * area + pos] = src[i] / 255f;
            }
            using var output = session.Run(feeds);
            var rgb = output.First().AsTensor<float>();
            for (int y = 0; y < 2 * Math.Min(tile, height-top); y++)
            for (int x = 0; x < 2 * Math.Min(tile, width-left); x++)
            {
                int i = 4 * ((2*top+y) * 2*width + 2*left+x);
                for (int c = 0; c < 3; c++)
                    dst[i+2-c] = Channel(rgb[0,c,y+2*pad,x+2*pad]);
                dst[i+3] = src[4*((top+y/2)*width+left+x/2)+3];
            }
        }
        return dst;
    }

    public static void Color(byte[] pixels, int width, int height, int percent, CancellationToken ct)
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
        float amount = Math.Clamp(percent, 0, 100)/100f;
        // LUT layout is [channel, blue, green, red]. Keep upper edge inside the last cell.
        const float step = 32f / (255 * 1.0001f);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if ((i & 65535) == 0) ct.ThrowIfCancellationRequested();
            float b = pixels[i]*step, g = pixels[i+1]*step, r = pixels[i+2]*step;
            int index = ((int)b*33+(int)g)*33+(int)r;
            float Red(int p) => float.Lerp(lut[p],lut[p+1],r-(int)r);
            float Green(int p) => float.Lerp(Red(p),Red(p+33),g-(int)g);
            for (int c = 0; c < 3; c++, index += 33*33*33)
            {
                float result = float.Lerp(Green(index),Green(index+33*33),b-(int)b);
                int j = i+2-c;
                pixels[j] = Channel(float.Lerp(pixels[j]/255f,result,amount));
            }
        }
    }
}
