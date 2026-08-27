namespace ClipboardManager;

internal readonly record struct FileJumpHotkeyResultUiState(
    IntPtr CapturedDialogHwnd,
    IntPtr CapturedRootHwnd,
    bool CapturedDialogStillClassified,
    IntPtr CurrentDialogRootHwnd,
    bool HasActivePicker,
    bool ActivePickerDialogStillClassified,
    IntPtr ActivePickerRootHwnd,
    bool ForegroundFocusOnCapturedRoot);

/// <summary>
/// Decides whether a completed hotkey collection still belongs to the UI that
/// initiated it. Native HWND inspection remains in the presentation adapter.
/// </summary>
internal static class FileJumpHotkeyResultAdmissionPolicy
{
    internal static bool CanApply(FileJumpHotkeyResultUiState state)
    {
        if (state.CapturedDialogHwnd == IntPtr.Zero
            || state.CapturedRootHwnd == IntPtr.Zero
            || !state.CapturedDialogStillClassified
            || state.CurrentDialogRootHwnd != state.CapturedRootHwnd)
        {
            return false;
        }

        return state.HasActivePicker
            ? state.ActivePickerDialogStillClassified
              && state.ActivePickerRootHwnd == state.CapturedRootHwnd
            : state.ForegroundFocusOnCapturedRoot;
    }
}
