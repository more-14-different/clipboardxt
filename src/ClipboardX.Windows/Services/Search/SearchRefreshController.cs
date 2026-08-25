namespace ClipboardManager;

internal readonly record struct SearchFilterCriteria(
    string Query,
    EntryType? TypeFilter,
    bool QuickPhraseOnly,
    bool SearchColdArchives);

internal sealed class SearchRefreshRequest
{
    internal SearchRefreshRequest(
        int generation,
        SearchFilterCriteria criteria,
        CancellationTokenSource cancellation)
    {
        Generation = generation;
        Criteria = criteria;
        Cancellation = cancellation;
    }

    public int Generation { get; }

    public SearchFilterCriteria Criteria { get; }

    public CancellationToken Token => Cancellation.Token;

    internal CancellationTokenSource Cancellation { get; }
}

/// <summary>
/// Owns search refresh cancellation, latest-request identity, and the criteria
/// represented by the currently applied result set.
/// </summary>
internal sealed class SearchRefreshController
{
    private int _generation;
    private CancellationTokenSource? _pendingCancellation;
    private SearchFilterCriteria? _appliedCriteria;

    public SearchRefreshRequest Begin(SearchFilterCriteria criteria)
    {
        CancelPending();
        var cancellation = new CancellationTokenSource();
        _pendingCancellation = cancellation;
        return new SearchRefreshRequest(AdvanceGeneration(), criteria, cancellation);
    }

    public void Invalidate()
    {
        CancelPending();
        AdvanceGeneration();
    }

    public void CancelPending()
    {
        var pending = _pendingCancellation;
        _pendingCancellation = null;
        pending?.Cancel();
    }

    public void Complete(SearchRefreshRequest request)
    {
        if (ReferenceEquals(_pendingCancellation, request.Cancellation))
            _pendingCancellation = null;

        request.Cancellation.Dispose();
    }

    public bool IsCurrent(SearchRefreshRequest request, SearchFilterCriteria currentCriteria) =>
        request.Generation == _generation
        && request.Criteria == currentCriteria;

    public void MarkApplied(SearchFilterCriteria criteria) => _appliedCriteria = criteria;

    public bool MatchesApplied(SearchFilterCriteria criteria) => _appliedCriteria == criteria;

    private int AdvanceGeneration()
    {
        unchecked
        {
            _generation++;
        }

        return _generation;
    }
}
