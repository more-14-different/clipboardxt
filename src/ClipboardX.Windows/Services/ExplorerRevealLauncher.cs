using System.Diagnostics;
using System.IO;

namespace ClipboardManager.Services;

internal static class ExplorerRevealLauncher
{
    internal static bool TryReveal(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim());
        }
        catch
        {
            return false;
        }

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return false;

        try
        {
            var arguments = $"/select,\"{fullPath}\"";
            if (ProcessElevation.IsCurrentProcessElevated())
            {
                return ExplorerShellLauncher.TryExecute(
                    "explorer.exe",
                    arguments,
                    Path.GetDirectoryName(fullPath) ?? "",
                    hidden: false);
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = arguments,
                UseShellExecute = true,
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
