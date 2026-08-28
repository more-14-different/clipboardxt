namespace ClipboardManager;

internal interface IExplorerNavigationHintSource : IDisposable
{
    void Start(IntPtr targetHwnd, Action hint);
    void Stop();
}

/// <summary>
/// Converts best-effort Explorer accessibility name/value events into one
/// generation-bound UI hint. It never reads the Explorer path itself.
/// </summary>
internal sealed class ExplorerNavigationWinEventHintSource : IExplorerNavigationHintSource
{
    private const long MinimumHintIntervalMilliseconds = 150;

    private readonly object _gate = new();
    private readonly Func<IntPtr, uint> _getProcessId;
    private readonly Func<uint, uint, Win32.WinEventDelegate, IntPtr> _installHook;
    private readonly Func<IntPtr, bool> _unhook;
    private readonly Func<IntPtr, IntPtr, bool> _belongsToTarget;
    private readonly Action<Action> _dispatch;
    private readonly Func<long> _getTickMilliseconds;
    private readonly Win32.WinEventDelegate _callback;
    private IntPtr _nameHook;
    private IntPtr _valueHook;
    private IntPtr _targetHwnd;
    private Action? _hint;
    private long _generation;
    private long _pendingGeneration;
    private long _lastHintTick;
    private bool _hasHintTick;
    private bool _dispatchPending;
    private bool _disposed;

    internal ExplorerNavigationWinEventHintSource(Action<Action> dispatch)
        : this(
            static hwnd =>
            {
                _ = Win32.GetWindowThreadProcessId(hwnd, out var processId);
                return processId;
            },
            static (eventType, processId, callback) => Win32.SetWinEventHook(
                eventType,
                eventType,
                IntPtr.Zero,
                callback,
                processId,
                0,
                Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS),
            Win32.UnhookWinEvent,
            static (target, candidate) =>
                target == candidate
                || Win32.IsChild(target, candidate)
                || Win32.GetAncestor(candidate, Win32.GA_ROOT) == target,
            dispatch,
            static () => Environment.TickCount64)
    {
    }

    internal ExplorerNavigationWinEventHintSource(
        Func<IntPtr, uint> getProcessId,
        Func<uint, uint, Win32.WinEventDelegate, IntPtr> installHook,
        Func<IntPtr, bool> unhook,
        Func<IntPtr, IntPtr, bool> belongsToTarget,
        Action<Action> dispatch,
        Func<long> getTickMilliseconds)
    {
        _getProcessId = getProcessId;
        _installHook = installHook;
        _unhook = unhook;
        _belongsToTarget = belongsToTarget;
        _dispatch = dispatch;
        _getTickMilliseconds = getTickMilliseconds;
        _callback = OnWinEvent;
    }

    public void Start(IntPtr targetHwnd, Action hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        Stop();

        long generation;
        lock (_gate)
        {
            if (_disposed || targetHwnd == IntPtr.Zero) return;
            _generation = unchecked(_generation + 1);
            generation = _generation;
            _targetHwnd = targetHwnd;
            _hint = hint;
            _hasHintTick = false;
        }

        uint processId;
        try { processId = _getProcessId(targetHwnd); }
        catch
        {
            StopIfCurrent(generation, targetHwnd);
            return;
        }
        if (processId == 0)
        {
            StopIfCurrent(generation, targetHwnd);
            return;
        }

        var nameHook = TryInstall(Win32.EVENT_OBJECT_NAMECHANGE, processId);
        var valueHook = TryInstall(Win32.EVENT_OBJECT_VALUECHANGE, processId);
        var stale = false;
        lock (_gate)
        {
            if (_disposed || generation != _generation || targetHwnd != _targetHwnd)
            {
                stale = true;
            }
            else
            {
                _nameHook = nameHook;
                _valueHook = valueHook;
            }
        }
        if (!stale) return;
        SafeUnhook(nameHook);
        SafeUnhook(valueHook);
    }

    public void Stop() => StopCore(dispose: false);

    public void Dispose() => StopCore(dispose: true);

    private void StopCore(bool dispose)
    {
        IntPtr nameHook;
        IntPtr valueHook;
        lock (_gate)
        {
            if (_disposed) return;
            if (dispose) _disposed = true;
            nameHook = _nameHook;
            valueHook = _valueHook;
            _nameHook = IntPtr.Zero;
            _valueHook = IntPtr.Zero;
            _generation = unchecked(_generation + 1);
            _targetHwnd = IntPtr.Zero;
            _hint = null;
            _dispatchPending = false;
            _pendingGeneration = 0;
            _hasHintTick = false;
        }

        SafeUnhook(nameHook);
        SafeUnhook(valueHook);
    }

    private IntPtr TryInstall(uint eventType, uint processId)
    {
        try
        {
            return _installHook(eventType, processId, _callback);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint eventThread,
        uint eventTime)
    {
        try
        {
            HandleWinEvent(
                hWinEventHook,
                eventType,
                hwnd,
                idObject,
                idChild,
                eventThread,
                eventTime);
        }
        catch
        {
            // A best-effort native hint must never escape through the WinEvent ABI.
        }
    }

    private void HandleWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint eventThread,
        uint eventTime)
    {
        _ = hWinEventHook;
        _ = idObject;
        _ = idChild;
        _ = eventThread;
        _ = eventTime;

        long generation;
        IntPtr targetHwnd;
        lock (_gate)
        {
            if (_disposed
                || _targetHwnd == IntPtr.Zero
                || hwnd == IntPtr.Zero
                || (eventType != Win32.EVENT_OBJECT_NAMECHANGE
                    && eventType != Win32.EVENT_OBJECT_VALUECHANGE))
            {
                return;
            }

            generation = _generation;
            targetHwnd = _targetHwnd;
        }

        bool belongs;
        try { belongs = _belongsToTarget(targetHwnd, hwnd); }
        catch { return; }
        if (!belongs) return;
        long now;
        try { now = _getTickMilliseconds(); }
        catch { return; }

        lock (_gate)
        {
            if (_disposed
                || generation != _generation
                || targetHwnd != _targetHwnd)
            {
                return;
            }
            if (_hasHintTick
                && now - _lastHintTick >= 0
                && now - _lastHintTick < MinimumHintIntervalMilliseconds)
            {
                return;
            }

            if (_dispatchPending) return;
            _hasHintTick = true;
            _lastHintTick = now;
            _dispatchPending = true;
            _pendingGeneration = generation;
        }

        try
        {
            _dispatch(() => Deliver(generation));
        }
        catch
        {
            lock (_gate)
            {
                if (_pendingGeneration != generation) return;
                _dispatchPending = false;
                _pendingGeneration = 0;
            }
        }
    }

    private void Deliver(long generation)
    {
        Action? hint;
        lock (_gate)
        {
            if (_disposed
                || generation != _generation
                || generation != _pendingGeneration
                || _targetHwnd == IntPtr.Zero)
            {
                return;
            }

            _dispatchPending = false;
            _pendingGeneration = 0;
            hint = _hint;
        }

        try { hint?.Invoke(); }
        catch { }
    }

    private void SafeUnhook(IntPtr hook)
    {
        if (hook == IntPtr.Zero) return;
        try { _ = _unhook(hook); }
        catch { }
    }

    private void StopIfCurrent(long generation, IntPtr targetHwnd)
    {
        lock (_gate)
        {
            if (_disposed
                || generation != _generation
                || targetHwnd != _targetHwnd)
            {
                return;
            }

            _generation = unchecked(_generation + 1);
            _targetHwnd = IntPtr.Zero;
            _hint = null;
            _dispatchPending = false;
            _pendingGeneration = 0;
            _hasHintTick = false;
        }
    }
}
