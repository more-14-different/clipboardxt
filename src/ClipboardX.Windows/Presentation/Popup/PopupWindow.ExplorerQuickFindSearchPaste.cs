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
    private Func<string, IntPtr, bool>? _startExplorerQuickFindFromTextPaste;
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
        Action<string, IntPtr, SequentialPanelInputLease?, IntPtr> openScopedFolder,
        Func<string, IntPtr, bool> startFromTextPaste)
    {
        _hasVisibleExplorerQuickFind = hasVisibleSession;
        _insertTextIntoExplorerQuickFind = insertText;
        _setExplorerQuickFindClipboardOverlay = setClipboardOverlay;
        _setExplorerQuickFindTargetFolderOverlay = setTargetFolderOverlay;
        _openExplorerQuickFind = openScopedFolder;
        _startExplorerQuickFindFromTextPaste = startFromTextPaste;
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
        _appSettings?.RecordProjectFolderUse(normalizedFolder, "cx-l");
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
        // 目标目录 picker 是另一个操作的显式顶层输入所有者，不能被 Quick Find 覆盖。
        if (_activeTargetFolderPicker != null)
            return;

        var picker = _activeFileJumpPicker;
        var interactionTarget = picker?.InteractionTargetHwnd
            ?? (_isPopupVisible && _targetWindow != IntPtr.Zero && Win32.IsWindow(_targetWindow)
                ? _targetWindow
                : Win32.GetForegroundWindow());
        var pickerFolder = picker?.GetSingleFolderForExplorerQuickFind();
        IReadOnlyList<string> selectedPaths = [];
        if (picker == null)
        {
            if (ProcessElevation.IsCurrentProcessElevated()
                && FileTransferCommand.TryCaptureQuickFindThroughUnelevatedExplorer(interactionTarget))
            {
                return;
            }

            selectedPaths = ExplorerSelectionCollector.Collect(interactionTarget);
        }

        _ = ResolveAndOpenExplorerQuickFindAsync(
            picker,
            pickerFolder,
            selectedPaths,
            interactionTarget);
    }

    internal void OpenExplorerQuickFindFromCapturedSelection(
        IReadOnlyList<string> selectedPaths,
        IntPtr interactionTarget) =>
        _ = ResolveAndOpenExplorerQuickFindAsync(
            expectedPicker: null,
            pickerFolder: null,
            selectedPaths,
            interactionTarget);

    private async Task ResolveAndOpenExplorerQuickFindAsync(
        FileDialogJumpPickerWindow? expectedPicker,
        string? pickerFolder,
        IReadOnlyList<string> selectedPaths,
        IntPtr interactionTarget)
    {
        var selectedFolder = pickerFolder
                             ?? ExplorerQuickFindLaunchPolicy.TryGetSingleSelectedFolder(selectedPaths);
        string? inPlaceFolder = null;
        if (selectedFolder == null)
        {
            try
            {
                inPlaceFolder = await Task.Run(
                        () => TryResolveExplorerQuickFindInPlaceFolder(interactionTarget))
                    .WaitAsync(TimeSpan.FromMilliseconds(1_500));
            }
            catch (TimeoutException)
            {
                ClipboardDiagnosticsLog.Write(
                    $"quick-find hotkey in-place folder timeout target=0x{interactionTarget.ToInt64():X}");
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write(
                    $"quick-find hotkey in-place folder failed target=0x{interactionTarget.ToInt64():X}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        // Ctrl+G 在异步目录读取期间若已关闭或被替换，就不再把结果挂到另一个面板上。
        if (expectedPicker != null && !ReferenceEquals(_activeFileJumpPicker, expectedPicker))
            return;

        var desktopFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var folder = ExplorerQuickFindLaunchPolicy.ResolveFolder(
            selectedFolder,
            inPlaceFolder,
            desktopFolder);
        ClipboardDiagnosticsLog.Write(
            $"quick-find hotkey scope selected={selectedFolder != null} inPlace={inPlaceFolder != null} folder=\"{folder}\" target=0x{interactionTarget.ToInt64():X}");
        OpenExplorerQuickFindScoped(folder, interactionTarget);
    }

    private static string? TryResolveExplorerQuickFindInPlaceFolder(IntPtr interactionTarget)
    {
        if (interactionTarget == IntPtr.Zero || !Win32.IsWindow(interactionTarget))
            return null;

        var root = Win32.GetAncestor(interactionTarget, Win32.GA_ROOT);
        if (root == IntPtr.Zero) root = interactionTarget;
        if (ExplorerWindowClassifier.IsDesktopHost(Win32.GetWindowClassName(interactionTarget))
            || ExplorerWindowClassifier.IsDesktopHost(Win32.GetWindowClassName(root)))
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        // 与 Explorer 内直接键入启动 Quick Find 共用同一个 fresh Shell 路径读取；
        // 同一窗口就地导航后不能沿用旧缓存目录。
        return FileManagerPathCollector.TryGetExplorerFolderIfForeground(interactionTarget);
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
        if (_isExplorerQuickFindSearchPasteRoutingActive)
        {
            var inserted = item.Type == EntryType.Text
                && !string.IsNullOrEmpty(item.TextContent)
                && _insertTextIntoExplorerQuickFind?.Invoke(item.TextContent) == true;
            ClipboardDiagnosticsLog.Write(
                $"explorer quick-find search paste direct accepted={inserted} len={item.TextContent?.Length ?? 0}");
            if (hidePopupAfter)
                HidePopup();
            return Task.FromResult(true);
        }

        var started = hidePopupAfter
            && item.Type == EntryType.Text
            && !string.IsNullOrEmpty(item.TextContent)
            && _startExplorerQuickFindFromTextPaste?.Invoke(item.TextContent, _targetWindow) == true;
        if (!started)
            return Task.FromResult(false);

        ClipboardDiagnosticsLog.Write(
            $"explorer quick-find search paste startup accepted=true len={item.TextContent?.Length ?? 0} target=0x{_targetWindow.ToInt64():X}");
        HidePopup();
        return Task.FromResult(true);
    }
}
