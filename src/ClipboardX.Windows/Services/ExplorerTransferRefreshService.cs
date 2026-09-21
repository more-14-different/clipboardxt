using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ClipboardManager.Services;

/// <summary>
/// Notifies the Shell about folders touched by a ClipboardX transfer and explicitly
/// refreshes any open Explorer views that show those folders (or the invoking frame).
/// </summary>
internal static class ExplorerTransferRefreshService
{
    private const uint ShcneUpdateDir = 0x00001000;
    private const uint ShcnfPathW = 0x0005;
    private const uint ShcnfFlushNoWait = 0x2000;

    internal static void RefreshAfterTransfer(
        IntPtr sourceWindow,
        IEnumerable<string> sourcePaths,
        IEnumerable<string> destinationFolders)
    {
        try
        {
            var affectedFolders = BuildAffectedFolders(sourcePaths, destinationFolders);
            foreach (var folder in affectedFolders)
                SHChangeNotify(ShcneUpdateDir, ShcnfPathW | ShcnfFlushNoWait, folder, null);

            var refreshedViews = RefreshOpenExplorerViews(sourceWindow, affectedFolders);
            ClipboardDiagnosticsLog.Write(
                $"explorer refresh after transfer folders={affectedFolders.Count} views={refreshedViews}");
        }
        catch (Exception ex)
        {
            // Refresh is best-effort and must never hide the real transfer result.
            ClipboardDiagnosticsLog.Write($"explorer refresh after transfer failed: {ex}");
        }
    }

    internal static IReadOnlyList<string> BuildAffectedFolders(
        IEnumerable<string> sourcePaths,
        IEnumerable<string> destinationFolders)
    {
        var folders = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sourcePath in sourcePaths)
        {
            var normalizedSource = TryNormalizePath(sourcePath);
            if (normalizedSource == null) continue;
            AddFolder(Path.GetDirectoryName(normalizedSource));
        }

        foreach (var destinationFolder in destinationFolders)
            AddFolder(destinationFolder);

        return folders;

        void AddFolder(string? folder)
        {
            var normalized = TryNormalizePath(folder);
            if (normalized != null && seen.Add(normalized))
                folders.Add(normalized);
        }
    }

    internal static bool IsAffectedFolder(
        string? windowFolder,
        IReadOnlyList<string> affectedFolders)
    {
        var normalized = TryNormalizePath(windowFolder);
        return normalized != null
               && affectedFolders.Any(folder =>
                   string.Equals(normalized, folder, StringComparison.OrdinalIgnoreCase));
    }

    private static int RefreshOpenExplorerViews(
        IntPtr sourceWindow,
        IReadOnlyList<string> affectedFolders)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        object? shell = null;
        object? windows = null;
        var refreshed = 0;
        try
        {
            if (shellType == null) return 0;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return 0;
            windows = GetShellWindows(shell);
            if (windows == null) return 0;

            var windowsType = windows.GetType();
            var count = Convert.ToInt32(windowsType.InvokeMember(
                "Count",
                BindingFlags.GetProperty,
                null,
                windows,
                null));
            for (var index = 0; index < count; index++)
            {
                object? window = null;
                try
                {
                    window = windowsType.InvokeMember(
                        "Item",
                        BindingFlags.InvokeMethod,
                        null,
                        windows,
                        [index]);
                    if (window == null) continue;

                    var matchesSource = WindowsMatch(sourceWindow, ReadWindowHandle(window));
                    if (!matchesSource && !IsAffectedFolder(ReadWindowPath(window), affectedFolders))
                        continue;

                    window.GetType().InvokeMember(
                        "Refresh",
                        BindingFlags.InvokeMethod,
                        null,
                        window,
                        null);
                    refreshed++;
                }
                catch
                {
                    // ShellWindows can contain stale entries; continue refreshing the rest.
                }
                finally
                {
                    ReleaseComObject(window);
                }
            }
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"explorer refresh enumeration failed: {ex}");
        }
        finally
        {
            ReleaseComObject(windows);
            ReleaseComObject(shell);
        }

        return refreshed;
    }

    private static object? GetShellWindows(object shell)
    {
        foreach (var flags in new[] { BindingFlags.InvokeMethod, BindingFlags.GetProperty })
        {
            try
            {
                return shell.GetType().InvokeMember("Windows", flags, null, shell, null);
            }
            catch
            {
                // Some Shell.Application versions expose Windows using the other form.
            }
        }

        return null;
    }

    private static bool WindowsMatch(IntPtr sourceWindow, IntPtr shellWindow)
    {
        if (sourceWindow == IntPtr.Zero || shellWindow == IntPtr.Zero) return false;
        if (sourceWindow == shellWindow) return true;
        return Win32.GetAncestor(sourceWindow, Win32.GA_ROOT) == shellWindow
               || Win32.GetAncestor(shellWindow, Win32.GA_ROOT) == sourceWindow
               || Win32.IsChild(sourceWindow, shellWindow)
               || Win32.IsChild(shellWindow, sourceWindow);
    }

    private static IntPtr ReadWindowHandle(object window)
    {
        foreach (var propertyName in new[] { "HWND", "Hwnd" })
        {
            try
            {
                var value = window.GetType().InvokeMember(
                    propertyName,
                    BindingFlags.GetProperty | BindingFlags.IgnoreCase,
                    null,
                    window,
                    null);
                if (value is IntPtr handle) return handle;
                if (value != null)
                    return new IntPtr(Convert.ToInt64(
                        value,
                        System.Globalization.CultureInfo.InvariantCulture));
            }
            catch
            {
                // Try the alternate spelling.
            }
        }

        return IntPtr.Zero;
    }

    private static string? ReadWindowPath(object window)
    {
        object? document = null;
        object? folder = null;
        object? self = null;
        try
        {
            document = window.GetType().InvokeMember(
                "Document", BindingFlags.GetProperty, null, window, null);
            if (document == null) return null;
            folder = document.GetType().InvokeMember(
                "Folder", BindingFlags.GetProperty, null, document, null);
            if (folder == null) return null;
            self = folder.GetType().InvokeMember(
                "Self", BindingFlags.GetProperty, null, folder, null);
            return self?.GetType().InvokeMember(
                "Path", BindingFlags.GetProperty, null, self, null)?.ToString();
        }
        catch
        {
            return null;
        }
        finally
        {
            ReleaseComObject(self);
            ReleaseComObject(folder);
            ReleaseComObject(document);
        }
    }

    private static string? TryNormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(path.Trim().Trim('"')));
        }
        catch
        {
            return null;
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value == null || !Marshal.IsComObject(value)) return;
        try { Marshal.FinalReleaseComObject(value); } catch { }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(
        uint eventId,
        uint flags,
        [MarshalAs(UnmanagedType.LPWStr)] string item1,
        [MarshalAs(UnmanagedType.LPWStr)] string? item2);
}
