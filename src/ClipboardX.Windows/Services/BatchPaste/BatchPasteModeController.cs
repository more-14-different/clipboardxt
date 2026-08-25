namespace ClipboardManager;

internal readonly record struct BatchPasteModeTransition(
    BatchPasteQueueMode Previous,
    BatchPasteQueueMode Current)
{
    public bool Changed => Previous != Current;
}

internal sealed class BatchPasteModeController
{
    private const long CycleDebounceMilliseconds = 45;

    private long _lastCycleTick;

    public BatchPasteQueueMode Mode { get; private set; } = BatchPasteQueueMode.Off;

    public void Load(string? persistedMode)
    {
        Mode = Enum.TryParse<BatchPasteQueueMode>(persistedMode, true, out var mode)
            ? mode
            : BatchPasteQueueMode.Off;
        _lastCycleTick = 0;
    }

    public BatchPasteModeTransition Set(BatchPasteQueueMode mode)
    {
        var transition = new BatchPasteModeTransition(Mode, mode);
        Mode = mode;
        return transition;
    }

    public bool TryGetNextCycleMode(long now, out BatchPasteQueueMode mode)
    {
        if (now - _lastCycleTick < CycleDebounceMilliseconds)
        {
            mode = Mode;
            return false;
        }

        _lastCycleTick = now;
        mode = Mode switch
        {
            BatchPasteQueueMode.Off => BatchPasteQueueMode.Lifo,
            BatchPasteQueueMode.Lifo => BatchPasteQueueMode.Fifo,
            _ => BatchPasteQueueMode.Off
        };
        return true;
    }

    public static BatchPasteQueueMode FromTabIndex(int selectedIndex) => selectedIndex switch
    {
        1 => BatchPasteQueueMode.Fifo,
        2 => BatchPasteQueueMode.Lifo,
        _ => BatchPasteQueueMode.Off
    };

    public static int ToTabIndex(BatchPasteQueueMode mode) => mode switch
    {
        BatchPasteQueueMode.Fifo => 1,
        BatchPasteQueueMode.Lifo => 2,
        _ => 0
    };
}
