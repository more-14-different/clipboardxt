namespace ClipboardManager;

internal readonly record struct PasteExecutionSnapshot(
    bool IsPasteInProgress,
    bool IsSequentialHold);

/// <summary>
/// Owns paste-in-progress and sequential-hold lifecycle state shared by
/// clipboard monitoring, keyboard hooks, and asynchronous paste completion.
/// </summary>
internal sealed class PasteExecutionTracker
{
    private int _pasteInProgress;
    private int _sequentialHold;

    public bool IsPasteInProgress => Volatile.Read(ref _pasteInProgress) != 0;

    public bool IsSequentialHold => Volatile.Read(ref _sequentialHold) != 0;

    public void BeginPaste() => Volatile.Write(ref _pasteInProgress, 1);

    public void EndPaste() => Volatile.Write(ref _pasteInProgress, 0);

    public void BeginSequentialHold() => Volatile.Write(ref _sequentialHold, 1);

    public void EndSequentialHoldAndPaste()
    {
        Volatile.Write(ref _sequentialHold, 0);
        Volatile.Write(ref _pasteInProgress, 0);
    }

    public void EndPasteUnlessSequentialHold()
    {
        if (!IsSequentialHold)
            EndPaste();
    }

    public PasteExecutionSnapshot Capture() =>
        new(IsPasteInProgress, IsSequentialHold);

    public void Restore(PasteExecutionSnapshot snapshot)
    {
        Volatile.Write(ref _sequentialHold, snapshot.IsSequentialHold ? 1 : 0);
        Volatile.Write(ref _pasteInProgress, snapshot.IsPasteInProgress ? 1 : 0);
    }
}
