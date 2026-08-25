using System.Threading;

namespace ClipboardManager;

internal sealed class EntryPreviewImageNavigator
{
    private static readonly Snapshot Empty = new(null, 0, 0);
    private Snapshot _snapshot = Empty;

    public int CurrentIndex => Volatile.Read(ref _snapshot).CurrentIndex;

    public int ImageCount => Volatile.Read(ref _snapshot).ImageCount;

    public bool CanNavigate => Volatile.Read(ref _snapshot).ImageCount > 1;

    public void SelectSource(ClipboardEntry? source)
    {
        var current = Volatile.Read(ref _snapshot);
        if (ReferenceEquals(current.Source, source)) return;

        Volatile.Write(ref _snapshot, new Snapshot(source, 0, 0));
    }

    public void SetImageCount(int imageCount)
    {
        var normalizedCount = Math.Max(0, imageCount);
        var current = Volatile.Read(ref _snapshot);
        var normalizedIndex = normalizedCount > 0
            ? current.CurrentIndex % normalizedCount
            : 0;
        Volatile.Write(
            ref _snapshot,
            new Snapshot(current.Source, normalizedCount, normalizedIndex));
    }

    public bool TryMove(int delta)
    {
        var current = Volatile.Read(ref _snapshot);
        if (current.ImageCount <= 1) return false;

        var nextIndex = ((current.CurrentIndex + delta) % current.ImageCount + current.ImageCount)
            % current.ImageCount;
        Volatile.Write(
            ref _snapshot,
            new Snapshot(current.Source, current.ImageCount, nextIndex));
        return true;
    }

    public void Clear() => Volatile.Write(ref _snapshot, Empty);

    private sealed record Snapshot(
        ClipboardEntry? Source,
        int ImageCount,
        int CurrentIndex);
}
