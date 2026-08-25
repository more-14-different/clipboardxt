namespace ClipboardManager;

internal enum BatchPasteGlobalPasteAction
{
    None,
    AdvanceQueue,
    SwitchModeOff
}

/// <summary>
/// Owns queue-completion follow-up state and debounce for global paste-key
/// events observed after the popup has closed.
/// </summary>
internal sealed class BatchPasteCompletionController
{
    private long _lastGlobalPasteActionTick;

    public bool IsAwaitingNextPasteToSwitchOff { get; private set; }

    public void ClearAwaitingSwitchOff() => IsAwaitingNextPasteToSwitchOff = false;

    public void MarkAwaitingSwitchOff() => IsAwaitingNextPasteToSwitchOff = true;

    public BatchPasteGlobalPasteAction ResolveGlobalPasteAction(
        BatchPasteQueueMode mode,
        int queueCount,
        bool autoSwitchOff,
        long now,
        long debounceMilliseconds)
    {
        var action = mode switch
        {
            BatchPasteQueueMode.Fifo or BatchPasteQueueMode.Lifo
                when queueCount == 0
                    && autoSwitchOff
                    && IsAwaitingNextPasteToSwitchOff => BatchPasteGlobalPasteAction.SwitchModeOff,
            not BatchPasteQueueMode.Off
                when queueCount > 0 => BatchPasteGlobalPasteAction.AdvanceQueue,
            _ => BatchPasteGlobalPasteAction.None
        };

        if (action == BatchPasteGlobalPasteAction.None
            || now - _lastGlobalPasteActionTick <= debounceMilliseconds)
        {
            return BatchPasteGlobalPasteAction.None;
        }

        _lastGlobalPasteActionTick = now;
        return action;
    }
}
