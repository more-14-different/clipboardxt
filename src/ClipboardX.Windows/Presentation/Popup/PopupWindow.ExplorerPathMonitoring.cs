using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void StartExplorerPathMonitoring(IntPtr foregroundHwnd)
    {
        var explorerFrame = FileManagerPathCollector.TryFindExplorerCabinetFrame(foregroundHwnd);
        if (explorerFrame == IntPtr.Zero)
        {
            _explorerPathPollCoordinator.Stop();
            return;
        }

        _explorerPathPollCoordinator.Start(explorerFrame);
    }

    private void StopExplorerPathMonitoring() => _explorerPathPollCoordinator.Stop();

    private bool CanMonitorExplorerPath(IntPtr explorerHwnd)
    {
        return _activeFileJumpPicker != null
               && explorerHwnd != IntPtr.Zero
               && Win32.IsWindow(explorerHwnd)
               && Win32.GetForegroundWindow() == explorerHwnd;
    }

    private void OnExplorerPathChanged(IntPtr _, string __) =>
        RefreshPickerCandidatesFromExternalManagers();
}
