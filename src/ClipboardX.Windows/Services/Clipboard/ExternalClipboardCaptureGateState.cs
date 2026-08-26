namespace ClipboardManager;

internal sealed class ExternalClipboardCaptureGateState(
    int maximumLeaseMilliseconds,
    int echoSuppressionMilliseconds)
{
    private readonly object _sync = new();
    private readonly Dictionary<string, long> _leaseExpiryByToken = new(StringComparer.Ordinal);
    private long _suppressUntilTick;

    internal void Begin(string token, long nowTick)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        lock (_sync)
        {
            PruneExpiredLeases(nowTick);
            _leaseExpiryByToken[token] = nowTick + maximumLeaseMilliseconds;
        }
    }

    internal void End(string token, long nowTick)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        lock (_sync)
        {
            PruneExpiredLeases(nowTick);
            if (_leaseExpiryByToken.Remove(token))
                _suppressUntilTick = Math.Max(
                    _suppressUntilTick,
                    nowTick + echoSuppressionMilliseconds);
        }
    }

    internal bool IsActive(long nowTick)
    {
        lock (_sync)
        {
            PruneExpiredLeases(nowTick);
            return _leaseExpiryByToken.Count > 0 || nowTick <= _suppressUntilTick;
        }
    }

    private void PruneExpiredLeases(long nowTick)
    {
        foreach (var expired in _leaseExpiryByToken
                     .Where(pair => pair.Value <= nowTick)
                     .ToArray())
        {
            _leaseExpiryByToken.Remove(expired.Key);
            _suppressUntilTick = Math.Max(
                _suppressUntilTick,
                expired.Value + echoSuppressionMilliseconds);
        }
    }
}
