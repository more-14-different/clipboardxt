namespace ClipboardManager.Tests;

public sealed class TagMutationTests
{
    [Fact]
    public void Append_PreservesExistingOrderAndIgnoresDuplicates()
    {
        var result = TagMutation.ApplyText("alpha, Beta", TagMutationKind.Append, "beta；gamma");

        Assert.Equal("alpha, Beta, gamma", result);
    }

    [Fact]
    public void Set_NormalizesSupportedSeparators()
    {
        var result = TagMutation.ApplyText("old", TagMutationKind.Set, "one，two; one\nthree");

        Assert.Equal("one, two, three", result);
    }

    [Fact]
    public void Remove_DeletesOnlyRequestedValuesIgnoringCase()
    {
        var result = TagMutation.ApplyText("one, Two, three", TagMutationKind.Remove, "TWO;missing");

        Assert.Equal("one, three", result);
    }

    [Fact]
    public void Clear_RemovesEveryValue()
    {
        var result = TagMutation.ApplyText("one, two", TagMutationKind.Clear);

        Assert.Empty(result);
    }
}
