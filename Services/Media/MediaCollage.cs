using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CMD_BOX_GUI.Core;

namespace CMD_BOX_GUI.Services;

public readonly record struct CollageCellTransform(double Zoom = 1.0, double PanX = 0.0, double PanY = 0.0)
{
    public static CollageCellTransform Identity => new(1.0, 0.0, 0.0);
}

public sealed record CollageOptions(
    int Columns = 0,
    int Rows = 0,
    int GapPx = 16,
    Color BackgroundColor = default,
    IReadOnlyList<CollageCellTransform>? CellTransforms = null)
{
    public Color EffectiveBackground => BackgroundColor.A == 0 ? Colors.White : BackgroundColor;
}

public partial class MediaService
{
    public static (int Columns, int Rows) ResolveCollageGrid(int imageCount, int requestedCols, int requestedRows)
    {
        if (requestedCols > 0 && requestedRows > 0)
            return (Math.Clamp(requestedCols, 1, 10), Math.Clamp(requestedRows, 1, 10));

        int count = Math.Max(1, imageCount);
        return count switch
        {
            1 => (1, 1),
            2 => (2, 1),
            3 => (3, 1),
            4 => (2, 2),
            5 or 6 => (3, 2),
            7 or 8 or 9 => (3, 3),
            10 or 11 or 12 => (4, 3),
            _ => AutoGrid(count)
        };

        static (int, int) AutoGrid(int n)
        {
            int cols = (int)Math.Ceiling(Math.Sqrt(n));
            int rows = (int)Math.Ceiling(n / (double)cols);
            return (cols, rows);
        }
    }

    public Task<bool> CreateImageCollageAsync(
        IReadOnlyList<string> inputPaths,
        string outputPath,
        CollageOptions options,
        CancellationToken cancellationToken = default)
    {
        if (inputPaths.Count == 0)
            return Task.FromResult(false);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var tempFiles = new List<string>();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (cols, rows) = ResolveCollageGrid(inputPaths.Count, options.Columns, options.Rows);
                int maxSlots = cols * rows;
                int usedCount = Math.Min(inputPaths.Count, maxSlots);

                Logger.Info($"[Ghép ảnh] Đang ghép {usedCount} ảnh vào lưới {cols}×{rows} ({maxSlots} khung)...");

                int maxCanvasSide = 3840;
                int cellSide = Math.Clamp(1200, 320, Math.Max(320, (maxCanvasSide - options.GapPx * (Math.Max(cols, rows) + 1)) / Math.Max(cols, rows)));
                var sources = new List<BitmapSource?>(usedCount);

                for (int i = 0; i < usedCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var bmp = LoadImageWithFfmpegFallback(inputPaths[i], Math.Max(cellSide * 2, 1280), tempFiles, cancellationToken);
                    sources.Add(bmp);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var rendered = RenderCollageBitmap(
                    sources,
                    cols,
                    rows,
                    cellSide,
                    cellSide,
                    options.GapPx,
                    options.EffectiveBackground,
                    options.CellTransforms);

                Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rendered));
                using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    encoder.Save(fs);
                }

                Logger.Success($"[Ghép ảnh] Đã xuất lưới {cols}×{rows} ({rendered.PixelWidth}×{rendered.PixelHeight}): {Path.GetFileName(outputPath)}");
                tcs.SetResult(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                tcs.SetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                Logger.Error($"[Ghép ảnh] Lỗi ghép ảnh: {ex.Message}");
                tcs.SetResult(false);
            }
            finally
            {
                foreach (var tmp in tempFiles)
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); }
                    catch (Exception error) { Logger.Warning($"[Media] Dọn {tmp}: {error.Message}"); }
                }
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    internal BitmapSource? LoadImageForPreview(string path, int decodeWidth)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            Logger.Warning($"[Ghép ảnh] Xem trước {Path.GetFileName(path)}: {ex.Message}");
            return null;
        }
    }

    internal static (double MaxPanX, double MaxPanY) ComputeMaxPanFraction(
        double imageWidth,
        double imageHeight,
        double cellWidth,
        double cellHeight,
        double zoom)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || cellWidth <= 0 || cellHeight <= 0)
            return (0, 0);

        double clampedZoom = Math.Clamp(zoom, 1.0, 4.0);
        double scale = Math.Max(cellWidth / imageWidth, cellHeight / imageHeight) * clampedZoom;
        double drawW = imageWidth * scale;
        double drawH = imageHeight * scale;
        return (
            Math.Max(0, (drawW - cellWidth) / (2.0 * cellWidth)),
            Math.Max(0, (drawH - cellHeight) / (2.0 * cellHeight)));
    }

    internal static RenderTargetBitmap RenderCollageBitmap(
        IReadOnlyList<BitmapSource?> sources,
        int cols,
        int rows,
        int cellWidth,
        int cellHeight,
        int gapPx,
        Color backgroundColor,
        IReadOnlyList<CollageCellTransform>? transforms = null)
    {
        int gap = Math.Max(0, gapPx);
        int totalWidth = cols * cellWidth + (cols + 1) * gap;
        int totalHeight = rows * cellHeight + (rows + 1) * gap;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bgBrush = new SolidColorBrush(backgroundColor);
            bgBrush.Freeze();
            dc.DrawRectangle(bgBrush, null, new Rect(0, 0, totalWidth, totalHeight));

            int maxSlots = cols * rows;
            for (int idx = 0; idx < maxSlots; idx++)
            {
                int col = idx % cols;
                int row = idx / cols;
                var cellRect = new Rect(
                    gap + col * (cellWidth + gap),
                    gap + row * (cellHeight + gap),
                    cellWidth,
                    cellHeight);

                if (idx >= sources.Count || sources[idx] == null)
                    continue;

                var img = sources[idx]!;
                double iw = img.PixelWidth;
                double ih = img.PixelHeight;
                if (iw <= 0 || ih <= 0) continue;

                var tf = transforms != null && idx < transforms.Count ? transforms[idx] : CollageCellTransform.Identity;
                double zoom = Math.Clamp(tf.Zoom, 1.0, 4.0);
                double scale = Math.Max(cellRect.Width / iw, cellRect.Height / ih) * zoom;
                double drawW = iw * scale;
                double drawH = ih * scale;
                double maxPanPxX = Math.Max(0, (drawW - cellRect.Width) / 2.0);
                double maxPanPxY = Math.Max(0, (drawH - cellRect.Height) / 2.0);
                double shiftX = Math.Clamp(tf.PanX * cellRect.Width, -maxPanPxX, maxPanPxX);
                double shiftY = Math.Clamp(tf.PanY * cellRect.Height, -maxPanPxY, maxPanPxY);
                double drawX = cellRect.X + (cellRect.Width - drawW) / 2.0 + shiftX;
                double drawY = cellRect.Y + (cellRect.Height - drawH) / 2.0 + shiftY;

                dc.PushClip(new RectangleGeometry(cellRect));
                dc.DrawImage(img, new Rect(drawX, drawY, drawW, drawH));
                dc.Pop();
            }
        }

        var rtb = new RenderTargetBitmap(totalWidth, totalHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private BitmapSource? LoadImageWithFfmpegFallback(string inputPath, int maxDecodeSide, List<string> tempFiles, CancellationToken ct)
    {
        try
        {
            var frame = LoadBitmapFrame(inputPath);
            if (frame != null)
            {
                var oriented = ApplyExifOrientation(frame, frame.Metadata as BitmapMetadata);
                return DownscaleIfNeeded(oriented, maxDecodeSide);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.Warning($"[Ghép ảnh] Windows không đọc được {Path.GetFileName(inputPath)}: {ex.Message}");
        }

        ct.ThrowIfCancellationRequested();
        string ffmpeg = FindFFmpegPath();
        if (!File.Exists(ffmpeg))
        {
            Logger.Warning($"[Ghép ảnh] Không đọc được {Path.GetFileName(inputPath)} và chưa có FFmpeg để giải mã.");
            return null;
        }

        string tempJpg = Path.Combine(Path.GetTempPath(), $"cmdbox_collage_{Guid.NewGuid():N}.jpg");
        tempFiles.Add(tempJpg);
        string ffArgs = $"-y -nostdin -loglevel error -i \"{inputPath}\" -frames:v 1 -update 1 -q:v 2 \"{tempJpg}\"";
        int code = ProcessRunner.RunProcessAsync(ffmpeg, ffArgs, cancellationToken: ct).GetAwaiter().GetResult();
        if (code != 0 || !File.Exists(tempJpg))
        {
            Logger.Warning($"[Ghép ảnh] FFmpeg không giải mã được {Path.GetFileName(inputPath)}.");
            return null;
        }

        var fallbackFrame = LoadBitmapFrame(tempJpg);
        if (fallbackFrame == null) return null;
        return DownscaleIfNeeded(fallbackFrame, maxDecodeSide);
    }

    private static BitmapSource DownscaleIfNeeded(BitmapSource source, int maxSide)
    {
        int w = source.PixelWidth;
        int h = source.PixelHeight;
        int longest = Math.Max(w, h);
        if (longest <= maxSide || longest <= 0)
        {
            if (source.CanFreeze) source.Freeze();
            return source;
        }

        double scale = maxSide / (double)longest;
        var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        if (scaled.CanFreeze) scaled.Freeze();
        return scaled;
    }
}
