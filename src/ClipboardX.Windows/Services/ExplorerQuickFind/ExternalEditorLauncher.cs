using System.Diagnostics;
using System.IO;

namespace ClipboardManager;

internal static class ExternalEditorLauncher
{
    internal static string ResolveZedPath()
    {
        // 1. Prioritize known install path
        var knownPaths = new[]
        {
            @"E:\Text_editor\Zed\Zed.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Zed", "Zed.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zed", "Zed.exe"),
        };

        foreach (var p in knownPaths)
        {
            if (File.Exists(p))
                return p;
        }

        // 2. Search PATH
        var pathFromEnv = ProbePath("Zed.exe");
        if (!string.IsNullOrEmpty(pathFromEnv))
        {
            // If it resolves to bin\Zed.exe (which is CLI wrapper), prioritize ..\Zed.exe if it exists
            var dir = Path.GetDirectoryName(pathFromEnv);
            if (!string.IsNullOrEmpty(dir) && string.Equals(Path.GetFileName(dir), "bin", StringComparison.OrdinalIgnoreCase))
            {
                var parentExe = Path.Combine(dir, "..", "Zed.exe");
                if (File.Exists(parentExe))
                    return Path.GetFullPath(parentExe);
            }
            return pathFromEnv;
        }

        return "Zed.exe";
    }

    internal static string? ResolveRioPath()
    {
        var knownPaths = new[]
        {
            @"E:\Scoop\shims\rio.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "rio", "rio.exe"),
        };

        foreach (var p in knownPaths)
        {
            if (File.Exists(p))
                return p;
        }

        return ProbePath("rio.exe");
    }

    internal static string ResolveHelixPath()
    {
        var knownPaths = new[]
        {
            @"E:\Scoop\shims\hx.exe",
            @"E:\Scoop\shims\helix.exe",
        };

        foreach (var p in knownPaths)
        {
            if (File.Exists(p))
                return p;
        }

        var hx = ProbePath("hx.exe");
        if (!string.IsNullOrEmpty(hx)) return hx;

        var helix = ProbePath("helix.exe");
        if (!string.IsNullOrEmpty(helix)) return helix;

        return "hx.exe";
    }

    internal static string? ProbePath(string exeName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv)) return null;

        foreach (var segment in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = segment.Trim().Trim('"');
            if (dir.Length == 0) continue;
            try
            {
                var full = Path.Combine(dir, exeName);
                if (File.Exists(full))
                    return full;
            }
            catch { /* ignore invalid characters */ }
        }

        return null;
    }

    internal static bool OpenWithHelix(string targetFullPath)
    {
        if (string.IsNullOrWhiteSpace(targetFullPath))
            return false;

        try
        {
            var workDir = Directory.Exists(targetFullPath)
                ? targetFullPath
                : Path.GetDirectoryName(targetFullPath) ?? "";

            var rio = ResolveRioPath();
            if (!string.IsNullOrEmpty(rio))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = rio,
                    Arguments = $"-e hx \"{targetFullPath}\"",
                    WorkingDirectory = workDir,
                    UseShellExecute = false,
                };
                Process.Start(psi);
                return true;
            }

            var wt = ProbePath("wt.exe");
            if (!string.IsNullOrEmpty(wt))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = wt,
                    Arguments = $"hx \"{targetFullPath}\"",
                    WorkingDirectory = workDir,
                    UseShellExecute = true,
                };
                Process.Start(psi);
                return true;
            }

            var hx = ResolveHelixPath();
            var fallbackPsi = new ProcessStartInfo
            {
                FileName = hx,
                Arguments = $"\"{targetFullPath}\"",
                WorkingDirectory = workDir,
                UseShellExecute = true,
            };
            Process.Start(fallbackPsi);
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenWithHelix failed: {ex.Message}");
            return false;
        }
    }

    internal static bool OpenWithZed(string targetFullPath)
    {
        if (string.IsNullOrWhiteSpace(targetFullPath))
            return false;

        try
        {
            var workDir = Directory.Exists(targetFullPath)
                ? targetFullPath
                : Path.GetDirectoryName(targetFullPath) ?? "";

            var zedPath = ResolveZedPath();
            var psi = new ProcessStartInfo
            {
                FileName = zedPath,
                Arguments = $"\"{targetFullPath}\"",
                WorkingDirectory = workDir,
                UseShellExecute = true,
            };
            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenWithZed failed: {ex.Message}");
            return false;
        }
    }
}
