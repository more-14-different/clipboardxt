namespace ClipboardManager.Tests;

public sealed class TagSuggestionMatcherTests
{
    [Fact]
    public void Match_RanksPrefixBeforeContains_AndPreservesSourceOrder()
    {
        var result = TagSuggestionMatcher.Match(
            ["work", "homework", "workspace", "other"], "wor", 3);

        Assert.Equal(["work", "workspace", "homework"], result);
    }

    [Fact]
    public void Match_ForTagList_UsesActiveTokenAndExcludesTagsAlreadyUsed()
    {
        var result = TagSuggestionMatcher.Match(
            ["work", "urgent", "weekend"],
            "urgent, wo",
            "urgent, wo".Length,
            TagSuggestionMatcher.TagSeparators);

        Assert.Equal(["work"], result);
    }

    [Fact]
    public void Apply_ReplacesOnlyActiveTagAndKeepsSpacing()
    {
        var result = TagSuggestionMatcher.Apply(
            "urgent, wo, later",
            "urgent, wo".Length,
            "work",
            TagSuggestionMatcher.TagSeparators);

        Assert.Equal("urgent, work, later", result.Text);
        Assert.Equal("urgent, work".Length, result.CaretIndex);
    }

    [Fact]
    public void Match_EmptyInputShowsDistinctExistingValues()
    {
        var result = TagSuggestionMatcher.Match(["Alpha", "alpha", "Beta", ""], "", 0);

        Assert.Equal(["Alpha", "Beta"], result);
    }
}
