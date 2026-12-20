using CMD_BOX_GUI.Services.GhostFolders;
using CMD_BOX_GUI.Core;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.IO;

if (args.Contains("--ghost-preview"))
{
    var scanner = new GhostFolderScanner(InstalledAppIndex.BuildFromSystem());
    var zones = GhostFolderScanner.GetDefaultWindowsZones().Where(z => z.Name == @"AppData\Local").ToArray();
    var result = await scanner.ScanAsync(zones);
    foreach (var item in result.Candidates.Where(x => Path.GetFileName(x.Path).Equals("BlueStacks", StringComparison.OrdinalIgnoreCase)))
        Console.WriteLine($"{item.Kind} {item.SizeBytes} recheck={scanner.StillMatches(item, zones)}");
    return;
}

var bytes = new byte[129*97*4];
new Random(1).NextBytes(bytes);
var original = bytes.ToArray();
PhotoAI.Color(bytes,129,97,60,default);
if (original.SequenceEqual(bytes)) throw new Exception("No color change");
for (int i=3; i<bytes.Length; i+=4)
    if (bytes[i]!=original[i]) throw new Exception("Alpha");
var dir = Directory.CreateTempSubdirectory();
try
{
    string src = Path.Combine(dir.FullName,"sample.png");
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(129,97,96,96,PixelFormats.Bgra32,null,original,516)));
    using (var stream = File.Create(src)) encoder.Save(stream);
    foreach (int mode in new[]{3})
    {
        string dst = Path.Combine(dir.FullName,mode+".png");
        if (!await NativeImageEnhancer.EnhanceImageAsync(src,dst,default,60,denoise:true)) { Console.WriteLine(string.Join("\n", Logger.DequeueBatch(30).Select(x=>x.Message))); throw new Exception("Pipeline"); }
        using var stream = File.OpenRead(dst);
        var frame = BitmapFrame.Create(stream);
        int scale = 2;
        if (frame.PixelWidth!=129*scale || frame.PixelHeight!=97*scale) throw new Exception("Size");
    }
    try
    {
        await NativeImageEnhancer.EnhanceImageAsync(src,src+".cancel.png",new CancellationToken(true));
        throw new Exception("Cancellation");
    }
    catch(OperationCanceledException) { }
    Console.WriteLine("PASS");
}
finally { dir.Delete(true); }
