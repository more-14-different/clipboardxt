using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void TryAutoOpenFileJumpPickerWhenDialogForeground(IntPtr foregroundHwnd)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (foregroundHwnd == IntPtr.Zero) return;

        _fileJumpAutoOpenDebounceTimer?.Stop();
        _fileJumpAutoOpenDebounceTimer = null;
        var hwndCapture = foregroundHwnd;
        var delayMs = Math.Clamp(_appSettings.FileJumpPickerShowDelayMs, 0, 10000);
        // 打开/保存窗到前台时，系统常在极短时间内多次触发；延时为 0 时仍用约一帧的防抖合并，避免并行多个 STA 采集线程。
        // 原先固定 80ms 会明显拖慢「立即弹出」的体感。
        var effectiveMs = delayMs <= 0 ? 16 : delayMs;

        _fileJumpAutoOpenDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(effectiveMs) };
        _fileJumpAutoOpenDebounceTimer.Tick += (_, _) =>
        {
            _fileJumpAutoOpenDebounceTimer?.Stop();
            _fileJumpAutoOpenDebounceTimer = null;
            try
            {
                TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(hwndCapture);
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce: " + ex);
            }
        };
        _fileJumpAutoOpenDebounceTimer.Start();
    }

    private void ScheduleAutoOpenFileJumpPickerRetry(IntPtr dialogHwnd, IntPtr dialogRoot)
    {
        if (dialogHwnd == IntPtr.Zero || dialogRoot == IntPtr.Zero) return;
        if (!_fileJumpAutoOpenRetry.TryGetNextDelay(dialogRoot, out var retryDelayMs)) return;
        _fileJumpAutoOpenDebounceTimer?.Stop();
        _fileJumpAutoOpenDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(retryDelayMs)
        };
        var capturedDialog = dialogHwnd;
        _fileJumpAutoOpenDebounceTimer.Tick += (_, _) =>
        {
            _fileJumpAutoOpenDebounceTimer?.Stop();
            _fileJumpAutoOpenDebounceTimer = null;
            TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(capturedDialog);
        };
        _fileJumpAutoOpenDebounceTimer.Start();
    }

    /// <summary>
    /// 对话框成为前台并经过短延时后：按设置自动弹出跳转列表或直跳最优路径（与 FileJumpPickerAutoPopup 一致，含仅 1 条候选）。
    /// </summary>
    private void TryAutoOpenFileJumpPickerWhenDialogForegroundAfterDebounce(IntPtr foregroundHwnd)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (foregroundHwnd == IntPtr.Zero) return;
        if (_fileJumpPickerOpenInProgress && _activeFileJumpPicker == null) return;
        if (_activeFileJumpPicker != null) return;

        if (_fileJumpAutoInteraction.PickerOpenedRoot != IntPtr.Zero
            && !Win32.IsWindow(_fileJumpAutoInteraction.PickerOpenedRoot))
            _fileJumpAutoInteraction.ClearPickerOpened();

        var fgNow = Win32.GetForegroundWindow();
        var dialogHwnd = ResolveFileJumpTargetHwndInternal(fgNow);
        if (dialogHwnd == IntPtr.Zero) return;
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

        var gen = _fileJumpAutoForegroundCollect.Advance();
        var dialogHwndCapture = dialogHwnd;
        var dialogRootCapture = dialogRoot;
        var memCapture = mem;
        var recentCapture = CopyRecentForJump(_appSettings);
        var allowCapture = allowShellInject;

        void StaCollect()
        {
            if (!_fileJumpAutoForegroundCollect.IsCurrent(gen)) return;
            List<FileJumpCandidate> quick;
            try
            {
                quick = FileManagerPathCollector.CollectCandidates(dialogHwndCapture, memCapture,
                    skipAlternateUiAutomation: true, stopAfterCandidateCount: 2,
                    shouldAbort: () => !_fileJumpAutoForegroundCollect.IsCurrent(gen),
                    recentFolders: recentCapture);
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "CollectCandidates quick (auto fg): " + ex);
                quick = new List<FileJumpCandidate>();
            }

            if (!_fileJumpAutoForegroundCollect.IsCurrent(gen)) return;

            if (quick.Count >= 2)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (!_fileJumpAutoForegroundCollect.IsCurrent(gen)) return;
                    TryAutoOpenFileJumpPickerAfterCollect(
                        dialogHwndCapture,
                        dialogRootCapture,
                        quick,
                        allowCapture,
                        afterPickerAssigned: () =>
                            StartFullCollectForAutoForeground(dialogHwndCapture, memCapture, recentCapture, gen));
                }, DispatcherPriority.Input);
                return;
            }

            if (!_fileJumpAutoForegroundCollect.IsCurrent(gen)) return;

            List<FileJumpCandidate> candidates;
            try
            {
                candidates = FileManagerPathCollector.CollectCandidates(dialogHwndCapture, memCapture,
                    shouldAbort: () => !_fileJumpAutoForegroundCollect.IsCurrent(gen),
                    recentFolders: recentCapture);
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "CollectCandidates (auto fg): " + ex);
                candidates = new List<FileJumpCandidate>();
            }

            Dispatcher.BeginInvoke(() =>
            {
                if (!_fileJumpAutoForegroundCollect.IsCurrent(gen)) return;
                TryAutoOpenFileJumpPickerAfterCollect(dialogHwndCapture, dialogRootCapture, candidates, allowCapture);
            }, DispatcherPriority.Normal);
        }

        var th = new Thread(StaCollect)
        {
            IsBackground = true,
            Name = "ClipboardX-FileJump-AutoFg-Collect",
        };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
    }

    private void TryAutoOpenFileJumpPickerAfterCollect(
        IntPtr dialogHwnd,
        IntPtr dialogRoot,
        List<FileJumpCandidate> candidates,
        bool allowShellInject,
        Action? afterPickerAssigned = null)
    {
        if (_appSettings == null || !_appSettings.FileJumpPickerOpenWhenDialogForeground) return;
        if (dialogHwnd == IntPtr.Zero || !Win32.IsWindow(dialogHwnd)) return;

        var dialogRootNow = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        if (dialogRootNow == IntPtr.Zero || dialogRootNow != dialogRoot) return;

        // 采集在线程里异步完成；列表窗可能已通过 BeginInvoke 打开：避免再次直跳/调度造成 WPS Qt 路径重复导航
        if (_activeFileJumpPicker != null) return;
        if (_fileJumpPickerOpenInProgress) return;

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
        _fileJumpAutoInteraction.MarkPickerOpened(dialogRootNow);

        // A 方案：「自动跳转到最佳路径」与「自动弹出列表」可叠加 ——
        // 弹出列表的同时立刻直跳首条，用户能在列表里再换。
        var autoNavigate = _appSettings.FileJumpAutoOnFirstClick;
        if (autoNavigate)
        {
            NavigateToFolderInBackground(dialogHwnd, candidates[prefer].Path, allowShellInject);
            _fileJumpAutoInteraction.MarkFirstJumpDone(dialogRootNow);
            DisarmFileJumpClickToNavigate();
        }

        ScheduleFileJumpPickerOpen(dialogHwnd, candidates.ToList(), prefer, armHotkeyDoubleTap: false, allowShellInject,
            autoForegroundStickyMode: true, afterPickerAssigned);
    }

}
