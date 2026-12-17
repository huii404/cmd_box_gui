using System.Diagnostics;
using System.IO;
using System.Windows;
using CMD_BOX_GUI.Core;
using CMD_BOX_GUI.Services;
using CMD_BOX_GUI.Services.GhostFolders;
using CMD_BOX_GUI.UI.Views;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        var app = new Application();
        foreach (var name in new[] { "Colors", "Controls" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary {
                Source = new Uri($"pack://application:,,,/CMD_BOX_GUI;component/UI/Styles/{name}.xaml") });
        var timer = Stopwatch.StartNew();
        var views = new FrameworkElement[] { new MediaView(), new FileToolsView(), new OptimizerView(), new ReviewView(), new UtilitiesView() };
        Console.WriteLine($"Construct 5 WPF views: {timer.Elapsed.TotalMilliseconds:F1} ms");
        foreach (var f in Feature.All)
        {
            int index = f.Section switch { "Media" => 0, "Xử lý file" => 1, "Profile" => 3, "Tiện ích" or "Phần cứng" => 4, _ => 2 };
            if (views[index].FindName(f.Target) == null || !Feature.Find(f.Title).Contains(f))
                throw new Exception("Missing target " + f.Target);
        }
        string[] queries = ["cat video", "nối video", "ghep video", "don rac", "pdf", "thu muc ma", "đổi định dạng", "xxxzzz"];
        if (Feature.Find("ghep video").First().Target != "Card_join_video" || Feature.Find("xxxzzz").Length > 0)
            throw new Exception("Search mismatch");
        double[] timings = new double[10000];
        for (int i = 0; i < timings.Length; i++)
        {
            timer.Restart();
            _ = Feature.Find(queries[i % queries.Length]);
            timings[i] = timer.Elapsed.TotalMicroseconds;
        }
        Array.Sort(timings);
        Console.WriteLine($"{Feature.All.Length} targets; 10k searches: median {timings[5000]:F2} us, p95 {timings[9499]:F2} us");
        Logger.ClearPending();
        timer.Restart();
        Parallel.For(0, 10000, i => Logger.Info($"sample {i}"));
        int read = 0;
        while (Logger.DequeueBatch(100) is { Count: > 0 } batch) read += batch.Count;
        if (read != 10000) throw new Exception("Lost logs");
        Console.WriteLine($"Log enqueue + dequeue {read}: {timer.Elapsed.TotalMilliseconds:F1} ms");
        var window = new CMD_BOX_GUI.MainWindow();
        window.Measure(new Size(1150, 800));
        window.Arrange(new Rect(0, 0, 1150, 800));
        window.UpdateLayout();
        Logger.ClearPending();
        foreach (int count in new[] { 1000, 10000, 20001, 1 })
        {
            string prefix = $"burst-{count}-";
            for (int i = 0; i < count; i++) Logger.Info($"{prefix}{i:D5}");
            string last = $"{prefix}{count - 1:D5}";
            var frame = new System.Windows.Threading.DispatcherFrame();
            var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            poll.Tick += (_, _) =>
            {
                if (window.TxtTerminal.Text.Contains(last) || timer.ElapsedMilliseconds > 5000)
                    frame.Continue = false;
            };
            timer.Restart();
            poll.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            timer.Stop();
            poll.Stop();
            var lines = window.TxtTerminal.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length != 500) throw new Exception("Terminal history length");
            for (int i = 0; i < Math.Min(count, 500); i++)
                if (!lines[499 - i].EndsWith($"{prefix}{count - 1 - i:D5}"))
                    throw new Exception("Terminal history order");
            Console.WriteLine($"Terminal burst {count}, last in buffer: {timer.Elapsed.TotalMilliseconds:F1} ms");
        }
        Task.Run(Workloads).GetAwaiter().GetResult();
    }

    private static async Task Workloads()
    {
        var dir = Directory.CreateTempSubdirectory("CmdBoxPerf_");
        try
        {
            var root = dir.CreateSubdirectory("fixtures");
            for (int i = 0; i < 600; i++)
            {
                var child = root.CreateSubdirectory($"Sample{i}");
                if (i % 3 == 1) File.WriteAllText(Path.Combine(child.FullName, "save.db"), "keep");
                if (i % 3 != 2) child.LastWriteTimeUtc = DateTime.UtcNow.AddDays(-60);
            }
            var scanner = new GhostFolderScanner(InstalledAppIndex.BuildFromEntries([]));
            for (int i = 0; i < 3; i++)
            {
                var scan = await scanner.ScanAsync([new("Mock", root.FullName, 1)]);
                if (scan.Candidates.Count != 200) throw new Exception($"Unexpected candidates {scan.Candidates.Count}");
                Console.WriteLine($"Scan {scan.ScannedDirectories} dirs, {scan.Candidates.Count} matches: {scan.Elapsed.TotalMilliseconds:F1} ms");
            }
            var media = new MediaService();
            string ffmpeg = media.FindFFmpegPath();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            string[] clips = Enumerable.Range(1, 3).Select(n => Path.Combine(dir.FullName, $"mẫu {n}.mp4")).ToArray();
            for (int i = 0; i < clips.Length; i++)
            {
                string audio = i == 1 ? "" : "-f lavfi -i sine=frequency=440 -c:a aac";
                string size = i == 1 ? "360x640" : "640x360";
                if (await ProcessRunner.RunProcessAsync(ffmpeg, $"-nostdin -loglevel error -f lavfi -i testsrc2=size={size}:rate=24 {audio} -t 2 -c:v mpeg4 \"{clips[i]}\"", cancellationToken: timeout.Token) != 0)
                    throw new Exception("Cannot create samples. Check ffmpeg in PATH.");
            }
            var output = Path.Combine(dir.FullName, "joined.mp4");
            var sw = Stopwatch.StartNew();
            await media.JoinVideosAsync(clips, output, new Progress<int>(), timeout.Token);
            sw.Stop();
            var (duration, _) = await media.ProbeMediaInfoAsync(output, ffmpeg, timeout.Token);
            if (Math.Abs(duration - 6) > 0.2) throw new Exception("Unexpected duration");
            Console.WriteLine($"Join 3 clips: {sw.Elapsed.TotalMilliseconds:F0} ms, output {duration:F2} s");
        }
        finally { dir.Delete(true); }
    }
}
