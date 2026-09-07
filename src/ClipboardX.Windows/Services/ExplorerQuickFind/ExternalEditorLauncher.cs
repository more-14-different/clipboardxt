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

    internal static bool OpenWithHelix(string targetFullPath) =>
        OpenWithHelix([targetFullPath]);

    internal static bool OpenWithHelix(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0)
            return false;

        var validPaths = paths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validPaths.Count == 0)
            return false;

        try
        {
            var dirs = validPaths.Where(Directory.Exists).ToList();
            var files = validPaths.Where(File.Exists).ToList();

            // Case 1: Only files -> open all in single Helix instance (Helix bufferline handles multi-file tabs)
            if (dirs.Count == 0 && files.Count > 0)
            {
                var workDir = Path.GetDirectoryName(files[0]) ?? "";
                return OpenHelixSingleOrFiles(files, workDir);
            }

            // Case 2: Only 1 directory and NO files -> open that directory in Helix
            if (dirs.Count == 1 && files.Count == 0)
            {
                return OpenHelixSingleOrFiles(dirs, dirs[0]);
            }

            // Case 3: Multiple directories OR mixed directories and files:
            // Assemble tab specifications so everything opens in the SAME Rio terminal instance across tabs!
            var tabs = new List<TerminalTabSpec>();
            foreach (var dir in dirs)
            {
                tabs.Add(new TerminalTabSpec(dir, "hx ."));
            }

            if (files.Count > 0)
            {
                var fileWorkDir = Path.GetDirectoryName(files[0]) ?? "";
                var fileArgs = string.Join(" ", files.Select(f => $"\"{f}\""));
                tabs.Add(new TerminalTabSpec(fileWorkDir, $"hx {fileArgs}"));
            }

            return OpenTerminalTabsBatch(tabs);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenWithHelix failed: {ex.Message}");
            return false;
        }
    }

    private static bool OpenHelixSingleOrFiles(IReadOnlyList<string> paths, string workDir)
    {
        var targetArgs = string.Join(" ", paths.Select(p => $"\"{p}\""));
        var rio = ResolveRioPath();
        if (!string.IsNullOrEmpty(rio))
        {
            var psi = new ProcessStartInfo
            {
                FileName = rio,
                Arguments = $"-e hx {targetArgs}",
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
                Arguments = $"hx {targetArgs}",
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
            Arguments = targetArgs,
            WorkingDirectory = workDir,
            UseShellExecute = true,
        };
        Process.Start(fallbackPsi);
        return true;
    }

    internal static bool OpenWithZed(string targetFullPath) =>
        OpenWithZed([targetFullPath]);

    internal static bool OpenWithZed(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0)
            return false;

        var validPaths = paths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validPaths.Count == 0)
            return false;

        try
        {
            var workDir = Directory.Exists(validPaths[0])
                ? validPaths[0]
                : Path.GetDirectoryName(validPaths[0]) ?? "";

            var zedPath = ResolveZedPath();
            var targetArgs = string.Join(" ", validPaths.Select(p => $"\"{p}\""));
            var psi = new ProcessStartInfo
            {
                FileName = zedPath,
                Arguments = targetArgs,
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

    internal sealed record TerminalTabSpec(string WorkingDirectory, string Command);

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

        var tabs = validDirs.Select(d => new TerminalTabSpec(d, command)).ToList();
        return OpenTerminalTabsBatch(tabs);
    }

    internal static bool OpenTerminalTabsBatch(IReadOnlyList<TerminalTabSpec> tabs)
    {
        if (tabs == null || tabs.Count == 0)
            return false;

        try
        {
            var rio = ResolveRioPath();
            if (!string.IsNullOrEmpty(rio))
            {
                return OpenWithRio(rio, tabs);
            }

            var wt = ProbePath("wt.exe");
            if (!string.IsNullOrEmpty(wt))
            {
                return OpenWithWindowsTerminal(wt, tabs);
            }

            foreach (var tab in tabs)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "pwsh.exe",
                    Arguments = $"-NoLogo -NoExit -Command \"{tab.Command}\"",
                    WorkingDirectory = tab.WorkingDirectory,
                    UseShellExecute = true,
                };
                Process.Start(psi);
            }
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenTerminalTabsBatch failed: {ex.Message}");
            return false;
        }
    }

    private static bool OpenWithRio(string rioPath, IReadOnlyList<TerminalTabSpec> tabs)
    {
        var firstTab = tabs[0];
        var escapedCommand = firstTab.Command.Replace("\"", "\\\"");

        var psi = new ProcessStartInfo
        {
            FileName = rioPath,
            Arguments = $"-w \"{firstTab.WorkingDirectory}\" -e pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"",
            WorkingDirectory = firstTab.WorkingDirectory,
            UseShellExecute = false,
        };

        var process = Process.Start(psi);
        if (process == null || tabs.Count == 1)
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

                for (int i = 1; i < tabs.Count; i++)
                {
                    var tab = tabs[i];
                    Win32.SetForegroundWindow(rioHwnd);
                    await Task.Delay(150);

                    SendCtrlT();

                    await Task.Delay(400);

                    var escapedDir = tab.WorkingDirectory.Replace("'", "''");
                    var tabScript = $"Set-Location -LiteralPath '{escapedDir}'; {tab.Command}\r";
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

    private static bool OpenWithWindowsTerminal(string wtPath, IReadOnlyList<TerminalTabSpec> tabs)
    {
        var args = new StringBuilder();
        for (int i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var escapedCommand = tab.Command.Replace("\"", "\\\"");
            if (i > 0)
                args.Append(" ; new-tab ");

            args.Append($"-d \"{tab.WorkingDirectory}\" pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"");
        }

        var psi = new ProcessStartInfo
        {
            FileName = wtPath,
            Arguments = args.ToString(),
            WorkingDirectory = tabs[0].WorkingDirectory,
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
