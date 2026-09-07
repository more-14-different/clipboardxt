namespace ClipboardManager;

/// <summary>
/// Remembers physical key-down events consumed by a low-level keyboard hook so
/// the matching key-up cannot reach the inactive window underneath the panel.
/// </summary>
internal sealed class ConsumedKeyReleaseTracker
{
    private readonly object _gate = new();
    private readonly Dictionary<uint, bool> _keys = [];

    public void NoteKeyDown(uint virtualKey, bool forwardKeyUpToNextHook = false)
    {
        lock (_gate)
        {
            if (_keys.TryGetValue(virtualKey, out var existing))
                _keys[virtualKey] = existing || forwardKeyUpToNextHook;
            else
                _keys.Add(virtualKey, forwardKeyUpToNextHook);
        }
    }

    public bool IsKeyDown(uint virtualKey)
    {
        lock (_gate)
            return _keys.ContainsKey(virtualKey);
    }

    public bool TryConsumeKeyUp(uint virtualKey) =>
        TryConsumeKeyUp(virtualKey, out _);

    public bool TryConsumeKeyUp(uint virtualKey, out bool forwardToNextHook)
    {
        lock (_gate)
        {
            if (!_keys.Remove(virtualKey, out forwardToNextHook))
            {
                forwardToNextHook = false;
                return false;
            }

            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
            _keys.Clear();
    }
}
