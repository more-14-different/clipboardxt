namespace ClipboardManager;

internal enum PendingPanelInputTarget
{
    None,
    Clipboard,
    FileJump,
}

internal readonly record struct PendingPanelInputTicket(
    long Generation,
    PendingPanelInputTarget Target);

internal readonly record struct PendingPanelInputCompletion(
    bool Accepted,
    string Text);

/// <summary>
/// Owns ordinary typing during the interval between a panel hotkey and the
/// panel-specific keyboard owner becoming ready. Physical key events are
/// swallowed by the caller; printable characters are retained for replay.
/// </summary>
internal sealed class PendingPanelInputOwner
{
    private readonly object _gate = new();
    private readonly int _maxBufferedCharacters;
    private long _generation;
    private PendingPanelInputTarget _target;
    private long _expiresAtTick;
    private readonly List<char> _characters = [];

    public PendingPanelInputOwner(int maxBufferedCharacters = SearchEditorText.MaxLength)
    {
        _maxBufferedCharacters = Math.Max(1, maxBufferedCharacters);
    }

    public bool IsActive
    {
        get
        {
            lock (_gate)
                return _target != PendingPanelInputTarget.None;
        }
    }

    public PendingPanelInputTarget CurrentTarget
    {
        get
        {
            lock (_gate)
                return _target;
        }
    }

    public PendingPanelInputTicket BeginOrContinue(
        PendingPanelInputTarget target,
        long now,
        int timeoutMilliseconds)
    {
        if (target == PendingPanelInputTarget.None)
            throw new ArgumentOutOfRangeException(nameof(target));

        lock (_gate)
        {
            if (_target != target || IsExpired(now))
            {
                _generation++;
                _target = target;
                _characters.Clear();
            }

            _expiresAtTick = now + Math.Max(250, timeoutMilliseconds);
            return new PendingPanelInputTicket(_generation, _target);
        }
    }

    /// <summary>
    /// Returns true only for printable text captured by the current ticket.
    /// Function keys and other untranslatable keys are outside panel input
    /// ownership and must continue through the global hook chain.
    /// </summary>
    public bool TryCapture(char? character, long now)
    {
        lock (_gate)
        {
            if (_target == PendingPanelInputTarget.None)
                return false;
            if (IsExpired(now))
            {
                ClearCore();
                return false;
            }

            if (character is not { } value || char.IsControl(value))
                return false;

            if (_characters.Count < _maxBufferedCharacters)
                _characters.Add(value);

            return true;
        }
    }

    public PendingPanelInputCompletion Complete(PendingPanelInputTicket ticket)
    {
        lock (_gate)
        {
            if (!Matches(ticket))
                return new PendingPanelInputCompletion(false, "");

            var text = new string(_characters.ToArray());
            ClearCore();
            return new PendingPanelInputCompletion(true, text);
        }
    }

    public bool TryExpire(long now)
    {
        lock (_gate)
        {
            if (_target == PendingPanelInputTarget.None || !IsExpired(now))
                return false;
            ClearCore();
            return true;
        }
    }

    public bool Cancel(PendingPanelInputTicket ticket)
    {
        lock (_gate)
        {
            if (!Matches(ticket)) return false;
            ClearCore();
            return true;
        }
    }

    public bool Cancel(PendingPanelInputTarget target)
    {
        lock (_gate)
        {
            if (_target != target) return false;
            ClearCore();
            return true;
        }
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_target == PendingPanelInputTarget.None) return false;
            ClearCore();
            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
            ClearCore();
    }

    private bool Matches(PendingPanelInputTicket ticket) =>
        _target != PendingPanelInputTarget.None
        && ticket.Generation == _generation
        && ticket.Target == _target;

    private bool IsExpired(long now) =>
        _expiresAtTick != 0 && now >= _expiresAtTick;

    private void ClearCore()
    {
        _target = PendingPanelInputTarget.None;
        _expiresAtTick = 0;
        _characters.Clear();
    }
}
