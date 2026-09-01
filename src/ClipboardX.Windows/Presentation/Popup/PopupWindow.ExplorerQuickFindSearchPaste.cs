using System.IO;
using ClipboardManager.Models;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow
{
    private Func<bool>? _hasVisibleExplorerQuickFind;
    private Func<string, bool>? _insertTextIntoExplorerQuickFind;
    private Action<bool>? _setExplorerQuickFindClipboardOverlay;
    private Action<bool>? _setExplorerQuickFindTargetFolderOverlay;
    private Action<string, IntPtr, SequentialPanelInputLease?, IntPtr>? _openExplorerQuickFind;
    private volatile bool _isExplorerQuickFindSearchPasteRoutingActive;

    private bool HasHigherPrioritySearchPanel =>
        _isPopupOpening
        || _isPopupVisible
        || _hasVisibleExplorerQuickFind?.Invoke() == true;

    internal void ConfigureExplorerQuickFindInterop(
        Func<bool> hasVisibleSession,
        Func<string, bool> insertText,
        Action<bool> setClipboardOverlay,
        Action<bool> setTargetFolderOverlay,
        Action<string, IntPtr, SequentialPanelInputLease?, IntPtr> openScopedFolder)
    {
        _hasVisibleExplorerQuickFind = hasVisibleSession;
        _insertTextIntoExplorerQuickFind = insertText;
        _setExplorerQuickFindClipboardOverlay = setClipboardOverlay;
        _setExplorerQuickFindTargetFolderOverlay = setTargetFolderOverlay;
        _openExplorerQuickFind = openScopedFolder;
    }

    private void OpenExplorerQuickFindScoped(string? requestedFolder, IntPtr interactionTarget)
    {
        var folder = requestedFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        if (_isPopupVisible)
            HidePopup();

        var picker = _activeFileJumpPicker;
        var sequentialParentWindow = picker?.NativeHandle ?? IntPtr.Zero;
        SequentialPanelInputLease? parentLease = null;
        if (picker != null)
        {
            // A formal parent picker already owns its editor. Revoke any stale
            // pre-open buffer before publishing the child lease so an upstream
            // Popup hook cannot consume the child's first printable key.
            CancelPendingFileJumpInput();
            parentLease = _sequentialPanelInputStack.Begin(
                active =>
                {
                    if (active)
                    {
                        picker.SetExplorerQuickFindInteraction(true);
                        return;
                    }

                    picker.SetExplorerQuickFindInteraction(false);
                },
                picker.CanOwnSequentialChildInput,
                parentOwner: PanelInputOwner.FileJump,
                childOwner: PanelInputOwner.ExplorerQuickFind);
        }

        var normalizedFolder = Path.GetFullPath(folder);
        Dispatcher.BeginInvoke(
            () =>
            {
                var open = _openExplorerQuickFind;
                if (open == null)
                {
                    parentLease?.Dispose();
                    return;
                }

                open(
                    normalizedFolder,
                    interactionTarget,
                    parentLease,
                    sequentialParentWindow);
            },
            System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OpenExplorerQuickFindFromGlobalHotkey()
    {
        var picker = _activeFileJumpPicker;
        var folder = ExplorerQuickFindLaunchPolicy.ResolveFolder(
            picker != null,
            picker?.GetSingleFolderForExplorerQuickFind(),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        // Ctrl+G 只有“单选一个有效文件夹”才允许切换到 Quick Find。
        // 多选和目标目录 picker 保持当前输入所有权；桌面回退只属于没有
        // FileJump picker 的普通全局调用。
        if (folder == null)
            return;

        var interactionTarget = picker?.InteractionTargetHwnd
            ?? (_isPopupVisible && _targetWindow != IntPtr.Zero && Win32.IsWindow(_targetWindow)
                ? _targetWindow
                : Win32.GetForegroundWindow());
        OpenExplorerQuickFindScoped(folder, interactionTarget);
    }

    private void BeginExplorerQuickFindSearchPasteRoutingIfAvailable()
    {
        EndExplorerQuickFindSearchPasteRouting();
        if (_isFileJumpSearchPasteRoutingActive
            || _hasVisibleExplorerQuickFind?.Invoke() != true)
        {
            return;
        }

        _isExplorerQuickFindSearchPasteRoutingActive = true;
        _setExplorerQuickFindClipboardOverlay?.Invoke(true);
    }

    private void EndExplorerQuickFindSearchPasteRouting()
    {
        if (!_isExplorerQuickFindSearchPasteRoutingActive) return;
        _isExplorerQuickFindSearchPasteRoutingActive = false;
        _setExplorerQuickFindClipboardOverlay?.Invoke(false);
    }

    private Task<bool> TryPasteEntryIntoExplorerQuickFindAsync(
        ClipboardEntry item,
        bool hidePopupAfter)
    {
        if (!_isExplorerQuickFindSearchPasteRoutingActive)
            return Task.FromResult(false);

        var inserted = item.Type == EntryType.Text
            && !string.IsNullOrEmpty(item.TextContent)
            && _insertTextIntoExplorerQuickFind?.Invoke(item.TextContent) == true;
        ClipboardDiagnosticsLog.Write(
            $"explorer quick-find search paste direct accepted={inserted} len={item.TextContent?.Length ?? 0}");
        if (hidePopupAfter)
            HidePopup();
        return Task.FromResult(true);
    }
}
