using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    /// <summary>
    /// 当前键盘焦点是否落在该文件对话框根窗口内（含微信主窗前台 +
    /// <see cref="Win32.GetLastActivePopup"/> 模态框等情形）。
    /// </summary>
    private static bool IsForegroundFocusOnFileDialogRoot(IntPtr dialogRoot)
    {
        if (dialogRoot == IntPtr.Zero) return false;
        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        var dialog = FileDialogJumpHelper.ResolveFileDialogHwndFromWindowOrAncestor(foreground);
        var foregroundRoot = dialog != IntPtr.Zero
            ? Win32.GetAncestor(dialog, Win32.GA_ROOT)
            : Win32.GetAncestor(foreground, Win32.GA_ROOT);
        return foregroundRoot == dialogRoot;
    }
}
