using System.IO;
using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow
{
    /// <summary>延时后打开跳转列表；与快捷键共用。</summary>
    /// <param name="armHotkeyDoubleTap">true 时参与「短时间内第二次快捷键直跳」探测。</param>
    /// <param name="autoForegroundStickyMode">true 时为自动前台模式：贴靠、不抢外部点击关窗、单击只导航。</param>
    private void ScheduleFileJumpPickerOpen(
        IntPtr dialogForPicker,
        List<FileJumpCandidate> capturedCandidates,
        int preferIdx,
        bool armHotkeyDoubleTap,
        bool autoForegroundStickyMode,
        FileJumpCandidateCollectionTicket? collectionTicket,
        Action? afterPickerAssigned = null,
        long? requestStartedTick = null)
    {
        var settings = _appSettings;
        if (settings == null) return;

        var tick = Environment.TickCount64;
        if (armHotkeyDoubleTap)
            _fileJumpDoubleTap.Arm(dialogForPicker, tick);
        else
            _fileJumpDoubleTap.RememberDialog(dialogForPicker);

        Win32.GetCursorPos(out var jumpMouseScreen);
        var jumpX = jumpMouseScreen.X;
        var jumpY = jumpMouseScreen.Y;
        var candidates = capturedCandidates.ToList();
        var stickyMode = autoForegroundStickyMode;
        var dialogRoot = Win32.GetAncestor(dialogForPicker, Win32.GA_ROOT);
        var delay = TimeSpan.FromMilliseconds(
            Math.Clamp(settings.FileJumpPickerShowDelayMs, 0, 10000));
        var presentationTrace = new PanelPresentationTrace(
            "filejump",
            stickyMode ? "passive" : "dialog_hotkey",
            requestStartedTick is > 0 ? requestStartedTick : null);

        var accepted = ScheduleFileJumpPickerOpenCore(
            delay,
            collectionTicket,
            () => IsFileJumpDialogReadyForPicker(dialogForPicker, dialogRoot),
            () => CreateFileJumpPicker(
                candidates,
                preferIdx,
                jumpX,
                jumpY,
                settings,
                dialogForPicker,
                stickyMode,
                dialogCopyCallback: FileJumpCopyPathAsync,
                presentationTrace: presentationTrace),
            afterPickerAssigned);

        if (!accepted)
        {
            _fileJumpDoubleTap.CancelWindow();
            CancelPendingFileJumpInputIfIdle();
        }
    }

    /// <summary>全局 Ctrl+G：非文件对话框界面打开收藏/常用文件夹快速选择窗口。</summary>
    private void OpenGlobalFavoritesPicker(IntPtr standaloneTargetHwnd)
    {
        var requestStartedTick = Environment.TickCount64;
        var settings = _appSettings;
        if (settings == null || _activeFileJumpPicker != null) return;

        var candidates = new List<FileJumpCandidate>();
        foreach (var favorite in settings.FolderFavorites)
        {
            if (string.IsNullOrWhiteSpace(favorite.Path)) continue;
            try
            {
                candidates.Add(new FileJumpCandidate("收藏", Path.GetFullPath(favorite.Path.Trim())));
            }
            catch { /* ignore */ }
        }

        foreach (var recent in settings.RecentFileDialogFolders)
        {
            if (string.IsNullOrWhiteSpace(recent)) continue;
            try
            {
                var full = Path.GetFullPath(recent.Trim());
                if (!candidates.Any(candidate =>
                        string.Equals(candidate.Path, full, StringComparison.OrdinalIgnoreCase)))
                {
                    candidates.Add(new FileJumpCandidate("常用", full));
                }
            }
            catch { /* ignore */ }
        }

        Win32.GetCursorPos(out var cursor);
        var candidateSnapshot = candidates.ToList();
        var presentationTrace = new PanelPresentationTrace(
            "filejump",
            "global_hotkey",
            requestStartedTick);
        var accepted = ScheduleFileJumpPickerOpenCore(
            TimeSpan.Zero,
            collectionTicket: null,
            validate: static () => true,
            createPicker: () => CreateFileJumpPicker(
                candidateSnapshot,
                0,
                cursor.X,
                cursor.Y,
                settings,
                IntPtr.Zero,
                autoForegroundStickyMode: false,
                standaloneTargetHwnd: standaloneTargetHwnd,
                standalonePasteCallback: FileJumpStandalonePasteAsync,
                presentationTrace: presentationTrace),
            afterPickerAssigned: null);
        if (!accepted)
            CancelPendingFileJumpInputIfIdle();
    }

    private bool ScheduleFileJumpPickerOpenCore(
        TimeSpan delay,
        FileJumpCandidateCollectionTicket? collectionTicket,
        Func<bool> validate,
        Func<FileDialogJumpPickerWindow> createPicker,
        Action? afterPickerAssigned)
    {
        return _fileJumpPickerOpen.TrySchedule(
            delay,
            ticket => TryShowFileJumpPicker(
                ticket,
                collectionTicket,
                validate,
                createPicker,
                afterPickerAssigned),
            out _);
    }

    private bool TryShowFileJumpPicker(
        FileJumpPickerOpenTicket ticket,
        FileJumpCandidateCollectionTicket? collectionTicket,
        Func<bool> validate,
        Func<FileDialogJumpPickerWindow> createPicker,
        Action? afterPickerAssigned)
    {
        if (_activeFileJumpPicker != null || !validate())
        {
            RejectFileJumpPickerOpen(collectionTicket);
            return false;
        }

        FileDialogJumpPickerWindow? picker = null;
        try
        {
            picker = createPicker();
            EventHandler? closedHandler = null;
            void TransferRequested(
                ShellFileTransferOperation operation,
                IReadOnlyList<string> paths) =>
                BeginFileJumpPickerTransfer(picker, operation, paths);
            void QuickFindRequested(string folder, IntPtr interactionTarget) =>
                BeginFileJumpPickerQuickFind(picker, folder, interactionTarget);
            picker.FileTransferRequested += TransferRequested;
            picker.ExplorerQuickFindRequested += QuickFindRequested;
            closedHandler = (_, _) =>
            {
                picker.FileTransferRequested -= TransferRequested;
                picker.ExplorerQuickFindRequested -= QuickFindRequested;
                picker.Closed -= closedHandler;
            };
            picker.Closed += closedHandler;
            if (!_fileJumpPickerLifetime.TryBegin(picker, ticket, collectionTicket))
                throw new InvalidOperationException("A FileJump picker lifetime is already active.");
            _activeFileJumpPicker = picker;
            picker.Closed += (_, _) =>
            {
                CompleteFileJumpPickerLifetime(picker);
            };
            picker.Show();
            picker.MarkPresentationStage("show_returned");
            if (!ReferenceEquals(_activeFileJumpPicker, picker))
            {
                CancelPendingFileJumpInput();
                return false;
            }
            CompletePendingFileJumpInput(picker);
        }
        catch (Exception ex)
        {
            ShellNavigateLog.Write("filejump", "show jump picker: " + ex);
            if (picker != null)
                _fileJumpPickerLifetime.TryEnd(picker, out _);
            if (picker != null && ReferenceEquals(_activeFileJumpPicker, picker))
                _activeFileJumpPicker = null;
            StopExplorerPathMonitoring();
            InvalidateFileJumpCandidateCollection(collectionTicket);
            _fileJumpPickerOpen.Invalidate();
            _fileJumpDoubleTap.CancelWindow();
            CancelPendingFileJumpInput();
            return false;
        }

        if (afterPickerAssigned != null)
        {
            try
            {
                afterPickerAssigned.Invoke();
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "afterPickerAssigned: " + ex);
            }
        }

        return true;
    }

    private void BeginFileJumpPickerTransfer(
        FileDialogJumpPickerWindow picker,
        ShellFileTransferOperation operation,
        IReadOnlyList<string> paths)
    {
        if (!ReferenceEquals(_activeFileJumpPicker, picker) || paths.Count == 0)
            return;

        // Ctrl+G picker 会短暂激活自身；此时 GetForegroundWindow() 得到的是即将
        // 被关闭的 picker HWND。第二级目标目录面板若拿它作为 standalone target，
        // 会在宿主有效性检查中立即自关。应沿用 Ctrl+G 捕获的真实外部交互目标。
        var sourceWindow = picker.InteractionTargetHwnd;
        BeginExplorerTransfer(
            operation,
            paths,
            sourceWindow,
            sourceFileJumpPicker: picker,
            sourceOverlayChanged: picker.SetTargetFolderPickerInteraction,
            transferCompleted: result => picker.ApplyFileTransferResult(operation, result));
    }

    private void BeginFileJumpPickerQuickFind(
        FileDialogJumpPickerWindow picker,
        string folder,
        IntPtr interactionTarget)
    {
        if (!ReferenceEquals(_activeFileJumpPicker, picker)) return;
        OpenExplorerQuickFindScoped(folder, interactionTarget);
    }

    private void CloseOrAbandonFileJumpPicker(FileDialogJumpPickerWindow picker)
    {
        try
        {
            picker.Close();
        }
        catch (Exception ex)
        {
            ShellNavigateLog.Write("filejump", "close abandoned jump picker: " + ex);
        }

        if (CompleteFileJumpPickerLifetime(picker)) return;

        // Target-folder pickers predate the coordinated FileJump open path and
        // intentionally have no collection lifetime. Preserve their cleanup.
        if (!ReferenceEquals(_activeFileJumpPicker, picker)) return;
        _activeFileJumpPicker = null;
        _fileJumpPickerOpen.Invalidate();
        StopExplorerPathMonitoring();
        ClearFileJumpDoubleTapState();
    }

    private bool CompleteFileJumpPickerLifetime(FileDialogJumpPickerWindow picker)
    {
        HandleFileJumpSearchPasteTargetClosed(picker);
        if (!ReferenceEquals(_activeFileJumpPicker, picker)
            || !_fileJumpPickerLifetime.TryEnd(picker, out var lifetime))
        {
            return false;
        }

        _activeFileJumpPicker = null;
        _fileJumpPickerOpen.Close(lifetime.OpenTicket);
        InvalidateFileJumpCandidateCollection(lifetime.CollectionTicket);
        StopExplorerPathMonitoring();
        ClearFileJumpDoubleTapState();
        return true;
    }

    private static bool IsFileJumpDialogReadyForPicker(IntPtr dialogHwnd, IntPtr expectedRoot)
    {
        if (dialogHwnd == IntPtr.Zero || !Win32.IsWindow(dialogHwnd)) return false;
        var currentRoot = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        return expectedRoot != IntPtr.Zero
               && currentRoot == expectedRoot
               && IsForegroundFocusOnFileDialogRoot(currentRoot);
    }

    private void RejectFileJumpPickerOpen(FileJumpCandidateCollectionTicket? collectionTicket)
    {
        InvalidateFileJumpCandidateCollection(collectionTicket);
        StopExplorerPathMonitoring();
        _fileJumpDoubleTap.CancelWindow();
        CancelPendingFileJumpInput();
    }

    private void InvalidateFileJumpCandidateCollection(
        FileJumpCandidateCollectionTicket? collectionTicket)
    {
        if (collectionTicket is { } ticket)
            _fileJumpCandidateCollection.Invalidate(ticket);
    }
}
