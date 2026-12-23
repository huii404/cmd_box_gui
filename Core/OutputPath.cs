using System;
using System.IO;

namespace CMD_BOX_GUI.Core;

internal static class OutputPath
{
    internal static string DefaultDirectory()
    {
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return Directory.Exists(downloads)
            ? downloads
            : Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
    }

    internal static string Unique(string directory, string input, string extension, string suffix = "")
    {
        string stem = Path.Combine(directory, Path.GetFileNameWithoutExtension(input) + suffix);
        string ext = extension.StartsWith('.') ? extension : "." + extension;
        string path = stem + ext;
        for (int i = 1; File.Exists(path); i++)
            path = $"{stem}_{i}{ext}";
        return path;
    }
}
