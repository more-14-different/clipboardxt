using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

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

    internal static bool OpenWithCodexResume(IReadOnlyList<string> folderPaths) =>
        OpenTerminalBatch(folderPaths, "codex resume");

    internal static bool OpenWithAgy(IReadOnlyList<string> folderPaths) =>
        OpenTerminalBatch(folderPaths, "agy --dangerously-skip-permissions");

    internal static bool OpenTerminalBatch(IReadOnlyList<string> folderPaths, string command)
    {
        if (folderPaths == null || folderPaths.Count == 0 || string.IsNullOrWhiteSpace(command))
            return false;

        var validDirs = folderPaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validDirs.Count == 0)
            return false;

        try
        {
            var rio = ResolveRioPath();
            if (!string.IsNullOrEmpty(rio))
            {
                return OpenWithRio(rio, validDirs, command);
            }

            var wt = ProbePath("wt.exe");
            if (!string.IsNullOrEmpty(wt))
            {
                return OpenWithWindowsTerminal(wt, validDirs, command);
            }

            foreach (var dir in validDirs)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "pwsh.exe",
                    Arguments = $"-NoLogo -NoExit -Command \"{command}\"",
                    WorkingDirectory = dir,
                    UseShellExecute = true,
                };
                Process.Start(psi);
            }
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenTerminalBatch failed: {ex.Message}");
            return false;
        }
    }

    private static bool OpenWithRio(string rioPath, IReadOnlyList<string> dirs, string command)
    {
        var firstDir = dirs[0];
        var escapedCommand = command.Replace("\"", "\\\"");

        var psi = new ProcessStartInfo
        {
            FileName = rioPath,
            Arguments = $"-w \"{firstDir}\" -e pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"",
            WorkingDirectory = firstDir,
            UseShellExecute = false,
        };

        var process = Process.Start(psi);
        if (process == null || dirs.Count == 1)
            return true;

        _ = Task.Run(async () =>
        {
            try
            {
                IntPtr rioHwnd = IntPtr.Zero;
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3500)
                {
                    process.Refresh();
                    if (process.MainWindowHandle != IntPtr.Zero && Win32.IsWindow(process.MainWindowHandle))
                    {
                        rioHwnd = process.MainWindowHandle;
                        break;
                    }

                    rioHwnd = FindRioWindow(process.Id);
                    if (rioHwnd != IntPtr.Zero)
                        break;

                    await Task.Delay(150);
                }

                if (rioHwnd == IntPtr.Zero)
                {
                    var fg = Win32.GetForegroundWindow();
                    Win32.GetWindowThreadProcessId(fg, out var fgPid);
                    if (IsRioProcess(fgPid, process.Id))
                        rioHwnd = fg;
                }

                if (rioHwnd == IntPtr.Zero)
                    return;

                await Task.Delay(500);

                for (int i = 1; i < dirs.Count; i++)
                {
                    var dir = dirs[i];
                    Win32.SetForegroundWindow(rioHwnd);
                    await Task.Delay(150);

                    SendCtrlT();

                    await Task.Delay(400);

                    var escapedDir = dir.Replace("'", "''");
                    var tabScript = $"Set-Location -LiteralPath '{escapedDir}'; {command}\r";
                    SendUnicodeString(tabScript);
                }
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write($"Rio multi-tab batch failed: {ex.Message}");
            }
        });

        return true;
    }

    private static bool OpenWithWindowsTerminal(string wtPath, IReadOnlyList<string> dirs, string command)
    {
        var escapedCommand = command.Replace("\"", "\\\"");
        var args = new StringBuilder();
        for (int i = 0; i < dirs.Count; i++)
        {
            if (i > 0)
                args.Append(" ; new-tab ");

            args.Append($"-d \"{dirs[i]}\" pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"");
        }

        var psi = new ProcessStartInfo
        {
            FileName = wtPath,
            Arguments = args.ToString(),
            WorkingDirectory = dirs[0],
            UseShellExecute = true,
        };
        Process.Start(psi);
        return true;
    }

    private static IntPtr FindRioWindow(int launchedPid)
    {
        IntPtr found = IntPtr.Zero;
        Win32.EnumWindows((hwnd, lParam) =>
        {
            if (!Win32.IsWindowVisible(hwnd)) return true;
            Win32.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == (uint)launchedPid || IsRioProcess(pid, launchedPid))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsRioProcess(uint pid, int launchedPid)
    {
        if (pid == (uint)launchedPid) return true;
        try
        {
            var proc = Process.GetProcessById((int)pid);
            return string.Equals(proc.ProcessName, "rio", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void SendCtrlT()
    {
        var inputs = new Win32.INPUT[4];
        inputs[0] = new Win32.INPUT
        {
            type = (uint)Win32.INPUT_KEYBOARD,
            u = new Win32.INPUTUNION
            {
                ki = new Win32.KEYBDINPUT { wVk = Win32.VK_CONTROL }
            }
        };
        inputs[1] = new Win32.INPUT
        {
            type = (uint)Win32.INPUT_KEYBOARD,
            u = new Win32.INPUTUNION
            {
                ki = new Win32.KEYBDINPUT { wVk = Win32.VK_T }
            }
        };
        inputs[2] = new Win32.INPUT
        {
            type = (uint)Win32.INPUT_KEYBOARD,
            u = new Win32.INPUTUNION
            {
                ki = new Win32.KEYBDINPUT { wVk = Win32.VK_T, dwFlags = Win32.KEYEVENTF_KEYUP }
            }
        };
        inputs[3] = new Win32.INPUT
        {
            type = (uint)Win32.INPUT_KEYBOARD,
            u = new Win32.INPUTUNION
            {
                ki = new Win32.KEYBDINPUT { wVk = Win32.VK_CONTROL, dwFlags = Win32.KEYEVENTF_KEYUP }
            }
        };

        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
    }

    private static void SendUnicodeString(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var inputs = new List<Win32.INPUT>(text.Length * 2);

        foreach (var ch in text)
        {
            if (ch == '\r' || ch == '\n')
            {
                inputs.Add(new Win32.INPUT
                {
                    type = (uint)Win32.INPUT_KEYBOARD,
                    u = new Win32.INPUTUNION { ki = new Win32.KEYBDINPUT { wVk = (ushort)Win32.VK_RETURN } }
                });
                inputs.Add(new Win32.INPUT
                {
                    type = (uint)Win32.INPUT_KEYBOARD,
                    u = new Win32.INPUTUNION { ki = new Win32.KEYBDINPUT { wVk = (ushort)Win32.VK_RETURN, dwFlags = Win32.KEYEVENTF_KEYUP } }
                });
            }
            else
            {
                inputs.Add(new Win32.INPUT
                {
                    type = (uint)Win32.INPUT_KEYBOARD,
                    u = new Win32.INPUTUNION { ki = new Win32.KEYBDINPUT { wScan = ch, dwFlags = Win32.KEYEVENTF_UNICODE } }
                });
                inputs.Add(new Win32.INPUT
                {
                    type = (uint)Win32.INPUT_KEYBOARD,
                    u = new Win32.INPUTUNION { ki = new Win32.KEYBDINPUT { wScan = ch, dwFlags = Win32.KEYEVENTF_UNICODE | Win32.KEYEVENTF_KEYUP } }
                });
            }
        }

        Win32.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32.INPUT>());
    }
}
