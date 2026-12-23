using System.IO;

namespace CMD_BOX_GUI.Core;

internal static class AppPaths
{
    internal static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMD_BOX_GUI");
}
