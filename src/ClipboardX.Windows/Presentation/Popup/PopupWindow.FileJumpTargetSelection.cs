using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    /// <summary>前台可能是跳转列表窗；此时仍应对背后文件对话框取路径、导航。</summary>
    private IntPtr ResolveFileJumpTargetHwndInternal(IntPtr fgNow)
    {
        var resolved = FileDialogJumpHelper.ResolveFileDialogHwndFromWindowOrAncestor(fgNow);
        if (resolved != IntPtr.Zero)
            return resolved;

        // 仅当前台就是上次对话框时才复用，避免后台残留对话框导致 Ctrl+G 误导航。
        var lastDialogHwnd = _fileJumpDoubleTap.DialogHwnd;
        if (lastDialogHwnd != IntPtr.Zero
            && lastDialogHwnd == fgNow
            && Win32.IsWindow(lastDialogHwnd)
            && FileDialogJumpHelper.ClassifyFileDialog(lastDialogHwnd) != FileDialogKind.None)
            return lastDialogHwnd;

        if (lastDialogHwnd != IntPtr.Zero
            && lastDialogHwnd == fgNow
            && Win32.IsWindow(lastDialogHwnd)
            && CustomFileDialogStore.FindMatchingRule(lastDialogHwnd) != null)
            return lastDialogHwnd;

        return IntPtr.Zero;
    }

    private static int PreferCandidateIndex(IntPtr dialogHwnd, List<FileJumpCandidate> candidates)
    {
        // 本方法运行在 WPF Dispatcher 上，只读现成缓存；完整采集稍后会在后台补齐。
        var zPath = FileManagerPathCollector.TryGetZOrderLinkedFolder(
            dialogHwnd,
            2,
            allowBlockingExplorerRefresh: false,
            allowStaleExplorerCache: true,
            allowExplorerUiAutomation: false,
            allowBlockingSpecializedManagers: false);
        if (string.IsNullOrEmpty(zPath)) return 0;
        var idx = candidates.FindIndex(candidate =>
            string.Equals(candidate.Path, zPath, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 ? idx : 0;
    }
}
