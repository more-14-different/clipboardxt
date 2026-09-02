using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace ClipboardManager;

internal static partial class FileDialogJumpHelper
{
    private static bool ActivateDialog(IntPtr dialogHwnd)
    {
        var dialogThreadId = Win32.GetWindowThreadProcessId(dialogHwnd, out _);
        if (dialogThreadId == 0) return false;
        var currentThreadId = Win32.GetCurrentThreadId();
        Win32.AttachThreadInput(currentThreadId, dialogThreadId, true);
        try
        {
            var activated = Win32.SetForegroundWindow(dialogHwnd);
            return AddressBarFallbackPolicy.CanSendKeyboardInput(
                activated,
                IsTargetDialogForeground(dialogHwnd));
        }
        finally { Win32.AttachThreadInput(currentThreadId, dialogThreadId, false); }
    }

    /// <summary>聚焦 ReBarWindow32 后用 F4 打开地址输入框，再填入路径。</summary>
    private static bool TryNavigateReBarF4AddressEdit(
        IntPtr dialogHwnd,
        string folderWithSlash,
        IntPtr skipEditHwnd)
    {
        var rebar = FindFirstHwndByClass(dialogHwnd, "ReBarWindow32");
        if (rebar == IntPtr.Zero) return false;
        if (!ActivateDialog(dialogHwnd)) return false;

        var dialogThreadId = Win32.GetWindowThreadProcessId(dialogHwnd, out _);
        var currentThreadId = Win32.GetCurrentThreadId();

        Win32.AttachThreadInput(currentThreadId, dialogThreadId, true);
        try
        {
            Thread.Sleep(50);
            Win32.SetFocus(rebar);
            Thread.Sleep(40);
            if (!IsTargetDialogForeground(dialogHwnd)) return false;
            SendF4();
            Thread.Sleep(100);

            for (var i = 0; i < 45; i++)
            {
                var focused = Win32.GetFocus();
                var className = focused != IntPtr.Zero
                    ? Win32.GetWindowClassName(focused)
                    : "";
                if (focused != IntPtr.Zero
                    && focused != skipEditHwnd
                    && IsWin32PathInputClass(className))
                {
                    if (!IsSafeAddressControl(dialogHwnd, focused, className))
                        return false;

                    if (TryWpsFillEditWithFolderAndEnter(dialogHwnd, focused, folderWithSlash))
                        return true;
                }
                Thread.Sleep(15);
            }
        }
        finally
        {
            Win32.AttachThreadInput(currentThreadId, dialogThreadId, false);
        }

        return false;
    }

    private static IntPtr FindFirstHwndByClass(IntPtr root, string className)
    {
        var found = IntPtr.Zero;
        void Walk(IntPtr window)
        {
            if (found != IntPtr.Zero) return;
            if (string.Equals(
                    Win32.GetWindowClassName(window),
                    className,
                    StringComparison.OrdinalIgnoreCase))
            {
                found = window;
                return;
            }
            Win32.EnumChildWindows(window, (child, _) =>
            {
                Walk(child);
                return true;
            }, IntPtr.Zero);
        }
        Walk(root);
        return found;
    }

    /// <summary>取屏幕上最靠下的路径类输入控件，通常为文件名或底部路径框。</summary>
    private static IntPtr FindBottomMostPathInputHwnd(IntPtr root)
    {
        var best = IntPtr.Zero;
        var bestBottom = int.MinValue;
        void Walk(IntPtr window)
        {
            var windowClass = Win32.GetWindowClassName(window);
            if (IsWin32PathInputClass(windowClass)
                && Win32.GetWindowRect(window, out var rectangle)
                && rectangle.Bottom >= bestBottom)
            {
                bestBottom = rectangle.Bottom;
                best = window;
            }
            Win32.EnumChildWindows(window, (child, _) =>
            {
                Walk(child);
                return true;
            }, IntPtr.Zero);
        }
        Walk(root);
        return best;
    }

    private static bool IsWin32PathInputClass(string windowClass)
    {
        if (string.Equals(windowClass, "Edit", StringComparison.OrdinalIgnoreCase)) return true;
        if (windowClass.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(windowClass, "RICHEDIT50W", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryNavigateSysListViewStyle(IntPtr dialogHwnd, string folderPath)
    {
        if (!Directory.Exists(folderPath)) return false;
        var normalized = Path.GetFullPath(folderPath);
        var folderWithSlash = normalized.TrimEnd('\\') + "\\";

        var edit = FindFirstEditControl(dialogHwnd);
        if (edit == IntPtr.Zero) return false;

        if (!ActivateDialog(dialogHwnd)) return false;
        Thread.Sleep(40);

        if (!TryReadWin32EditText(edit, out var oldText)) return false;
        var wrotePath = false;
        try
        {
            wrotePath = true;
            if (!TrySetWin32EditTextWithReadback(edit, folderWithSlash)) return false;
            Win32.SetFocus(edit);
            Thread.Sleep(30);
            if (!IsExpectedTargetFocus(dialogHwnd, edit)) return false;
            SendEnter();
            Thread.Sleep(80);
            return true;
        }
        finally
        {
            if (wrotePath)
                TrySetWin32EditTextWithReadback(edit, oldText);
        }
    }

    private static IntPtr FindFirstEditControl(IntPtr root)
    {
        var found = IntPtr.Zero;
        void Walk(IntPtr window)
        {
            if (found != IntPtr.Zero) return;
            if (string.Equals(Win32.GetWindowClassName(window), "Edit", StringComparison.Ordinal))
            {
                found = window;
                return;
            }
            Win32.EnumChildWindows(window, (child, _) =>
            {
                Walk(child);
                return true;
            }, IntPtr.Zero);
        }
        Walk(root);
        return found;
    }

    private static bool TryNavigateAddressBarStyle(IntPtr dialogHwnd, string folderPath)
    {
        if (!Directory.Exists(folderPath)) return false;
        var normalized = Path.GetFullPath(folderPath);

        if (!ActivateDialog(dialogHwnd)) return false;
        Thread.Sleep(60);

        var folderWithSlash = normalized.TrimEnd('\\', '/') + "\\";
        var bottomEdit = FindBottomMostPathInputHwnd(dialogHwnd);
        if (TryNavigateReBarF4AddressEdit(dialogHwnd, folderWithSlash, bottomEdit))
            return true;

        if (!IsTargetDialogForeground(dialogHwnd)) return false;
        SendCtrlL();
        Thread.Sleep(140);

        if (!TryGetSafeFocusedAddressControl(dialogHwnd, out var focused, out var className))
            return false;

        if (string.Equals(className, "Edit", StringComparison.OrdinalIgnoreCase))
        {
            if (!IsExpectedSafeAddressControl(dialogHwnd, focused))
                return false;
            if (!TrySetWin32EditTextWithReadback(focused, normalized))
                return false;
            Thread.Sleep(40);
            if (!IsExpectedSafeAddressControl(dialogHwnd, focused)) return false;
            SendEnter();
            return true;
        }

        if (!TrySetFocusedAddressValue(focused, normalized))
        {
            if (!IsExpectedSafeAddressControl(dialogHwnd, focused)) return false;
            SendCtrlA();
            Thread.Sleep(30);
            if (!IsExpectedSafeAddressControl(dialogHwnd, focused)) return false;
            SendUnicodeString(normalized);
        }
        Thread.Sleep(30);
        if (!IsExpectedSafeAddressControl(dialogHwnd, focused)) return false;
        SendEnter();
        return true;
    }

    private static bool TryGetSafeFocusedAddressControl(
        IntPtr dialogHwnd,
        out IntPtr focused,
        out string className)
    {
        focused = IntPtr.Zero;
        className = "";
        var dialogThreadId = Win32.GetWindowThreadProcessId(dialogHwnd, out _);
        if (dialogThreadId == 0)
            return false;

        var threadInfo = new Win32.GUITHREADINFO
        {
            cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>(),
        };
        if (!Win32.GetGUIThreadInfo(dialogThreadId, ref threadInfo)
            || threadInfo.hwndFocus == IntPtr.Zero)
        {
            return false;
        }

        focused = threadInfo.hwndFocus;
        className = Win32.GetWindowClassName(focused);
        if (!IsSafeAddressControl(dialogHwnd, focused, className))
        {
            focused = IntPtr.Zero;
            className = "";
            return false;
        }

        return true;
    }

    private static bool IsSafeAddressControl(
        IntPtr dialogHwnd,
        IntPtr focused,
        string className)
    {
        var dialogRoot = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        var focusRoot = Win32.GetAncestor(focused, Win32.GA_ROOT);
        return dialogRoot != IntPtr.Zero
               && IsTargetDialogForeground(dialogHwnd)
               && focusRoot == dialogRoot
               && Win32.GetWindowRect(focused, out var focusRect)
               && Win32.GetWindowRect(dialogRoot, out var dialogRect)
               && AddressBarFallbackPolicy.IsSafeFocus(
                   belongsToDialog: true,
                   className,
                   focusRect.Top,
                   focusRect.Bottom,
                   dialogRect.Top,
                   dialogRect.Bottom);
    }

    private static bool IsExpectedSafeAddressControl(IntPtr dialogHwnd, IntPtr expectedFocus)
    {
        if (!IsExpectedTargetFocus(dialogHwnd, expectedFocus))
            return false;

        return IsSafeAddressControl(
            dialogHwnd,
            expectedFocus,
            Win32.GetWindowClassName(expectedFocus));
    }

    private static bool IsExpectedTargetFocus(IntPtr dialogHwnd, IntPtr expectedFocus)
    {
        var dialogThreadId = Win32.GetWindowThreadProcessId(dialogHwnd, out _);
        if (dialogThreadId == 0) return false;

        var threadInfo = new Win32.GUITHREADINFO
        {
            cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>(),
        };
        if (!Win32.GetGUIThreadInfo(dialogThreadId, ref threadInfo)
            || !AddressBarFallbackPolicy.IsExpectedAddressFocus(expectedFocus, threadInfo.hwndFocus))
        {
            return false;
        }

        var dialogRoot = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        return dialogRoot != IntPtr.Zero
               && Win32.GetAncestor(expectedFocus, Win32.GA_ROOT) == dialogRoot
               && IsTargetDialogForeground(dialogHwnd);
    }

    private static bool IsTargetDialogForeground(IntPtr dialogHwnd)
    {
        var dialogRoot = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        var foreground = Win32.GetForegroundWindow();
        var foregroundRoot = foreground != IntPtr.Zero
            ? Win32.GetAncestor(foreground, Win32.GA_ROOT)
            : IntPtr.Zero;
        return dialogRoot != IntPtr.Zero && foregroundRoot == dialogRoot;
    }

    private static bool TrySetWin32EditTextWithReadback(IntPtr editHwnd, string path)
    {
        Win32.SendMessage(editHwnd, Win32.WM_SETTEXT, IntPtr.Zero, path);
        return TryReadWin32EditText(editHwnd, out var actual)
               && string.Equals(actual, path, StringComparison.Ordinal);
    }

    private static bool TryReadWin32EditText(IntPtr editHwnd, out string text)
    {
        text = "";
        var length = (int)(long)Win32.SendMessage(
            editHwnd, Win32.WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        if (length < 0 || length >= 32767)
            return false;

        var buffer = new StringBuilder(length + 1);
        Win32.SendMessage(editHwnd, Win32.WM_GETTEXT, (IntPtr)buffer.Capacity, buffer);
        text = buffer.ToString();
        return true;
    }

    private static bool TrySetFocusedAddressValue(IntPtr focused, string path)
    {
        try
        {
            var element = AutomationElement.FromHandle(focused);
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
            {
                ((ValuePattern)pattern).SetValue(path);
                return true;
            }
        }
        catch { }
        return false;
    }

}
