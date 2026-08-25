using System;
using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void MarkFileJumpNavigationSuppressed(IntPtr dialogHwnd, string path)
    {
        var dialogRoot = dialogHwnd != IntPtr.Zero && Win32.IsWindow(dialogHwnd)
            ? Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT)
            : IntPtr.Zero;
        _fileJumpNavigationSuppression.Mark(
            dialogRoot,
            path,
            Environment.TickCount64,
            durationMilliseconds: 1500);
    }

    private bool IsFileJumpNavigationSuppressed(IntPtr dialogHwnd, string? path = null)
    {
        var dialogRoot = dialogHwnd != IntPtr.Zero && Win32.IsWindow(dialogHwnd)
            ? Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT)
            : IntPtr.Zero;
        return _fileJumpNavigationSuppression.IsSuppressed(
            dialogRoot,
            path,
            Environment.TickCount64);
    }
}
