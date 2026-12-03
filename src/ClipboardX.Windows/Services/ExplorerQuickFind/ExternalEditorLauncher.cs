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

    internal static string? ResolveGhosttyPath()
    {
        var knownPaths = new[]
        {
            @"E:\Scoop\shims\ghostty.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ghostty", "ghostty.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ghostty", "bin", "ghostty.exe"),
        };

        foreach (var p in knownPaths)
        {
            if (File.Exists(p))
                return p;
        }

        return ProbePath("ghostty.exe");
    }

    internal static string? ResolveWindowsTerminalPath() =>
        ProbePath("wt.exe");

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
            // Assemble terminal specifications so each selected location is opened by the
            // configured default terminal strategy.
            var tabs = new List<TerminalTabSpec>();
            foreach (var dir in dirs)
            {
                tabs.Add(new TerminalTabSpec(dir, BuildHelixCommand([dir])));
            }

            if (files.Count > 0)
            {
                var fileWorkDir = Path.GetDirectoryName(files[0]) ?? "";
                tabs.Add(new TerminalTabSpec(fileWorkDir, BuildHelixCommand(files)));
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
        return OpenTerminalTabsBatch([new TerminalTabSpec(workDir, BuildHelixCommand(paths))]);
    }

    internal static string BuildHelixCommand(IReadOnlyList<string> paths)
    {
        static string Literal(string value) => "'" + value.Replace("'", "''") + "'";
        return $"& {Literal(ResolveHelixPath())} {string.Join(" ", paths.Select(Literal))}";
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
            return StartNormally(psi);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenWithZed failed: {ex.Message}");
            return false;
        }
    }

    internal enum TerminalKind
    {
        Default,
        Ghostty,
        WindowsTerminal,
        Rio,
    }

    internal static bool OpenWithGhostty(IReadOnlyList<string> folderPaths, bool elevated = false) =>
        OpenTerminalBatch(folderPaths, null, elevated, TerminalKind.Ghostty);

    internal static bool OpenWithWindowsTerminal(IReadOnlyList<string> folderPaths, bool elevated = false) =>
        OpenTerminalBatch(folderPaths, null, elevated, TerminalKind.WindowsTerminal);

    internal static bool OpenWithRio(IReadOnlyList<string> folderPaths, bool elevated = false) =>
        OpenTerminalBatch(folderPaths, null, elevated, TerminalKind.Rio);

    internal static bool OpenWithCodexResume(IReadOnlyList<string> folderPaths, bool elevated = false) =>
        OpenTerminalBatch(folderPaths, "codext resume", elevated);

    internal static bool OpenWithAgy(IReadOnlyList<string> folderPaths, bool elevated = false) =>
        OpenTerminalBatch(folderPaths, "agy --dangerously-skip-permissions", elevated);

    internal sealed record TerminalTabSpec(string WorkingDirectory, string? Command);

    internal static bool OpenTerminalBatch(
        IReadOnlyList<string> folderPaths,
        string? command = null,
        bool elevated = false,
        TerminalKind terminalKind = TerminalKind.Default)
    {
        if (folderPaths == null || folderPaths.Count == 0)
            return false;

        if (command != null && string.IsNullOrWhiteSpace(command))
            return false;

        var validDirs = folderPaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validDirs.Count == 0)
            return false;

        var tabs = validDirs.Select(d => new TerminalTabSpec(d, command)).ToList();
        return OpenTerminalTabsBatch(tabs, elevated, terminalKind);
    }

    internal static bool OpenTerminalTabsBatch(
        IReadOnlyList<TerminalTabSpec> tabs,
        bool elevated = false,
        TerminalKind terminalKind = TerminalKind.Default)
    {
        if (tabs == null || tabs.Count == 0)
            return false;

        try
        {
            if (terminalKind is TerminalKind.Default or TerminalKind.Ghostty)
            {
                var ghostty = ResolveGhosttyPath();
                if (!string.IsNullOrEmpty(ghostty))
                    return OpenWithGhostty(ghostty, tabs, elevated);
                if (terminalKind == TerminalKind.Ghostty)
                    return false;
            }

            if (terminalKind is TerminalKind.Default or TerminalKind.WindowsTerminal)
            {
                var wt = ResolveWindowsTerminalPath();
                if (!string.IsNullOrEmpty(wt))
                    return OpenWithWindowsTerminal(wt, tabs, elevated);
                if (terminalKind == TerminalKind.WindowsTerminal)
                    return false;
            }

            if (terminalKind is TerminalKind.Default or TerminalKind.Rio)
            {
                var rio = ResolveRioPath();
                if (!string.IsNullOrEmpty(rio))
                    return OpenWithRio(rio, tabs, elevated);
                if (terminalKind == TerminalKind.Rio)
                    return false;
            }

            if (terminalKind != TerminalKind.Default)
                return false;

            return OpenWithPowerShellFallback(tabs, elevated);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"OpenTerminalTabsBatch failed: {ex.Message}");
            return false;
        }
    }

    private static bool OpenWithGhostty(
        string ghosttyPath,
        IReadOnlyList<TerminalTabSpec> tabs,
        bool elevated)
    {
        foreach (var tab in tabs)
        {
            var arguments = BuildGhosttyArguments(tab);

            if (elevated)
            {
                var elevatedStartInfo = new ProcessStartInfo
                {
                    FileName = ghosttyPath,
                    Arguments = arguments,
                    WorkingDirectory = tab.WorkingDirectory,
                    UseShellExecute = true,
                    Verb = "runas",
                };
                try
                {
                    Process.Start(elevatedStartInfo);
                }
                catch (Exception ex)
                {
                    ClipboardDiagnosticsLog.Write($"Ghostty elevated launch cancelled or failed: {ex.Message}");
                    return false;
                }
                continue;
            }

            if (ProcessElevation.IsCurrentProcessElevated())
            {
                if (Services.ExplorerShellLauncher.TryExecute(
                        ghosttyPath,
                        arguments,
                        tab.WorkingDirectory,
                        hidden: false))
                {
                    continue;
                }

                ClipboardDiagnosticsLog.Write("Explorer shell launch for ordinary Ghostty failed; elevated fallback suppressed");
                return false;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = ghosttyPath,
                Arguments = arguments,
                WorkingDirectory = tab.WorkingDirectory,
                UseShellExecute = false,
            };
            Process.Start(startInfo);
        }

        return true;
    }

    internal static string BuildGhosttyArguments(TerminalTabSpec tab)
    {
        // Double a trailing backslash before the closing Windows argument quote (e.g. C:\).
        var directory = tab.WorkingDirectory.TrimEnd('\\');
        var trailingBackslashes = tab.WorkingDirectory.Length - directory.Length;
        var arguments = $"--working-directory=\"{directory}{new string('\\', trailingBackslashes * 2)}\"";
        if (!string.IsNullOrWhiteSpace(tab.Command))
        {
            // The Windows Ghostty shell integration injects its own -Command before ours,
            // swallowing the requested command. Disable injection only for command launches.
            // Encoding also preserves literal paths through Ghostty's command-line parsing.
            var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(tab.Command));
            arguments += $" --shell-integration=none -e pwsh -NoLogo -NoExit -EncodedCommand {encodedCommand}";
        }
        return arguments;
    }

    private static bool OpenWithRio(string rioPath, IReadOnlyList<TerminalTabSpec> tabs, bool elevated)
    {
        var firstTab = tabs[0];
        string arguments;
        if (string.IsNullOrWhiteSpace(firstTab.Command))
        {
            arguments = $"-w \"{firstTab.WorkingDirectory}\"";
        }
        else
        {
            var escapedCommand = firstTab.Command.Replace("\"", "\\\"");
            arguments = $"-w \"{firstTab.WorkingDirectory}\" -e pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"";
        }

        HashSet<int> existingPids;
        try
        {
            existingPids = Process.GetProcessesByName("rio").Select(p => p.Id).ToHashSet();
        }
        catch
        {
            existingPids = [];
        }

        Process? process = null;
        if (elevated)
        {
            var psi = new ProcessStartInfo
            {
                FileName = rioPath,
                Arguments = arguments,
                WorkingDirectory = firstTab.WorkingDirectory,
                UseShellExecute = true,
                Verb = "runas",
            };
            try
            {
                process = Process.Start(psi);
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write($"Rio elevated launch cancelled or failed: {ex.Message}");
                return false;
            }
        }
        else
        {
            // Default: Non-Admin.
            // If current process is elevated, we MUST launch unelevated to avoid inheriting admin rights.
            if (ProcessElevation.IsCurrentProcessElevated())
            {
                if (!Services.ExplorerShellLauncher.TryExecute(
                    rioPath,
                    arguments,
                    firstTab.WorkingDirectory,
                    hidden: false))
                {
                    ClipboardDiagnosticsLog.Write("Explorer shell launch for ordinary Rio failed; elevated fallback suppressed");
                    return false;
                }
            }
            else
            {
                var psi = new ProcessStartInfo
                {
                    FileName = rioPath,
                    Arguments = arguments,
                    WorkingDirectory = firstTab.WorkingDirectory,
                    UseShellExecute = false,
                };
                process = Process.Start(psi);
            }
        }

        if (tabs.Count == 1)
            return true;

        var launchedPid = process?.Id ?? 0;

        _ = Task.Run(async () =>
        {
            try
            {
                IntPtr rioHwnd = IntPtr.Zero;
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3500)
                {
                    if (process != null)
                    {
                        process.Refresh();
                        if (process.MainWindowHandle != IntPtr.Zero && Win32.IsWindow(process.MainWindowHandle))
                        {
                            rioHwnd = process.MainWindowHandle;
                            break;
                        }
                    }

                    if (launchedPid > 0)
                    {
                        rioHwnd = FindRioWindow(launchedPid);
                        if (rioHwnd != IntPtr.Zero)
                            break;
                    }
                    else
                    {
                        rioHwnd = FindNewRioWindow(existingPids);
                        if (rioHwnd != IntPtr.Zero)
                            break;
                    }

                    await Task.Delay(150);
                }

                if (rioHwnd == IntPtr.Zero)
                {
                    var fg = Win32.GetForegroundWindow();
                    Win32.GetWindowThreadProcessId(fg, out var fgPid);
                    if (launchedPid > 0 ? IsRioProcess(fgPid, launchedPid) : !existingPids.Contains((int)fgPid) && IsRioProcess(fgPid, 0))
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
                    var tabScript = string.IsNullOrWhiteSpace(tab.Command)
                        ? $"Set-Location -LiteralPath '{escapedDir}'\r"
                        : $"Set-Location -LiteralPath '{escapedDir}'; {tab.Command}\r";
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

    private static bool OpenWithWindowsTerminal(string wtPath, IReadOnlyList<TerminalTabSpec> tabs, bool elevated)
    {
        var args = new StringBuilder();
        for (int i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            if (i > 0)
                args.Append(" ; new-tab ");

            if (string.IsNullOrWhiteSpace(tab.Command))
            {
                args.Append($"-d \"{tab.WorkingDirectory}\"");
            }
            else
            {
                var escapedCommand = tab.Command.Replace("\"", "\\\"");
                args.Append($"-d \"{tab.WorkingDirectory}\" pwsh -NoLogo -NoExit -Command \"{escapedCommand}\"");
            }
        }

        var arguments = args.ToString();
        var workDir = tabs[0].WorkingDirectory;

        if (elevated)
        {
            var psi = new ProcessStartInfo
            {
                FileName = wtPath,
                Arguments = arguments,
                WorkingDirectory = workDir,
                UseShellExecute = true,
                Verb = "runas",
            };
            try
            {
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write($"Windows Terminal elevated launch failed: {ex.Message}");
                return false;
            }
        }

        if (ProcessElevation.IsCurrentProcessElevated())
        {
            if (Services.ExplorerShellLauncher.TryExecute(wtPath, arguments, workDir, hidden: false))
                return true;
            ClipboardDiagnosticsLog.Write("Explorer shell launch for ordinary Windows Terminal failed; elevated fallback suppressed");
            return false;
        }

        var fallbackPsi = new ProcessStartInfo
        {
            FileName = wtPath,
            Arguments = arguments,
            WorkingDirectory = workDir,
            UseShellExecute = true,
        };
        Process.Start(fallbackPsi);
        return true;
    }

    private static bool OpenWithPowerShellFallback(IReadOnlyList<TerminalTabSpec> tabs, bool elevated)
    {
        foreach (var tab in tabs)
        {
            var arguments = string.IsNullOrWhiteSpace(tab.Command)
                ? "-NoLogo"
                : $"-NoLogo -NoExit -Command \"{tab.Command}\"";

            if (elevated)
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "pwsh.exe",
                    Arguments = arguments,
                    WorkingDirectory = tab.WorkingDirectory,
                    UseShellExecute = true,
                    Verb = "runas",
                };
                try
                {
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    ClipboardDiagnosticsLog.Write($"PowerShell elevated launch failed: {ex.Message}");
                    return false;
                }
            }
            else
            {
                if (ProcessElevation.IsCurrentProcessElevated())
                {
                    if (Services.ExplorerShellLauncher.TryExecute("pwsh.exe", arguments, tab.WorkingDirectory, hidden: false))
                        continue;
                    ClipboardDiagnosticsLog.Write("Explorer shell launch for ordinary PowerShell failed; elevated fallback suppressed");
                    return false;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = "pwsh.exe",
                    Arguments = arguments,
                    WorkingDirectory = tab.WorkingDirectory,
                    UseShellExecute = true,
                };
                Process.Start(psi);
            }
        }
        return true;
    }

    private static bool StartNormally(ProcessStartInfo startInfo)
    {
        if (ProcessElevation.IsCurrentProcessElevated())
        {
            var workingDirectory = string.IsNullOrWhiteSpace(startInfo.WorkingDirectory)
                ? Environment.CurrentDirectory
                : startInfo.WorkingDirectory;
            return Services.ExplorerShellLauncher.TryExecute(
                startInfo.FileName,
                startInfo.Arguments,
                workingDirectory,
                hidden: false);
        }

        Process.Start(startInfo);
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

    private static IntPtr FindNewRioWindow(HashSet<int> existingPids)
    {
        IntPtr found = IntPtr.Zero;
        Win32.EnumWindows((hwnd, lParam) =>
        {
            if (!Win32.IsWindowVisible(hwnd)) return true;
            Win32.GetWindowThreadProcessId(hwnd, out var pid);
            if (!existingPids.Contains((int)pid) && IsRioProcess(pid, 0))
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
        if (launchedPid > 0 && pid == (uint)launchedPid) return true;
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
