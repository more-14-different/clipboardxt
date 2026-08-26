using System.Reflection;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;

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
            IReadOnlyList<string> ReadLegacySelection()
            {
                var legacyResult = new List<string>();
                ReadDesktopSelectedItems(
                    legacyResult,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                return legacyResult;
            }

            IReadOnlyList<string> ReadClipboardSelection()
            {
                var clipboardResult = new List<string>();
                ReadSelectionThroughClipboardFallback(
                    root,
                    clipboardResult,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                return clipboardResult;
            }

            var strategy = new DesktopSelectionCaptureStrategy(
                new DesktopShellSelectionReader(new DesktopShellSelectionSourceProvider()).Read,
                ReadLegacySelection,
                ReadClipboardSelection);
            var desktopSelection = strategy.Capture();
            ClipboardDiagnosticsLog.Write(
                $"explorer selection collect source=desktop count={desktopSelection.Count}");
            return desktopSelection;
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

        if (result.Count == 0)
            ReadSelectionThroughClipboardFallback(root, result, seen);
        return result;
    }

    internal static bool IsDesktopHostClass(string? windowClass) =>
        ExplorerWindowClassifier.IsDesktopHost(windowClass);

    internal static bool IsExplorerHostClass(string? windowClass) =>
        ExplorerWindowClassifier.IsExplorerHost(windowClass);

    /// <summary>
    /// Shell.Application 在 Win11 多标签、Explorer 权限不同或 COM 视图切换期间会偶发返回空选区。
    /// 仅在 COM 路径失败时，向仍在前台的同一 Explorer 窗口发送 Ctrl+C，读取 CF_HDROP，
    /// 然后在剪贴板未被其他程序再次改动的前提下恢复原数据对象。
    /// </summary>
    private static void ReadSelectionThroughClipboardFallback(
        IntPtr sourceRoot,
        List<string> result,
        HashSet<string> seen)
    {
        if (!CanSendCopyToExplorer(sourceRoot))
        {
            ClipboardDiagnosticsLog.Write(
                $"explorer selection clipboard fallback skipped source=0x{sourceRoot.ToInt64():X} reason=not_foreground_explorer");
            return;
        }

        System.Windows.IDataObject? backup = null;
        var backupCaptured = false;
        for (var attempt = 0; attempt < 4 && !backupCaptured; attempt++)
        {
            try
            {
                Win32.CloseClipboard();
                backup = System.Windows.Clipboard.GetDataObject();
                backupCaptured = true;
            }
            catch
            {
                if (attempt < 3) Thread.Sleep(25);
            }
        }
        if (!backupCaptured)
        {
            ClipboardDiagnosticsLog.Write(
                "explorer selection clipboard fallback skipped reason=backup_failed");
            return;
        }

        var initialSequence = Win32.GetClipboardSequenceNumber();
        uint temporarySequence = 0;
        ClipboardGate.Enter();
        try
        {
            // WM_HOTKEY 到达时 Ctrl/Alt 通常尚未完全弹起；先等待，避免把 Ctrl+C 污染成 Alt+Ctrl+C。
            Win32.WaitForModifiersReleased(450);
            if (IsAnyModifierDown())
            {
                ClipboardDiagnosticsLog.Write(
                    "explorer selection clipboard fallback aborted reason=modifier_still_down");
                return;
            }
            if (!CanSendCopyToExplorer(sourceRoot))
            {
                ClipboardDiagnosticsLog.Write(
                    "explorer selection clipboard fallback aborted reason=foreground_changed");
                return;
            }

            var inputs = new Win32.INPUT[4];
            inputs[0].type = Win32.INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = Win32.VK_CONTROL;
            inputs[1].type = Win32.INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = Win32.VK_C;
            inputs[2].type = Win32.INPUT_KEYBOARD;
            inputs[2].u.ki.wVk = Win32.VK_C;
            inputs[2].u.ki.dwFlags = Win32.KEYEVENTF_KEYUP;
            inputs[3].type = Win32.INPUT_KEYBOARD;
            inputs[3].u.ki.wVk = Win32.VK_CONTROL;
            inputs[3].u.ki.dwFlags = Win32.KEYEVENTF_KEYUP;
            if (Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>()) != inputs.Length)
            {
                ClipboardDiagnosticsLog.Write(
                    "explorer selection clipboard fallback failed reason=send_input");
                return;
            }

            for (var attempt = 0; attempt < 14; attempt++)
            {
                Thread.Sleep(attempt < 4 ? 25 : 45);
                var sequence = Win32.GetClipboardSequenceNumber();
                if (sequence == initialSequence) continue;
                temporarySequence = sequence;

                try
                {
                    Win32.CloseClipboard();
                    if (!System.Windows.Clipboard.ContainsFileDropList()) continue;
                    foreach (string? raw in System.Windows.Clipboard.GetFileDropList())
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(raw)) continue;
                            var full = Path.GetFullPath(raw);
                            if ((File.Exists(full) || Directory.Exists(full)) && seen.Add(full))
                                result.Add(full);
                        }
                        catch { /* 忽略虚拟 Shell 项或已消失的路径 */ }
                    }
                    if (result.Count > 0) break;
                }
                catch
                {
                    // Explorer 可能已更新序列号但尚未完成延迟渲染，继续短轮询。
                }
            }

            ClipboardDiagnosticsLog.Write(
                $"explorer selection clipboard fallback count={result.Count} seqChanged={temporarySequence != 0}");
        }
        finally
        {
            try
            {
                // 如果期间又有第三方写入，不覆盖用户的更新内容。
                if (temporarySequence != 0
                    && Win32.GetClipboardSequenceNumber() == temporarySequence)
                {
                    RestoreClipboard(backup);
                }
            }
            finally
            {
                ClipboardGate.Exit();
            }
        }
    }

    private static bool CanSendCopyToExplorer(IntPtr sourceRoot)
    {
        if (sourceRoot == IntPtr.Zero || !Win32.IsWindow(sourceRoot)) return false;
        if (!IsExplorerHostClass(Win32.GetWindowClassName(sourceRoot))) return false;

        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        var foregroundRoot = Win32.GetAncestor(foreground, Win32.GA_ROOT);
        if (foregroundRoot == IntPtr.Zero) foregroundRoot = foreground;
        return foregroundRoot == sourceRoot;
    }

    private static bool IsAnyModifierDown() =>
        (Win32.GetAsyncKeyState(Win32.VK_CONTROL) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(Win32.VK_MENU) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(Win32.VK_SHIFT) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(Win32.VK_LWIN) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(Win32.VK_RWIN) & 0x8000) != 0;

    private static void RestoreClipboard(System.Windows.IDataObject? backup)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Win32.CloseClipboard();
                if (backup != null)
                    System.Windows.Clipboard.SetDataObject(backup, true);
                else
                    System.Windows.Clipboard.Clear();
                ClipboardDiagnosticsLog.Write(
                    $"explorer selection clipboard restored attempt={attempt + 1}");
                return;
            }
            catch (Exception ex)
            {
                if (attempt == 4)
                {
                    ClipboardDiagnosticsLog.Write(
                        $"explorer selection clipboard restore failed: {ex.GetType().Name}: {ex.Message}");
                    return;
                }
                Thread.Sleep(35);
            }
        }
    }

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
