namespace ClipboardManager;

internal enum FileJumpPickerOpenState
{
    Idle,
    Delayed,
    Opening,
    Active,
    Stopped,
}

internal readonly record struct FileJumpPickerOpenTicket(int Token);

internal sealed class FileJumpPickerOpenCoordinator
{
    private readonly object _gate = new();
    private readonly FileJumpOneShotTimer _timer;
    private readonly Action<Action> _postUi;
    private readonly LatestOperationTracker _operations = new();
    private FileJumpPickerOpenState _state = FileJumpPickerOpenState.Idle;
    private FileJumpPickerOpenTicket _ticket;
    private Func<FileJumpPickerOpenTicket, bool>? _tryOpen;

    internal FileJumpPickerOpenCoordinator(
        FileJumpOneShotTimer timer,
        Action<Action> postUi)
    {
        _timer = timer;
        _postUi = postUi;
    }

    internal bool IsOpening
    {
        get
        {
            lock (_gate)
                return _state == FileJumpPickerOpenState.Opening;
        }
    }

    internal bool IsPending
    {
        get
        {
            lock (_gate)
                return _state is FileJumpPickerOpenState.Delayed
                    or FileJumpPickerOpenState.Opening
                    or FileJumpPickerOpenState.Active;
        }
    }

    internal bool IsActive
    {
        get
        {
            lock (_gate)
                return _state == FileJumpPickerOpenState.Active;
        }
    }

    internal bool TrySchedule(
        TimeSpan delay,
        Func<FileJumpPickerOpenTicket, bool> tryOpen,
        out FileJumpPickerOpenTicket ticket)
    {
        var postAfterLock = delay == TimeSpan.Zero;
        lock (_gate)
        {
            if (_state is FileJumpPickerOpenState.Opening
                or FileJumpPickerOpenState.Active
                or FileJumpPickerOpenState.Stopped)
            {
                ticket = default;
                return false;
            }

            _timer.Cancel();
            ticket = new FileJumpPickerOpenTicket(_operations.Advance());
            _ticket = ticket;
            _tryOpen = tryOpen;
            _state = FileJumpPickerOpenState.Delayed;

            if (delay != TimeSpan.Zero)
            {
                var scheduledTicket = ticket;
                var scheduleState = 0;
                _timer.Schedule(delay, () =>
                {
                    if (Interlocked.CompareExchange(ref scheduleState, 2, 0) == 0)
                        return;

                    PostOpen(scheduledTicket);
                });
                postAfterLock = Interlocked.CompareExchange(
                    ref scheduleState,
                    1,
                    0) == 2;
            }
        }

        if (postAfterLock)
            PostOpen(ticket);
        return true;
    }

    internal void CancelPending()
    {
        lock (_gate)
        {
            if (_state != FileJumpPickerOpenState.Delayed) return;

            _timer.Cancel();
            _operations.Advance();
            _ticket = default;
            _tryOpen = null;
            _state = FileJumpPickerOpenState.Idle;
        }
    }

    internal void Invalidate()
    {
        lock (_gate)
        {
            _timer.Cancel();
            _operations.Advance();
            _ticket = default;
            _tryOpen = null;
            if (_state != FileJumpPickerOpenState.Stopped)
                _state = FileJumpPickerOpenState.Idle;
        }
    }

    internal void Close(FileJumpPickerOpenTicket ticket)
    {
        lock (_gate)
        {
            if (_state != FileJumpPickerOpenState.Active
                || ticket != _ticket
                || !_operations.IsCurrent(ticket.Token))
            {
                return;
            }

            _ticket = default;
            _tryOpen = null;
            _state = FileJumpPickerOpenState.Idle;
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            if (_state == FileJumpPickerOpenState.Stopped) return;

            _timer.Cancel();
            _operations.Advance();
            _ticket = default;
            _tryOpen = null;
            _state = FileJumpPickerOpenState.Stopped;
        }
    }

    private void PostOpen(FileJumpPickerOpenTicket ticket)
    {
        try
        {
            _postUi(() => TryOpen(ticket));
        }
        catch
        {
            lock (_gate)
            {
                if (_operations.IsCurrent(ticket.Token)
                    && _state == FileJumpPickerOpenState.Delayed)
                {
                    _ticket = default;
                    _tryOpen = null;
                    _state = FileJumpPickerOpenState.Idle;
                }
            }

            throw;
        }
    }

    private void TryOpen(FileJumpPickerOpenTicket ticket)
    {
        Func<FileJumpPickerOpenTicket, bool> tryOpen;
        lock (_gate)
        {
            if (!_operations.IsCurrent(ticket.Token)
                || _state != FileJumpPickerOpenState.Delayed)
            {
                return;
            }

            _state = FileJumpPickerOpenState.Opening;
            tryOpen = _tryOpen!;
            _tryOpen = null;
        }

        var shown = false;
        try
        {
            shown = tryOpen(ticket);
        }
        finally
        {
            lock (_gate)
            {
                if (_operations.IsCurrent(ticket.Token)
                    && _state == FileJumpPickerOpenState.Opening)
                {
                    _state = shown
                        ? FileJumpPickerOpenState.Active
                        : FileJumpPickerOpenState.Idle;
                }
            }
        }
    }
}
