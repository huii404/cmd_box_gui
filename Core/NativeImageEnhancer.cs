using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CMD_BOX_GUI.Core
{
    /// <summary>Runs local AI photo restoration and preserves source metadata.</summary>
    public static class NativeImageEnhancer
    {
        public static async Task<bool> EnhanceImageAsync(string inputPath, string outputPath, CancellationToken cancellationToken, int color = 0, bool denoise = false)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var (sourceBitmap, metadata, colorContexts, dpiX, dpiY) = LoadBitmap(inputPath);
                    int width = sourceBitmap.PixelWidth, height = sourceBitmap.PixelHeight;
                    int stride = checked(width * 4);
                    int outputWidth = checked(width * 2), outputHeight = checked(height * 2);
                    int outputStride = checked(outputWidth * 4);
                    long sourceBytes = checked((long)stride * height);
                    long outputBytes = checked((long)outputStride * outputHeight);
                    long available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
                    if (sourceBytes + outputBytes * 2 + (128L << 20) > available / 2)
                    {
                        Logger.Warning("[Ảnh] Bộ nhớ trống không đủ để chạy model AI.");
                        return false;
                    }
                    var src = new byte[checked((int)sourceBytes)];
                    sourceBitmap.CopyPixels(src, stride, 0);
                    if (denoise) src = PhotoAI.Denoise(src, width, height, cancellationToken);
                    var dst = PhotoAI.Upscale(src, width, height, cancellationToken);
                    src = null!;
                    if (color > 0) PhotoAI.Color(dst, outputWidth, outputHeight, color, cancellationToken);
                    var result = BitmapSource.Create(outputWidth, outputHeight, dpiX * 2, dpiY * 2,
                        PixelFormats.Bgra32, null, dst, outputStride);
                    cancellationToken.ThrowIfCancellationRequested();
                    SaveBitmap(result, outputPath, metadata, colorContexts);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    Logger.Error($"[AI ảnh] Xử lý thất bại: {ex.Message}");
                    return false;
                }
            }, cancellationToken);
        }

        internal static (BitmapSource bitmap, BitmapMetadata? metadata, System.Collections.ObjectModel.ReadOnlyCollection<ColorContext>? colorContexts, double dpiX, double dpiY) LoadBitmap(string filePath)
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];

            BitmapMetadata? metadata = null;
            try
            {
                if (frame.Metadata != null)
                {
                    metadata = frame.Metadata.Clone() as BitmapMetadata;
                }
            }
            catch { }

            BitmapSource source = frame.Format == PixelFormats.Bgra32
                ? frame
                : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

            return (source, metadata, frame.ColorContexts, frame.DpiX, frame.DpiY);
        }

        public static void SaveBitmap(
            BitmapSource bitmap,
            string outputPath,
            BitmapMetadata? metadata = null,
            System.Collections.ObjectModel.ReadOnlyCollection<ColorContext>? colorContexts = null)
        {
            string ext = Path.GetExtension(outputPath).ToLowerInvariant();
            BitmapEncoder encoder = ext switch
            {
                // QualityLevel 92 là tỉ lệ vàng cho JPEG: Mắt thường không phân biệt được với lossless,
                // loại bỏ hoàn toàn hiện tượng phình dung lượng vô lý lên 8-9MB của mức 98/PNG.
                ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 92 },
                ".bmp" => new BmpBitmapEncoder(),
                ".png" => new PngBitmapEncoder(),
                _ => new JpegBitmapEncoder { QualityLevel = 92 }
            };

            BitmapMetadata? outMeta = null;
            if (metadata != null)
            {
                try
                {
                    outMeta = metadata.Clone() as BitmapMetadata;
                }
                catch { }
            }

            try
            {
                var frame = BitmapFrame.Create(bitmap, null, outMeta, colorContexts);
                encoder.Frames.Add(frame);
            }
            catch
            {
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
            }

            using var fileStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(fileStream);
        }
    }
}
