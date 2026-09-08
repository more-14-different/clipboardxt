using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PinyinSearchIndexTests
{
    [Theory]
    [InlineData("bing", new[] { "bg" })]
    [InlineData("xue", new[] { "xh" })]
    [InlineData("ni", new[] { "nk" })]
    [InlineData("hao", new[] { "hz" })]
    [InlineData("an", new[] { "xf" })]
    [InlineData("n", new[] { "xn" })]
    [InlineData("ng", new[] { "xr" })]
    [InlineData("ju", new[] { "jl" })]
    [InlineData("juan", new[] { "jt" })]
    [InlineData("zhai", new[] { "fh", "qh" })]
    [InlineData("chao", new[] { "wz", "jz" })]
    [InlineData("shuang", new[] { "ex", "em" })]
    public void ToJiandaoCodes_FollowsSnowJiandaoAlgebra(string syllable, string[] expected)
    {
        Assert.Equal(expected, PinyinSearchIndex.ToJiandaoCodes(syllable));
    }

    [Fact]
    public void BuildBlob_ContainsJiandaoFullCodesAndInitialKeyString()
    {
        var blob = PinyinSearchIndex.BuildBlob("你好", PinyinFilterModes.Jiandao);

        Assert.Contains("nkhz", blob, StringComparison.Ordinal);
        Assert.Contains("nh", blob, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bgxhpbyb")]
    [InlineData("bxpy")]
    public void MatchesToken_AcceptsJiandaoFullCodesAndInitialKeyString(string token)
    {
        Assert.True(PinyinSearchIndex.MatchesToken("冰雪拼音", token, PinyinFilterModes.Jiandao));
    }

    [Fact]
    public void MatchesToken_AcceptsMixedJiandaoDerivedCodes()
    {
        Assert.True(PinyinSearchIndex.MatchesToken("摘光", "qhgm", PinyinFilterModes.Jiandao));
        Assert.True(PinyinSearchIndex.MatchesToken("摘光", "qg", PinyinFilterModes.Jiandao));
    }

    [Fact]
    public void MatchesToken_RejectsPartialCodesAcrossSyllableBoundary()
    {
        Assert.False(PinyinSearchIndex.MatchesToken("你好", "kh", PinyinFilterModes.Jiandao));
    }

    [Fact]
    public void FilterModes_AcceptAndDisplayJiandao()
    {
        Assert.True(PinyinFilterModes.IsValid("jiandao"));
        Assert.Equal(PinyinFilterModes.Jiandao, PinyinFilterModes.Normalize("jiandao"));
        Assert.Equal("键道双拼", PinyinFilterModes.DisplayName(PinyinFilterModes.Jiandao));
    }
}
