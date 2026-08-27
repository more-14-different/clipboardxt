using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void ApplyDeferredFileJumpCandidates(
        IntPtr dialogHwnd,
        FileJumpCandidateCollectionTicket expectedTicket,
        FileJumpCandidateCollectionResult result)
    {
        if (result.Ticket != expectedTicket
            || result.Phase != FileJumpCandidateCollectionPhase.Final)
            return;

        if (result.Outcome == FileJumpCandidateCollectionOutcome.Failed)
        {
            ShellNavigateLog.Write(
                "filejump",
                $"Deferred candidate collection failed for {result.Ticket.Channel} at "
                + $"{result.FailureStage}: {result.FailureSummary}");
            return;
        }

        if (result.Outcome != FileJumpCandidateCollectionOutcome.Succeeded
            || _activeFileJumpPicker == null
            || !_activeFileJumpPicker.IsLoaded)
            return;

        TryJumpFileDialogRefreshPickerIfOpen(dialogHwnd, result.Candidates.ToList());
    }

    private void TryJumpFileDialogRefreshPickerIfOpen(IntPtr dialogHwnd, List<FileJumpCandidate> full)
    {
        if (_activeFileJumpPicker == null) return;
        var root = Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT);
        if (root == IntPtr.Zero || !ActivePickerMatchesDialog(root)) return;
        _activeFileJumpPicker.RefreshCandidatesFromExternal(full);
    }

    private void RefreshPickerCandidatesFromExternalManagers()
    {
        if (_activeFileJumpPicker == null) return;
        if (_appSettings == null) return;

        var dialogHwnd = _activeFileJumpPicker.OwnerDialogHwnd;
        if (dialogHwnd == IntPtr.Zero || !Win32.IsWindow(dialogHwnd)) return;

        var mem = _appSettings.LastFileDialogFolder?.Trim();
        var recentCapture = CopyRecentForJump(_appSettings);

        var gen = _fileJumpAutoSyncCollect.Advance();
        var dialogCapture = dialogHwnd;

        var th = new Thread(() =>
        {
            List<FileJumpCandidate> candidates;
            try
            {
                candidates = FileManagerPathCollector.CollectCandidates(dialogCapture, mem,
                    recentFolders: recentCapture);
            }
            catch { return; }

            Dispatcher.BeginInvoke(() =>
            {
                if (!_fileJumpAutoSyncCollect.IsCurrent(gen)) return;
                TryJumpFileDialogRefreshPickerIfOpen(dialogCapture, candidates);
            }, DispatcherPriority.Normal);
        })
        {
            IsBackground = true,
            Name = "ClipboardX-FileJump-RefreshOnExternal",
        };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
    }
}
