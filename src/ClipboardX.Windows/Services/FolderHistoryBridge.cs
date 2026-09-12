using System.Diagnostics;
using System.IO;

namespace ClipboardManager.Services;

internal static class FolderHistoryBridge
{
    internal static void AddToZoxide(string folder, string? source)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        if (source is not null
            && new[] { "cde", "yazi", "zoxide" }.Contains(source.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            // These PowerShell commands already feed zoxide through its prompt hook.
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "zoxide.exe",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    ArgumentList = { "add", "--", folder },
                });
                process?.WaitForExit(2_000);
            }
            catch
            {
                // zoxide is an optional integration; folder metadata remains authoritative.
            }
        });
    }
}
