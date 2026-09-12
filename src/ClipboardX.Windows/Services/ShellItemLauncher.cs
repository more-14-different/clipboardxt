using System.Diagnostics;
using System.IO;
using System.Text;

namespace ClipboardManager.Services;

/// <summary>
/// Opens files and folders with the requested privilege instead of implicitly
/// inheriting ClipboardX's token.
/// </summary>
internal static class ShellItemLauncher
{
    internal static bool TryOpen(string path, bool elevated = false) =>
        TryOpen([path], elevated);

    internal static bool TryOpen(
        IReadOnlyList<string>? paths,
        bool elevated = false,
        Func<bool>? isCurrentProcessElevated = null,
        Func<string, string, string, bool, bool>? executeThroughExplorer = null,
        Action<ProcessStartInfo>? start = null)
    {
        if (paths == null || paths.Count == 0) return false;

        var validPaths = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(TryNormalizeExistingPath)
            .Where(path => path != null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (validPaths.Count == 0) return false;

        isCurrentProcessElevated ??= ProcessElevation.IsCurrentProcessElevated;
        executeThroughExplorer ??= ExplorerShellLauncher.TryExecute;
        start ??= static startInfo => { Process.Start(startInfo); };

        var currentProcessIsElevated = isCurrentProcessElevated();
        if (elevated)
        {
            try
            {
                start(CreateAdministratorBatchStartInfo(validPaths));
                return true;
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write(
                    $"Shell item administrator launch failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        var allSucceeded = true;
        foreach (var path in validPaths)
        {
            try
            {
                if (currentProcessIsElevated)
                {
                    // Desktop Explorer owns the normal interactive-user token.
                    // Never fall back to Process.Start here: that would silently
                    // turn the ordinary action into an administrator launch.
                    var workingDirectory = Directory.Exists(path)
                        ? path
                        : Path.GetDirectoryName(path) ?? "";
                    if (!executeThroughExplorer(path, "", workingDirectory, false))
                        allSucceeded = false;
                    continue;
                }

                start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                    Verb = "open",
                });
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write(
                    $"Shell item ordinary launch failed for '{path}': {ex.GetType().Name}: {ex.Message}");
                allSucceeded = false;
            }
        }

        return allSucceeded;
    }

    private static ProcessStartInfo CreateAdministratorBatchStartInfo(
        IReadOnlyList<string> paths)
    {
        // A document or folder usually has only an "open" association and no
        // registered "runas" verb. Elevate one trusted system executable, then
        // resolve each target through its normal Shell association from there.
        var script = "$ErrorActionPreference='SilentlyContinue';"
            + string.Concat(paths.Select(path =>
                $"Start-Process -FilePath '{path.Replace("'", "''")}';"));
        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var powershellPath = Path.Combine(
            systemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe");

        return new ProcessStartInfo
        {
            FileName = powershellPath,
            Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encodedCommand}",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
    }

    private static string? TryNormalizeExistingPath(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path.Trim());
            return File.Exists(fullPath) || Directory.Exists(fullPath)
                ? fullPath
                : null;
        }
        catch
        {
            return null;
        }
    }
}
