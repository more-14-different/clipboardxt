namespace ClipboardManager;

/// <summary>
/// Remembers physical key-down events consumed by a low-level keyboard hook so
/// the matching key-up cannot reach the inactive window underneath the panel.
/// </summary>
internal sealed class ConsumedKeyReleaseTracker
{
    private readonly object _gate = new();
    private readonly HashSet<uint> _keys = [];

    public void NoteKeyDown(uint virtualKey)
    {
        lock (_gate)
            _keys.Add(virtualKey);
    }

    public bool TryConsumeKeyUp(uint virtualKey)
    {
        lock (_gate)
            return _keys.Remove(virtualKey);
    }

    public void Clear()
    {
        lock (_gate)
            _keys.Clear();
    }
}
