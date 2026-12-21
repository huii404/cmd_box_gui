using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace CMD_BOX_GUI.Services;

internal static class DownloadService
{
    private static readonly HttpClient Client = new(new HttpClientHandler { UseCookies = false });
    internal record struct Status(long Bytes, long? Total, int Connections);

    internal static async Task DownloadAsync(Uri url, string destination, int requested,
        IProgress<Status> progress, CancellationToken token)
    {
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.part");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var ct = stop.Token;
        long bytes = 0;
        long? total = null;
        int count = 1;
        using var file = File.OpenHandle(temp, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, FileOptions.Asynchronous);
        try
        {
            using var probe = new HttpRequestMessage(HttpMethod.Get, url);
            if (requested > 1) probe.Headers.Range = new RangeHeaderValue(0, 0);
            using var first = await Client.SendAsync(probe, HttpCompletionOption.ResponseHeadersRead, ct);
            if (first.StatusCode == HttpStatusCode.PartialContent &&
                first.Content.Headers.ContentRange is { Unit: "bytes", From: 0, To: 0, Length: long size } &&
                size >= 2 * 1024 * 1024 && first.Headers.ETag is { IsWeak: false } tag)
            {
                total = size;
                count = (int)Math.Min(requested, size / (1024 * 1024));
                long chunk = size / count;
                first.Dispose();
                await Task.WhenAll(Enumerable.Range(0, count).Select(async i =>
                {
                    try
                    {
                        long start = i * chunk;
                        long end = i == count - 1 ? size - 1 : start + chunk - 1;
                        using var request = new HttpRequestMessage(HttpMethod.Get, url);
                        request.Headers.Range = new RangeHeaderValue(start, end);
                        request.Headers.IfRange = new RangeConditionHeaderValue(tag);
                        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                        var range = response.Content.Headers.ContentRange;
                        if (response.StatusCode != HttpStatusCode.PartialContent ||
                            range?.Unit != "bytes" || range.From != start || range.To != end ||
                            range.Length != size || !tag.Equals(response.Headers.ETag))
                            throw new IOException("Máy chủ thay đổi dữ liệu. Hãy thử lại với 1 kết nối.");
                        await CopyAsync(response, start, end - start + 1);
                    }
                    catch
                    {
                        stop.Cancel();
                        throw;
                    }
                }));
            }
            else if (first.StatusCode == HttpStatusCode.OK)
                await CopyFullAsync(first);
            else
            {
                first.Dispose();
                using var full = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                await CopyFullAsync(full);
            }
            file.Dispose();
            token.ThrowIfCancellationRequested();
            File.Move(temp, destination);
        }
        finally
        {
            file.Dispose();
            File.Delete(temp);
        }

        async Task CopyFullAsync(HttpResponseMessage response)
        {
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.OK) throw new IOException("Không nhận được tệp đầy đủ.");
            total = response.Content.Headers.ContentLength;
            await CopyAsync(response, 0, total);
        }

        async Task CopyAsync(HttpResponseMessage response, long offset, long? expected)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            byte[] buffer = new byte[81920];
            long written = 0;
            long last = 0;
            while (true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                int n = await stream.ReadAsync(buffer, timeout.Token);
                if (n == 0) break;
                if (written + n > expected) throw new IOException("Dữ liệu vượt kích thước dự kiến.");
                await RandomAccess.WriteAsync(file, buffer.AsMemory(0, n), offset + written, ct);
                written += n;
                Interlocked.Add(ref bytes, n);
                long now = Environment.TickCount64;
                if (now - last < 250) continue;
                last = now;
                progress.Report(new(Interlocked.Read(ref bytes), total, count));
            }
            if (expected.HasValue && written != expected) throw new IOException("Tệp tải chưa đủ.");
        }
    }
}
