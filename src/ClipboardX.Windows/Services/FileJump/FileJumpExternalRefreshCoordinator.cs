namespace ClipboardManager;

internal sealed record FileJumpExternalRefreshRequest(
    List<FileJumpCandidate> Candidates,
    string? PreferredPath);

/// <summary>
/// Coalesces external candidate refreshes and prevents an older dispatcher-idle
/// callback from restoring data superseded by a newer refresh.
/// </summary>
internal sealed class FileJumpExternalRefreshCoordinator
{
    private static readonly TimeSpan StableDelay = TimeSpan.FromMilliseconds(90);
    private static readonly TimeSpan MovementDelay = TimeSpan.FromMilliseconds(220);

    private readonly FileJumpOneShotTimer _timer;
    private readonly Func<bool> _isLoaded;
    private readonly Func<bool> _isOwnerMoving;
    private readonly Action<Action> _postIdle;
    private readonly Action<FileJumpExternalRefreshRequest> _apply;
    private FileJumpExternalRefreshRequest? _pending;
    private int _version;

    internal FileJumpExternalRefreshCoordinator(
        FileJumpOneShotTimer timer,
        Func<bool> isLoaded,
        Func<bool> isOwnerMoving,
        Action<Action> postIdle,
        Action<FileJumpExternalRefreshRequest> apply)
    {
        _timer = timer;
        _isLoaded = isLoaded;
        _isOwnerMoving = isOwnerMoving;
        _postIdle = postIdle;
        _apply = apply;
    }

    internal void Submit(List<FileJumpCandidate> candidates, string? preferredPath)
    {
        _pending = new FileJumpExternalRefreshRequest(candidates, preferredPath);
        unchecked { _version++; }
        Schedule(_isOwnerMoving() ? MovementDelay : StableDelay);
    }

    internal void Flush()
    {
        if (_pending == null) return;

        unchecked { _version++; }
        Schedule(MovementDelay);
    }

    internal void Cancel()
    {
        unchecked { _version++; }
        _pending = null;
        _timer.Cancel();
    }

    private void Schedule(TimeSpan delay) => _timer.Schedule(delay, OnTimer);

    private void OnTimer()
    {
        if (!_isLoaded()) return;
        if (_isOwnerMoving())
        {
            Schedule(MovementDelay);
            return;
        }

        var scheduledVersion = _version;
        _postIdle(() => ApplyAtIdle(scheduledVersion));
    }

    private void ApplyAtIdle(int scheduledVersion)
    {
        if (!_isLoaded() || scheduledVersion != _version) return;
        if (_isOwnerMoving())
        {
            Schedule(MovementDelay);
            return;
        }

        var request = _pending;
        _pending = null;
        if (request != null)
            _apply(request);
    }
}
