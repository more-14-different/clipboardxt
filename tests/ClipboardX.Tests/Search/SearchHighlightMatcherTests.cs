using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class SearchHighlightMatcherTests
{
    [Theory]
    [InlineData(PinyinFilterModes.Xiaohe, "erjm")]
    [InlineData(PinyinFilterModes.Traditional, "erjian")]
    public void GetRanges_MapsErjianToSourceCharacters(string mode, string token)
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "目前 二简、630 固顶 和 二字词的 各级简码",
            [token],
            mode);

        Assert.Equal([(3, 5)], ranges);
    }

    [Fact]
    public void CollectTokens_SplitsMixedSegmentsAndDeduplicatesIgnoringCase()
    {
        var tokens = SearchHighlightMatcher.CollectTokens("报告v2 报告 V2 foo-bar");

        Assert.Equal(["报告", "v2", "foo-bar"], tokens);
    }

    [Fact]
    public void GetRanges_MergesOverlappingTextMatches()
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "Alpha alphabet",
            ["alpha", "pha"],
            PinyinFilterModes.Traditional);

        Assert.Equal([(0, 5), (6, 11)], ranges);
    }

    [Theory]
    [InlineData("baogao")]
    [InlineData("bg")]
    public void GetRanges_MapsTraditionalPinyinToSourceCharacters(string token)
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "前报告后",
            [token],
            PinyinFilterModes.Traditional);

        Assert.Equal([(1, 3)], ranges);
    }

    [Fact]
    public void GetRanges_MapsXiaoheCodesToSourceCharacters()
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "前报告后",
            ["bcgc"],
            PinyinFilterModes.Xiaohe);

        Assert.Equal([(1, 3)], ranges);
    }

    [Theory]
    [InlineData("bzgz")]
    [InlineData("bg")]
    public void GetRanges_MapsJiandaoCodesToSourceCharacters(string token)
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "前报告后",
            [token],
            PinyinFilterModes.Jiandao);

        Assert.Equal([(1, 3)], ranges);
    }

    [Theory]
    [InlineData(PinyinFilterModes.ShenyunU357, "bfgf")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "bsgs")]
    [InlineData(PinyinFilterModes.Ziranma, "bkgk")]
    [InlineData(PinyinFilterModes.Microsoft, "bkgk")]
    [InlineData(PinyinFilterModes.Sogou, "bkgk")]
    [InlineData(PinyinFilterModes.IntelligentAbc, "bkgk")]
    [InlineData(PinyinFilterModes.PinyinJiajia, "bdgd")]
    [InlineData(PinyinFilterModes.Ziguang, "bqgq")]
    public void GetRanges_MapsCommonShuangpinCodesToSourceCharacters(string mode, string token)
    {
        var ranges = SearchHighlightMatcher.GetRanges("前报告后", [token], mode);

        Assert.Equal([(1, 3)], ranges);
    }

    [Theory]
    [InlineData(PinyinFilterModes.Microsoft)]
    [InlineData(PinyinFilterModes.Ziguang)]
    public void GetRanges_MapsSemicolonFinalToSourceCharacter(string mode)
    {
        var ranges = SearchHighlightMatcher.GetRanges("前行后", ["x;"], mode);

        Assert.Equal([(1, 2)], ranges);
    }

    [Fact]
    public void GetRanges_MergesAdjacentTextAndPinyinMatches()
    {
        var ranges = SearchHighlightMatcher.GetRanges(
            "报告report",
            ["bg", "report"],
            PinyinFilterModes.Traditional);

        Assert.Equal([(0, 8)], ranges);
    }
}
