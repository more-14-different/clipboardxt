using System.Reflection;
using System.Runtime.InteropServices;
using System.IO;

namespace ClipboardManager.Services;

/// <summary>从指定 Explorer 窗口的 Shell 视图读取当前多选文件/文件夹。</summary>
internal static class ExplorerSelectionCollector
{
    internal static IReadOnlyList<string> Collect(IntPtr foregroundHwnd)
    {
        var root = foregroundHwnd == IntPtr.Zero
            ? IntPtr.Zero
            : Win32.GetAncestor(foregroundHwnd, Win32.GA_ROOT);
        if (root == IntPtr.Zero) root = foregroundHwnd;
        if (root == IntPtr.Zero) return [];

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (IsDesktopHostClass(Win32.GetWindowClassName(foregroundHwnd))
            || IsDesktopHostClass(Win32.GetWindowClassName(root)))
        {
            ReadDesktopSelectedItems(result, seen);
            ClipboardDiagnosticsLog.Write(
                $"explorer selection collect source=desktop count={result.Count}");
            return result;
        }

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
            for (var i = 0; i < count; i++)
            {
                object? window = null;
                try
                {
                    window = Invoke(windows, "Item", BindingFlags.InvokeMethod, i);
                    if (window == null || !MatchesWindow(root, ReadHwnd(window))) continue;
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
            ClipboardDiagnosticsLog.Write($"explorer selection collect failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Release(windows);
            Release(shell);
        }
        return result;
    }

    internal static bool IsDesktopHostClass(string? windowClass) =>
        string.Equals(windowClass, "Progman", StringComparison.OrdinalIgnoreCase)
        || string.Equals(windowClass, "WorkerW", StringComparison.OrdinalIgnoreCase);

    private static void ReadDesktopSelectedItems(List<string> result, HashSet<string> seen)
    {
        object? desktopView = null;
        try
        {
            if (!ExplorerShellLauncher.TryGetDesktopFolderView(out desktopView)
                || desktopView == null)
                return;
            ReadSelectedItemsFromDocument(desktopView, result, seen);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop selection failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Release(desktopView);
        }
    }

    private static void ReadSelectedItems(object window, List<string> result, HashSet<string> seen)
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
            for (var i = 0; i < count; i++)
            {
                object? item = null;
                try
                {
                    item = Invoke(selected, "Item", BindingFlags.InvokeMethod, i);
                    var raw = item == null ? null : Invoke(item, "Path", BindingFlags.GetProperty)?.ToString();
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var full = Path.GetFullPath(raw);
                    if ((File.Exists(full) || Directory.Exists(full)) && seen.Add(full)) result.Add(full);
                }
                catch { /* 跳过虚拟 Shell 项目 */ }
                finally { Release(item); }
            }
        }
        finally
        {
            Release(selected);
        }
    }

    private static bool MatchesWindow(IntPtr root, IntPtr shellWindow)
    {
        if (shellWindow == IntPtr.Zero) return false;
        if (shellWindow == root) return true;
        return Win32.GetAncestor(shellWindow, Win32.GA_ROOT) == root
               || Win32.IsChild(root, shellWindow)
               || Win32.IsChild(shellWindow, root);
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

    private static object? Invoke(object target, string name, BindingFlags flags, params object[] args) =>
        target.GetType().InvokeMember(name, flags, null, target, args.Length == 0 ? null : args);

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            try { Marshal.FinalReleaseComObject(value); } catch { }
    }
}
