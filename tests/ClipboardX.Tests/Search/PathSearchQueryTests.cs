using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PathSearchQueryTests
{
    [Theory]
    [InlineData("output/chaoyue", @"output\chaoyue")]
    [InlineData(@"output\chaoyue", @"output\chaoyue")]
    [InlineData("output//chaoyue", @"output\chaoyue")]
    [InlineData(@"output\\chaoyue", @"output\chaoyue")]
    [InlineData(@"output/\chaoyue", @"output\chaoyue")]
    [InlineData(@"D:\\output//chaoyue", @"D:\output\chaoyue")]
    [InlineData(@"\\server\\share//folder", @"\\server\share\folder")]
    [InlineData("//server//share/folder", @"\\server\share\folder")]
    [InlineData(@" //server//share  ", @" \\server\share  ")]
    [InlineData(@"name //server//share", @"name \\server\share")]
    [InlineData(@"D:\\", @"D:\")]
    [InlineData("", "")]
    [InlineData("  ", "  ")]
    public void NormalizeSeparators_CollapsesRunsAndPreservesUncPrefixes(string input, string expected)
    {
        var actual = PathSearchQuery.NormalizeSeparators(input);

        Assert.Equal(expected, actual);
        Assert.Equal(actual, PathSearchQuery.NormalizeSeparators(actual));
    }

    [Fact]
    public void Normalize_PreservesSearchAnchorsAndOrdinaryTextSemantics()
    {
        var spec = PathSearchQuery.Normalize(SearchQuerySpec.Parse(" d://output//chaoyue "));

        Assert.True(spec.AnchorStart);
        Assert.True(spec.AnchorEnd);
        Assert.True(spec.MatchesText(@"D:\output\chaoyue"));
        Assert.False(spec.MatchesText(@"D:\output\chaoyue\child"));
        Assert.False(SearchQuerySpec.Parse("output//chaoyue").MatchesText(@"output\chaoyue"));
    }
}
