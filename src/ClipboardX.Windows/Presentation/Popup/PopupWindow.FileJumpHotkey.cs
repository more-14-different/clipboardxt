using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow
{
    private void TryJumpFileDialogToLastFolder()
    {
        if (_appSettings == null) return;

        try
        {
            TryJumpFileDialogToLastFolderCore();
        }
        catch (Exception ex)
        {
            _isFileJumpRequestPending = false;
            CancelPendingFileJumpInput();
            ShellNavigateLog.Write("filejump", "TryJumpFileDialogToLastFolder: " + ex);
        }
    }

    private void TryJumpFileDialogToLastFolderCore()
    {
        var requestStartedTick = Environment.TickCount64;
        if (_appSettings == null) return;
        if (HasHigherPrioritySearchPanel) return;

        BeginPendingFileJumpInput();
        _isFileJumpRequestPending = true;

        var fgNow = Win32.GetForegroundWindow();
        var dialogHwnd = ResolveFileJumpTargetHwndInternal(fgNow);
        if (dialogHwnd == IntPtr.Zero)
        {
            OpenGlobalFavoritesPicker(fgNow);
            _isFileJumpRequestPending = false;
            CancelPendingFileJumpInputIfIdle();
            return;
        }

        // 列表窗正在 new 的过程中尚未赋给 _activeFileJumpPicker：忽略重复热键，避免再次排队打开。
        if (_fileJumpPickerOpen.IsOpening && _activeFileJumpPicker == null)
        {
            _isFileJumpRequestPending = false;
            CancelPendingFileJumpInputIfIdle();
            return;
        }

        var mem = _appSettings.LastFileDialogFolder?.Trim();
        var allowShellInject = _appSettings.EnableShellNavigateInject;
        var request = new FileJumpCandidateCollectionRequest(
            FileJumpCandidateCollectionChannel.Hotkey,
            dialogHwnd,
            Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT),
            mem,
            CopyRecentForJump(_appSettings) ?? [],
            requestStartedTick);
        var allowCapture = allowShellInject;

        if (!_fileJumpCandidateCollection.TryStart(
            request,
            result =>
            {
                try
                {
                    if (result.Outcome is not (FileJumpCandidateCollectionOutcome.Succeeded
                        or FileJumpCandidateCollectionOutcome.Failed))
                        return;

                    if (result.Outcome == FileJumpCandidateCollectionOutcome.Failed)
                    {
                        ShellNavigateLog.Write(
                            "filejump",
                            $"CollectCandidates (hotkey) failed at {result.FailureStage}: {result.FailureSummary}");
                    }

                    Action? afterPickerAssigned = null;
                    if (result.Phase == FileJumpCandidateCollectionPhase.Initial)
                    {
                        afterPickerAssigned = () =>
                            _fileJumpCandidateCollection.TryScheduleDeferredFull(
                                result.Ticket,
                                full => ApplyDeferredFileJumpCandidates(request.DialogHwnd, result.Ticket, full));
                    }

                    var candidates = result.Outcome == FileJumpCandidateCollectionOutcome.Succeeded
                        ? result.Candidates.ToList()
                        : [];
                    TryJumpFileDialogToLastFolderContinueAfterCollect(
                        request,
                        candidates,
                        allowCapture,
                        result.Ticket,
                        afterPickerAssigned);
                }
                finally
                {
                    _isFileJumpRequestPending = false;
                    CancelPendingFileJumpInputIfIdle();
                }
            },
            out _))
        {
            _isFileJumpRequestPending = false;
            CancelPendingFileJumpInputIfIdle();
        }
    }

    private void TryJumpFileDialogToLastFolderContinueAfterCollect(
        FileJumpCandidateCollectionRequest request,
        List<FileJumpCandidate> candidates,
        bool allowShellInject,
        FileJumpCandidateCollectionTicket collectionTicket,
        Action? afterPickerAssigned = null)
    {
        if (_appSettings == null) return;
        if (!IsHotkeyCollectionResultUiCurrent(request))
        {
            InvalidateFileJumpCandidateCollection(collectionTicket);
            return;
        }

        var dialogHwnd = request.DialogHwnd;
        if (candidates.Count == 0)
        {
            ClearFileJumpDoubleTapState();
            return;
        }

        var prefer = PreferCandidateIndex(dialogHwnd, candidates);

        if (_activeFileJumpPicker != null)
        {
            var pickerToClose = _activeFileJumpPicker;
            _fileJumpPickerOpen.Invalidate();
            ClearFileJumpDoubleTapState();
            NavigateToFolderInBackground(
                dialogHwnd,
                candidates[prefer].Path,
                allowShellInject,
                allowKeyboardFallback: true);
            Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_activeFileJumpPicker, pickerToClose))
                    CloseOrAbandonFileJumpPicker(pickerToClose);
            },
                System.Windows.Threading.DispatcherPriority.Normal);
            return;
        }

        var tick = Environment.TickCount64;
        var withinDoubleTap = _fileJumpDoubleTap.IsSecondTap(dialogHwnd, tick, FileJumpDoubleTapMs);

        if (withinDoubleTap)
        {
            _fileJumpPickerOpen.Invalidate();
            ClearFileJumpDoubleTapState();
            var path = candidates[prefer].Path;
            NavigateToFolderInBackground(
                dialogHwnd,
                path,
                allowShellInject,
                allowKeyboardFallback: true);
            return;
        }

        if (!_appSettings.FileJumpPickerAutoPopup)
        {
            _fileJumpPickerOpen.Invalidate();
            ClearFileJumpDoubleTapState();
            NavigateToFolderInBackground(
                dialogHwnd,
                candidates[prefer].Path,
                allowShellInject,
                allowKeyboardFallback: true);
            return;
        }

        ScheduleFileJumpPickerOpen(
            dialogHwnd,
            candidates.ToList(),
            prefer,
            armHotkeyDoubleTap: true,
            autoForegroundStickyMode: false,
            collectionTicket,
            afterPickerAssigned,
            request.RequestStartedTick);
    }

    private bool IsHotkeyCollectionResultUiCurrent(
        FileJumpCandidateCollectionRequest request)
    {
        var dialogStillClassified =
            FileDialogJumpHelper.IsLikelyFileDialog(request.DialogHwnd);
        var currentDialogRoot = dialogStillClassified
            ? Win32.GetAncestor(request.DialogHwnd, Win32.GA_ROOT)
            : IntPtr.Zero;

        var picker = _activeFileJumpPicker;
        var pickerDialog = picker?.OwnerDialogHwnd ?? IntPtr.Zero;
        var pickerDialogStillClassified = picker != null
            && FileDialogJumpHelper.IsLikelyFileDialog(pickerDialog);
        var pickerRoot = pickerDialogStillClassified
            ? Win32.GetAncestor(pickerDialog, Win32.GA_ROOT)
            : IntPtr.Zero;

        return FileJumpHotkeyResultAdmissionPolicy.CanApply(new(
            CapturedDialogHwnd: request.DialogHwnd,
            CapturedRootHwnd: request.DialogRootHwnd,
            CapturedDialogStillClassified: dialogStillClassified,
            CurrentDialogRootHwnd: currentDialogRoot,
            HasActivePicker: picker != null,
            ActivePickerDialogStillClassified: pickerDialogStillClassified,
            ActivePickerRootHwnd: pickerRoot,
            ForegroundFocusOnCapturedRoot: picker == null
                && IsForegroundFocusOnFileDialogRoot(request.DialogRootHwnd)));
    }

    private void ClearFileJumpDoubleTapState()
    {
        _fileJumpPickerOpen.CancelPending();
        _fileJumpDoubleTap.Clear();
    }

    /// <summary>在后台 STA 线程执行文件对话框导航，避免 Thread.Sleep 阻塞 UI 线程。</summary>
    private void NavigateToFolderInBackground(
        IntPtr dialogHwnd,
        string path,
        bool allowShellInject,
        Action<bool>? onCompleted = null,
        bool allowKeyboardFallback = true)
    {
        MarkFileJumpNavigationSuppressed(dialogHwnd, path);
        var th = new Thread(() =>
        {
            try
            {
                var ok = FileDialogJumpHelper.TryNavigateToFolder(
                    dialogHwnd,
                    path,
                    allowShellInject,
                    allowKeyboardFallback);
                if (ok)
                {
                    Dispatcher.BeginInvoke(() => _appSettings?.RecordProjectFolderUse(path, "g"),
                        System.Windows.Threading.DispatcherPriority.Background);
                }
                onCompleted?.Invoke(ok);
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "NavigateToFolderInBackground: " + ex);
                onCompleted?.Invoke(false);
            }
        })
        {
            IsBackground = true,
            Name = "ClipboardX-FileJump-Navigate",
        };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
    }

    /// <summary>
    /// picker 打开时切换到外部文件管理器，触发一次采集以刷新 picker 列表（将新 Explorer 路径加入候选）。
    /// </summary>
}
