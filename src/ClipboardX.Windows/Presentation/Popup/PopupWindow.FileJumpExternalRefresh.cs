using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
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
