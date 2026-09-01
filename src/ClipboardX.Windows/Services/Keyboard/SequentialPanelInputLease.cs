using System.Threading;

namespace ClipboardManager.Services;

/// <summary>
/// Keeps a parent panel visible but dormant while a sequential child panel owns input.
/// Disposing the lease pops the child and restores the parent. Chaining one lease per
/// parent/child edge gives nested panels normal last-in-first-out behavior.
/// </summary>
internal sealed class SequentialPanelInputLease : IDisposable
{
    private Action<bool>? _setParentCovered;

    private SequentialPanelInputLease(Action<bool> setParentCovered)
    {
        _setParentCovered = setParentCovered;
    }

    internal static SequentialPanelInputLease Begin(Action<bool> setParentCovered)
    {
        ArgumentNullException.ThrowIfNull(setParentCovered);
        setParentCovered(true);
        return new SequentialPanelInputLease(setParentCovered);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _setParentCovered, null)?.Invoke(false);
    }
}
