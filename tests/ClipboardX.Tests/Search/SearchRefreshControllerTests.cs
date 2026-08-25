using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class SearchRefreshControllerTests
{
    private static readonly SearchFilterCriteria DefaultCriteria =
        new("query", EntryType.Text, QuickPhraseOnly: false, SearchColdArchives: true);

    [Fact]
    public void Begin_CancelsAndSupersedesPreviousRequest()
    {
        var controller = new SearchRefreshController();
        var first = controller.Begin(DefaultCriteria);

        var second = controller.Begin(DefaultCriteria with { Query = "new" });

        Assert.True(first.Token.IsCancellationRequested);
        Assert.False(controller.IsCurrent(first, DefaultCriteria));
        Assert.True(controller.IsCurrent(second, second.Criteria));

        controller.Complete(first);
        controller.Complete(second);
    }

    [Fact]
    public void CompletingSupersededRequest_DoesNotDetachCurrentCancellation()
    {
        var controller = new SearchRefreshController();
        var first = controller.Begin(DefaultCriteria);
        var second = controller.Begin(DefaultCriteria with { Query = "second" });
        controller.Complete(first);

        var third = controller.Begin(DefaultCriteria with { Query = "third" });

        Assert.True(second.Token.IsCancellationRequested);
        Assert.True(controller.IsCurrent(third, third.Criteria));
        controller.Complete(second);
        controller.Complete(third);
    }

    [Fact]
    public void Invalidate_CancelsPendingAndInvalidatesItsGeneration()
    {
        var controller = new SearchRefreshController();
        var request = controller.Begin(DefaultCriteria);

        controller.Invalidate();

        Assert.True(request.Token.IsCancellationRequested);
        Assert.False(controller.IsCurrent(request, DefaultCriteria));
        controller.Complete(request);
    }

    [Fact]
    public void IsCurrent_AlsoRequiresUnchangedCriteria()
    {
        var controller = new SearchRefreshController();
        var request = controller.Begin(DefaultCriteria);

        Assert.False(controller.IsCurrent(request, DefaultCriteria with { QuickPhraseOnly = true }));
        controller.Complete(request);
    }

    [Fact]
    public void MatchesApplied_TracksExactAppliedCriteria()
    {
        var controller = new SearchRefreshController();

        Assert.False(controller.MatchesApplied(DefaultCriteria));

        controller.MarkApplied(DefaultCriteria);

        Assert.True(controller.MatchesApplied(DefaultCriteria));
        Assert.False(controller.MatchesApplied(DefaultCriteria with { SearchColdArchives = false }));
    }
}
