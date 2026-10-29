using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow
{
    private void TryAutoOpenFileJumpPickerWhenDialogForeground(IntPtr foregroundHwnd)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (foregroundHwnd == IntPtr.Zero) return;

        var hwndCapture = foregroundHwnd;
        var delayMs = Math.Clamp(_appSettings.FileJumpPickerShowDelayMs, 0, 10000);
        // 打开/保存窗到前台时，系统常在极短时间内多次触发；延时为 0 时仍用约一帧的防抖合并，避免并行多个 STA 采集线程。
        // 原先固定 80ms 会明显拖慢「立即弹出」的体感。
        var effectiveMs = delayMs <= 0 ? 16 : delayMs;

        _fileJumpAutoOpenDelay.Schedule(TimeSpan.FromMilliseconds(effectiveMs), () =>
        {
            try
            {
                TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(hwndCapture);
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce: " + ex);
            }
        });
    }

    private void ScheduleAutoOpenFileJumpPickerRetry(IntPtr dialogHwnd, IntPtr dialogRoot)
    {
        if (dialogHwnd == IntPtr.Zero || dialogRoot == IntPtr.Zero) return;
        if (!_fileJumpAutoOpenRetry.TryGetNextDelay(dialogRoot, out var retryDelayMs)) return;
        var capturedDialog = dialogHwnd;
        _fileJumpAutoOpenDelay.Schedule(
            TimeSpan.FromMilliseconds(retryDelayMs),
            () => TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(capturedDialog));
    }

    /// <summary>
    /// 对话框成为前台并经过短延时后：按设置自动弹出跳转列表或直跳最优路径（与 FileJumpPickerAutoPopup 一致，含仅 1 条候选）。
    /// </summary>
    private void TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(IntPtr foregroundHwnd)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (foregroundHwnd == IntPtr.Zero) return;
        if (_fileJumpPickerOpen.IsOpening && _activeFileJumpPicker == null) return;
        if (_activeFileJumpPicker != null) return;

        if (_fileJumpAutoInteraction.PickerOpenedRoot != IntPtr.Zero
            && !Win32.IsWindow(_fileJumpAutoInteraction.PickerOpenedRoot))
            _fileJumpAutoInteraction.ClearPickerOpened();

        var fgNow = Win32.GetForegroundWindow();
        var dialogHwnd = ResolveFileJumpTargetHwndInternal(fgNow);
        if (dialogHwnd == IntPtr.Zero) return;
        if (!FileDialogJumpHelper.IsEligibleForPassivePicker(dialogHwnd)) return;
        if (IsFileJumpNavigationSuppressed(dialogHwnd)) return;

        var dialogRoot = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        if (dialogRoot == IntPtr.Zero) return;

        if (!IsForegroundFocusOnFileDialogRoot(dialogRoot))
            return;

        _fileJumpAutoOpenRetry.ObserveRoot(dialogRoot);

        if (_fileJumpAutoInteraction.HasOpenedPicker(dialogRoot))
            return;

        var mem = _appSettings.LastFileDialogFolder?.Trim();
        var allowShellInject = _appSettings.EnableShellNavigateInject;
        var requestStartedTick = Environment.TickCount64;
        var request = new FileJumpCandidateCollectionRequest(
            FileJumpCandidateCollectionChannel.AutoForeground,
            dialogHwnd,
            dialogRoot,
            mem,
            CopyRecentForJump(_appSettings) ?? [],
            requestStartedTick);
        var allowCapture = allowShellInject;

        _fileJumpCandidateCollection.TryStart(
            request,
            result =>
            {
                if (result.Outcome is not (FileJumpCandidateCollectionOutcome.Succeeded
                    or FileJumpCandidateCollectionOutcome.Failed))
                    return;

                if (result.Outcome == FileJumpCandidateCollectionOutcome.Failed)
                {
                    ShellNavigateLog.Write(
                        "filejump",
                        $"CollectCandidates (auto fg) failed at {result.FailureStage}: {result.FailureSummary}");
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
                TryAutoOpenFileJumpPickerAfterCollect(
                    request.DialogHwnd,
                    request.DialogRootHwnd,
                    candidates,
                    allowCapture,
                    result.Ticket,
                    afterPickerAssigned,
                    request.RequestStartedTick);
            },
            out _);
    }

    private void TryAutoOpenFileJumpPickerAfterCollect(
        IntPtr dialogHwnd,
        IntPtr dialogRoot,
        List<FileJumpCandidate> candidates,
        bool allowShellInject,
        FileJumpCandidateCollectionTicket collectionTicket,
        Action? afterPickerAssigned = null,
        long? requestStartedTick = null)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (dialogHwnd == IntPtr.Zero || !Win32.IsWindow(dialogHwnd)) return;

        var dialogRootNow = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        if (dialogRootNow == IntPtr.Zero || dialogRootNow != dialogRoot) return;

        // 采集在线程里异步完成；列表窗可能已通过 BeginInvoke 打开：避免再次直跳/调度造成 WPS Qt 路径重复导航
        if (_activeFileJumpPicker != null) return;
        if (_fileJumpPickerOpen.IsOpening) return;

        if (!IsForegroundFocusOnFileDialogRoot(dialogRootNow)) return;
        if (IsFileJumpNavigationSuppressed(dialogHwnd)) return;

        if (_fileJumpAutoInteraction.HasOpenedPicker(dialogRootNow)) return;

        if (candidates.Count == 0)
        {
            ScheduleAutoOpenFileJumpPickerRetry(dialogHwnd, dialogRootNow);
            return;
        }

        _fileJumpAutoOpenRetry.Clear();
        var prefer = PreferCandidateIndex(dialogHwnd, candidates);

        // A 方案：「自动跳转到最佳路径」与「自动弹出列表」可叠加 ——
        // 弹出列表的同时立刻直跳首条，用户能在列表里再换。
        var autoNavigate = _appSettings.FileJumpAutoOnFirstClick;
        if (autoNavigate)
        {
            NavigateToFolderInBackground(
                dialogHwnd,
                candidates[prefer].Path,
                allowShellInject,
                allowKeyboardFallback: false);
            _fileJumpAutoInteraction.MarkFirstJumpDone(dialogRootNow);
            DisarmFileJumpClickToNavigate();
        }

        ScheduleFileJumpPickerOpen(
            dialogHwnd,
            candidates.ToList(),
            prefer,
            armHotkeyDoubleTap: false,
            autoForegroundStickyMode: true,
            collectionTicket,
            afterPickerAssigned: () =>
            {
                _fileJumpAutoInteraction.MarkPickerOpened(dialogRootNow);
                afterPickerAssigned?.Invoke();
            },
            requestStartedTick: requestStartedTick);
    }

}
