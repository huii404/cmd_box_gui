using System;
using System.Collections.Generic;
using System.IO;

namespace CMD_BOX_GUI.Services;

public partial class MediaService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tiff", ".tif", ".ico", ".jfif", ".gif", ".heic", ".heif", ".avif"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".ts", ".3gp"
    };

    public static bool IsImageFile(string path) => ImageExtensions.Contains(Path.GetExtension(path));
    public static bool IsVideoFile(string path) => VideoExtensions.Contains(Path.GetExtension(path));
}
