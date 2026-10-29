using ClipboardManager.Models;
using ClipboardManager.Services;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow
{
    private FileDialogJumpPickerWindow? _noActivateFileJumpShell;
    private FileDialogJumpPickerWindow? _activatingFileJumpShell;
    private DispatcherOperation? _fileJumpShellWarmUpOperation;

    internal void ScheduleFileJumpPickerShellWarmUp()
    {
        if (_appSettings == null || Dispatcher.HasShutdownStarted) return;

        _fileJumpShellWarmUpOperation?.Abort();
        _fileJumpShellWarmUpOperation = Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                _fileJumpShellWarmUpOperation = null;
                EnsureFileJumpPickerShell(noActivate: true);
                EnsureFileJumpPickerShell(noActivate: false);
            });
    }

    private void EnsureFileJumpPickerShell(bool noActivate)
    {
        if (_appSettings == null) return;
        ref FileDialogJumpPickerWindow? slot = ref (noActivate
            ? ref _noActivateFileJumpShell
            : ref _activatingFileJumpShell);
        if (slot != null) return;

        try
        {
            var shell = FileDialogJumpPickerWindow.CreateUnboundShell(
                _appSettings,
                noActivate);
            if (!shell.WarmUpUnboundShell())
            {
                try { shell.Close(); } catch { }
                return;
            }
            slot = shell;
            ClipboardDiagnosticsLog.Write(
                $"filejump.perf resident_shell_ready noActivate={noActivate} nativeWarmed=true");
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"filejump.perf resident_shell_failed noActivate={noActivate} " +
                $"error={ex.GetType().Name}:{ex.Message}");
        }
    }

    private FileDialogJumpPickerWindow CreateFileJumpPicker(
        IReadOnlyList<FileJumpCandidate> collectorItems,
        int preferSelectedIndex,
        int mouseScreenX,
        int mouseScreenY,
        AppSettings settings,
        IntPtr fileDialogOwnerHwnd,
        bool autoForegroundStickyMode = false,
        IntPtr standaloneTargetHwnd = default,
        Func<string, IntPtr, Task>? standalonePasteCallback = null,
        Func<string, Task>? dialogCopyCallback = null,
        TargetFolderPickerPurpose purpose = TargetFolderPickerPurpose.Navigate,
        Func<IReadOnlyList<string>, Task>? targetFolderCallback = null,
        PanelPresentationTrace? presentationTrace = null)
    {
        var noActivate = standaloneTargetHwnd != IntPtr.Zero
                         || purpose != TargetFolderPickerPurpose.Navigate;
        ref FileDialogJumpPickerWindow? slot = ref (noActivate
            ? ref _noActivateFileJumpShell
            : ref _activatingFileJumpShell);
        var picker = slot;
        slot = null;

        if (picker != null)
        {
            picker.BindSession(
                collectorItems,
                preferSelectedIndex,
                mouseScreenX,
                mouseScreenY,
                fileDialogOwnerHwnd,
                autoForegroundStickyMode,
                standaloneTargetHwnd,
                standalonePasteCallback,
                dialogCopyCallback,
                purpose,
                targetFolderCallback);
            presentationTrace?.Mark("window_rebound", $"noActivate={noActivate}");
        }
        else
        {
            picker = new FileDialogJumpPickerWindow(
                collectorItems,
                preferSelectedIndex,
                mouseScreenX,
                mouseScreenY,
                settings,
                fileDialogOwnerHwnd,
                autoForegroundStickyMode,
                standaloneTargetHwnd,
                standalonePasteCallback,
                dialogCopyCallback,
                purpose,
                targetFolderCallback);
            presentationTrace?.Mark("window_constructed", $"noActivate={noActivate}");
        }

        if (presentationTrace != null)
            picker.BeginPresentationTrace(presentationTrace);

        // Replenish the detached shell after the current request leaves the hot
        // path.  Active windows keep their existing close/lifetime semantics.
        ScheduleFileJumpPickerShellWarmUp();
        return picker;
    }
}
