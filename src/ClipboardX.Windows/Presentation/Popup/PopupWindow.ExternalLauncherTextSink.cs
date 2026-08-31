namespace ClipboardManager;

public partial class PopupWindow
{
    // 0 表示无外部 overlay；其余为 enum + 1，以便用 Volatile.Read/Write。
    private int _externalLauncherOverlayTarget;
    private Func<bool>? _hasVisibleExplorerQuickFindForExternalSink;
    private Func<string, bool>? _insertExternalTextIntoExplorerQuickFind;
    private Action<bool>? _setExplorerQuickFindExternalLauncherOverlay;

    internal void ConfigureExplorerQuickFindExternalSinkInterop(
        Func<bool> hasVisibleSession,
        Func<string, bool> insertText,
        Action<bool> setExternalLauncherOverlay)
    {
        _hasVisibleExplorerQuickFindForExternalSink = hasVisibleSession;
        _insertExternalTextIntoExplorerQuickFind = insertText;
        _setExplorerQuickFindExternalLauncherOverlay = setExternalLauncherOverlay;
        if (Volatile.Read(ref _externalLauncherOverlayTarget) != 0)
            _setExplorerQuickFindExternalLauncherOverlay(true);
    }

    internal ClipboardXExternalTextTarget? TryBeginExternalLauncherTextOverlay()
    {
        ClipboardXExternalTextTarget target;
        if (_isPopupVisible)
            target = ClipboardXExternalTextTarget.Clipboard;
        else if (ActiveInputFileJumpPicker?.CanReceiveSearchPaste == true)
            target = ClipboardXExternalTextTarget.FileJump;
        else if (_hasVisibleExplorerQuickFindForExternalSink?.Invoke() == true)
            target = ClipboardXExternalTextTarget.ExplorerQuickFind;
        else
            target = ClipboardXExternalTextTarget.InputGuard;

        EndExternalLauncherTextOverlayCore();
        Volatile.Write(ref _externalLauncherOverlayTarget, (int)target + 1);
        _setExplorerQuickFindExternalLauncherOverlay?.Invoke(true);
        switch (target)
        {
            case ClipboardXExternalTextTarget.FileJump:
                ActiveInputFileJumpPicker?.SetExternalLauncherInteraction(true);
                break;
        }
        ClipboardDiagnosticsLog.Write($"external launcher overlay begin target={target}");
        return target;
    }

    internal bool TryInsertExternalLauncherText(
        ClipboardXExternalTextTarget target,
        string text)
    {
        if (string.IsNullOrEmpty(text)
            || Volatile.Read(ref _externalLauncherOverlayTarget) != (int)target + 1)
        {
            return false;
        }

        switch (target)
        {
            case ClipboardXExternalTextTarget.Clipboard when _isPopupVisible:
                InsertPastedSearchText(text);
                return true;
            case ClipboardXExternalTextTarget.FileJump
                when ActiveInputFileJumpPicker?.CanReceiveSearchPaste == true:
                ActiveInputFileJumpPicker.InsertPastedSearchText(text);
                return true;
            case ClipboardXExternalTextTarget.ExplorerQuickFind:
                return _insertExternalTextIntoExplorerQuickFind?.Invoke(text) == true;
            default:
                return false;
        }
    }

    internal void EndExternalLauncherTextOverlay(ClipboardXExternalTextTarget target)
    {
        if (Volatile.Read(ref _externalLauncherOverlayTarget) != (int)target + 1)
            return;
        EndExternalLauncherTextOverlayCore();
    }

    private void EndExternalLauncherTextOverlayCore()
    {
        var encoded = Interlocked.Exchange(ref _externalLauncherOverlayTarget, 0);
        if (encoded == 0) return;
        var target = (ClipboardXExternalTextTarget)(encoded - 1);
        _setExplorerQuickFindExternalLauncherOverlay?.Invoke(false);
        switch (target)
        {
            case ClipboardXExternalTextTarget.FileJump:
                ActiveInputFileJumpPicker?.SetExternalLauncherInteraction(false);
                break;
        }
        ClipboardDiagnosticsLog.Write($"external launcher overlay end target={target}");
    }
}
