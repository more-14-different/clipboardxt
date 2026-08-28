using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void StartExplorerPathMonitoring(IntPtr foregroundHwnd)
    {
        var explorerFrame = FileManagerPathCollector.TryFindExplorerCabinetFrame(foregroundHwnd);
        if (explorerFrame == IntPtr.Zero)
        {
            StopExplorerPathMonitoring();
            return;
        }

        _explorerNavigationHints.Stop();
        _explorerPathPollCoordinator.Start(explorerFrame);
        _explorerNavigationHints.Start(
            explorerFrame,
            () => _explorerPathPollCoordinator.RequestRead(
                ExplorerPathReadTrigger.NavigationHint));
    }

    private void StopExplorerPathMonitoring()
    {
        _explorerNavigationHints.Stop();
        _explorerPathPollCoordinator.Stop();
    }

    private bool CanMonitorExplorerPath(IntPtr explorerHwnd)
    {
        return _activeFileJumpPicker != null
               && explorerHwnd != IntPtr.Zero
               && Win32.IsWindow(explorerHwnd)
               && Win32.GetForegroundWindow() == explorerHwnd;
    }

    private void OnExplorerPathChanged(IntPtr _, string __) =>
        RefreshPickerCandidatesFromExternalManagers();

    private static void LogExplorerPathPollTelemetry(
        ExplorerPathPollTelemetrySnapshot snapshot) =>
        ClipboardDiagnosticsLog.Write(
            $"explorer path poll hwnd=0x{snapshot.TargetHwnd.ToInt64():X} reads={snapshot.ReadCount} " +
            $"signals=baseline:{snapshot.BaselineSignals},timer:{snapshot.TimerSignals},hint:{snapshot.NavigationHintSignals} " +
            $"coalesced={snapshot.CoalescedSignals} reads=timer:{snapshot.TimerReads},hint:{snapshot.NavigationHintReads}," +
            $"hintChanged:{snapshot.NavigationHintChangedObservations} observations=baseline:{snapshot.BaselineObservations}," +
            $"unchanged:{snapshot.UnchangedObservations},unavailable:{snapshot.UnavailableObservations},changed:{snapshot.ChangedObservations} " +
            $"ms=p50:{snapshot.P50Milliseconds},p90:{snapshot.P90Milliseconds},p99:{snapshot.P99Milliseconds},max:{snapshot.MaxMilliseconds}");
}
