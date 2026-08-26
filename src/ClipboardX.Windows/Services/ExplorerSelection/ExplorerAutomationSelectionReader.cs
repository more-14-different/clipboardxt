using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ClipboardManager.Services;

/// <summary>通过 Shell Automation 读取 Explorer 或桌面文件夹视图的当前选区。</summary>
internal static class ExplorerAutomationSelectionReader
{
    internal static IReadOnlyList<string> Read(IntPtr sourceRoot)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Type? shellType = Type.GetTypeFromProgID("Shell.Application");
        object? shell = null;
        object? windows = null;
        try
        {
            if (shellType == null) return result;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return result;
            windows = Invoke(shell, "Windows", BindingFlags.InvokeMethod)
                      ?? Invoke(shell, "Windows", BindingFlags.GetProperty);
            if (windows == null) return result;
            var count = Convert.ToInt32(Invoke(windows, "Count", BindingFlags.GetProperty));
            for (var index = 0; index < count; index++)
            {
                object? window = null;
                try
                {
                    window = Invoke(windows, "Item", BindingFlags.InvokeMethod, index);
                    if (window == null || !MatchesWindow(sourceRoot, ReadHwnd(window))) continue;
                    ReadSelectedItems(window, result, seen);
                    if (result.Count > 0) break;
                }
                finally
                {
                    Release(window);
                }
            }
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"explorer selection automation failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Release(windows);
            Release(shell);
        }

        return result;
    }

    internal static IReadOnlyList<string> ReadDesktopLegacy()
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object? desktopView = null;
        try
        {
            if (!ExplorerShellLauncher.TryGetDesktopFolderView(out desktopView)
                || desktopView == null)
                return result;
            ReadSelectedItemsFromDocument(desktopView, result, seen);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop automation selection failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Release(desktopView);
        }

        return result;
    }

    private static void ReadSelectedItems(
        object window,
        List<string> result,
        HashSet<string> seen)
    {
        object? document = null;
        try
        {
            document = Invoke(window, "Document", BindingFlags.GetProperty);
            if (document == null) return;
            ReadSelectedItemsFromDocument(document, result, seen);
        }
        finally
        {
            Release(document);
        }
    }

    private static void ReadSelectedItemsFromDocument(
        object document,
        List<string> result,
        HashSet<string> seen)
    {
        object? selected = null;
        try
        {
            selected = Invoke(document, "SelectedItems", BindingFlags.InvokeMethod)
                       ?? Invoke(document, "SelectedItems", BindingFlags.GetProperty);
            if (selected == null) return;
            var count = Convert.ToInt32(Invoke(selected, "Count", BindingFlags.GetProperty));
            for (var index = 0; index < count; index++)
            {
                object? item = null;
                try
                {
                    item = Invoke(selected, "Item", BindingFlags.InvokeMethod, index);
                    var raw = item == null
                        ? null
                        : Invoke(item, "Path", BindingFlags.GetProperty)?.ToString();
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var fullPath = Path.GetFullPath(raw);
                    if ((File.Exists(fullPath) || Directory.Exists(fullPath)) && seen.Add(fullPath))
                        result.Add(fullPath);
                }
                catch
                {
                    // Virtual Shell items are not valid file transfer sources.
                }
                finally
                {
                    Release(item);
                }
            }
        }
        finally
        {
            Release(selected);
        }
    }

    private static bool MatchesWindow(IntPtr sourceRoot, IntPtr shellWindow)
    {
        if (shellWindow == IntPtr.Zero) return false;
        if (shellWindow == sourceRoot) return true;
        return Win32.GetAncestor(shellWindow, Win32.GA_ROOT) == sourceRoot
               || Win32.IsChild(sourceRoot, shellWindow)
               || Win32.IsChild(shellWindow, sourceRoot);
    }

    private static IntPtr ReadHwnd(object window)
    {
        foreach (var name in new[] { "HWND", "Hwnd" })
        {
            try
            {
                var value = Invoke(window, name, BindingFlags.GetProperty | BindingFlags.IgnoreCase);
                if (value != null) return new IntPtr(Convert.ToInt64(value));
            }
            catch { }
        }
        return IntPtr.Zero;
    }

    private static object? Invoke(
        object target,
        string name,
        BindingFlags flags,
        params object[] args) =>
        target.GetType().InvokeMember(name, flags, null, target, args.Length == 0 ? null : args);

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            try { Marshal.FinalReleaseComObject(value); } catch { }
    }
}
