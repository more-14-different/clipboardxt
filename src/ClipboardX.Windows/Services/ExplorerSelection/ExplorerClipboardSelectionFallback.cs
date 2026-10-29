using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClipboardManager.Services;

/// <summary>
/// 最后兼容路径：向仍在前台的 Explorer 发送 Ctrl+C，读取 CF_HDROP，并恢复原剪贴板。
/// </summary>
internal static class ExplorerClipboardSelectionFallback
{
    internal static IReadOnlyList<string> Read(IntPtr sourceRoot)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!CanSendCopyToSelectionHost(sourceRoot))
        {
            ClipboardDiagnosticsLog.Write(
                $"file selection clipboard fallback skipped source=0x{sourceRoot.ToInt64():X} reason=not_foreground_selection_host");
            return result;
        }

        using var externalCaptureGate = FileTransferCaptureGateClient.TryOpen();
        if (externalCaptureGate == null)
            ClipboardDiagnosticsLog.Write(
                "explorer selection external clipboard gate unavailable");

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
            return result;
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
                return result;
            }
            if (!CanSendCopyToSelectionHost(sourceRoot))
            {
                ClipboardDiagnosticsLog.Write(
                    "explorer selection clipboard fallback aborted reason=foreground_changed");
                return result;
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
                return result;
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
                            var fullPath = Path.GetFullPath(raw);
                            if ((File.Exists(fullPath) || Directory.Exists(fullPath)) && seen.Add(fullPath))
                                result.Add(fullPath);
                        }
                        catch
                        {
                            // Virtual Shell items and disappeared paths are not file sources.
                        }
                    }
                    if (result.Count > 0) break;
                }
                catch
                {
                    // Explorer may update the sequence before delayed rendering is ready.
                }
            }

            ClipboardDiagnosticsLog.Write(
                $"explorer selection clipboard fallback count={result.Count} seqChanged={temporarySequence != 0}");
        }
        finally
        {
            try
            {
                // Do not overwrite a third-party clipboard update that arrived during capture.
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

        return result;
    }

    private static bool CanSendCopyToSelectionHost(IntPtr sourceRoot)
    {
        if (sourceRoot == IntPtr.Zero || !Win32.IsWindow(sourceRoot)) return false;
        if (!ExplorerWindowClassifier.IsFileSelectionHost(Win32.GetWindowClassName(sourceRoot))) return false;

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
                {
                    // The backup can be a foreign delayed-rendering OLE object. Asking WPF
                    // to persist it (copy=true) calls OleFlushClipboard and may synchronously
                    // block the hotkey/UI thread for five seconds. ClipboardX stays alive as
                    // the clipboard owner, so non-persistent restoration preserves the data
                    // without forcing every foreign format to render before the picker opens.
                    System.Windows.Clipboard.SetDataObject(backup, false);
                }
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
}
