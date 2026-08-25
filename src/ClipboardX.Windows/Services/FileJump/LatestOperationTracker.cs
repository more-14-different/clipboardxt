namespace ClipboardManager;

/// <summary>
/// Issues changing tokens so asynchronous work can discard
/// results superseded by a newer operation.
/// </summary>
internal sealed class LatestOperationTracker
{
    public int Current { get; private set; }

    public int Advance()
    {
        unchecked
        {
            Current++;
        }

        return Current;
    }

    public bool IsCurrent(int token) => token == Current;
}
