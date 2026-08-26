namespace ClipboardManager.Services;

internal sealed record ExplorerSelectionReadResult
{
    private ExplorerSelectionReadResult(bool isAvailable, IReadOnlyList<string> paths)
    {
        IsAvailable = isAvailable;
        Paths = paths;
    }

    internal bool IsAvailable { get; }
    internal bool CanFallback => !IsAvailable;
    internal IReadOnlyList<string> Paths { get; }

    internal static ExplorerSelectionReadResult Available(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new ExplorerSelectionReadResult(true, paths.ToArray());
    }

    internal static ExplorerSelectionReadResult Unavailable() =>
        new(false, Array.Empty<string>());
}
