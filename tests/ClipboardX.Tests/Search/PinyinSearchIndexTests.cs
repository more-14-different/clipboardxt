using ClipboardManager;
using System.Text.Json;

namespace ClipboardX.Tests;

public sealed class PinyinSearchIndexTests
{
    private const string ErjianSample = "目前 二简、630 固顶 和 二字词的 各级简码";

    [Theory]
    [InlineData(PinyinFilterModes.Xiaohe, "erjm")]
    [InlineData(PinyinFilterModes.Traditional, "erjian")]
    public void MatchesToken_FindsPinyinInsideMixedText(string mode, string token)
    {
        Assert.True(PinyinSearchIndex.MatchesToken(ErjianSample, token, mode));
    }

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

    [Theory]
    [InlineData("bing", "bt")]
    [InlineData("xue", "xk")]
    [InlineData("ni", "nl")]
    [InlineData("hao", "hf")]
    [InlineData("an", "rj")]
    [InlineData("ju", "jg")]
    [InlineData("juan", "jr")]
    [InlineData("jue", "jk")]
    [InlineData("jun", "je")]
    [InlineData("zhang", "kn")]
    [InlineData("chang", "wn")]
    [InlineData("shang", "en")]
    [InlineData("ben", "bm")]
    [InlineData("bo", "bd")]
    [InlineData("duan", "dx")]
    [InlineData("yun", "ye")]
    [InlineData("yo", "yd")]
    [InlineData("ou", "rq")]
    [InlineData("er", "re")]
    public void ToCommonShuangpinCodes_FollowsFrozenShenyunU357Layout(string syllable, string expected)
    {
        Assert.Equal(
            [expected],
            PinyinSearchIndex.ToCommonShuangpinCodes(syllable, PinyinFilterModes.ShenyunU357));
    }

    [Theory]
    [InlineData("bing", "br")]
    [InlineData("xue", "xg")]
    [InlineData("ni", "ni")]
    [InlineData("hao", "hs")]
    [InlineData("an", "xo")]
    [InlineData("ju", "jv")]
    [InlineData("juan", "jt")]
    [InlineData("jue", "jg")]
    [InlineData("jun", "jb")]
    [InlineData("zhang", "fy")]
    [InlineData("chang", "vy")]
    [InlineData("shang", "wy")]
    [InlineData("ben", "bj")]
    [InlineData("bo", "bm")]
    [InlineData("duan", "dq")]
    [InlineData("yun", "yb")]
    [InlineData("yo", "ym")]
    [InlineData("ou", "xf")]
    [InlineData("er", "xu")]
    public void ToCommonShuangpinCodes_FollowsFrozenShenyunOverall17Layout(string syllable, string expected)
    {
        Assert.Equal(
            [expected],
            PinyinSearchIndex.ToCommonShuangpinCodes(syllable, PinyinFilterModes.ShenyunOverall17));
    }

    [Theory]
    [InlineData(PinyinFilterModes.ShenyunU357, "hng")]
    [InlineData(PinyinFilterModes.ShenyunU357, "m")]
    [InlineData(PinyinFilterModes.ShenyunU357, "n")]
    [InlineData(PinyinFilterModes.ShenyunU357, "ng")]
    [InlineData(PinyinFilterModes.ShenyunU357, "ê")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "hng")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "m")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "n")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "ng")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "ê")]
    public void ToCommonShuangpinCodes_LeavesUnsupportedShenyunSyllablesUnencoded(string mode, string syllable)
    {
        Assert.Empty(PinyinSearchIndex.ToCommonShuangpinCodes(syllable, mode));
    }

    [Theory]
    [InlineData(
        PinyinFilterModes.ShenyunU357,
        "ClipboardX.Tests.TestData.ShenyunU357Mapping.json",
        "U357-21X21-M40-D0",
        421)]
    [InlineData(
        PinyinFilterModes.ShenyunOverall17,
        "ClipboardX.Tests.TestData.ShenyunOverall17Mapping.json",
        "SNOW-SHENYUN-21X26-PRODUCTION",
        399)]
    public void ToCommonShuangpinCodes_MatchesFrozenShenyunLayout(
        string mode,
        string resourceName,
        string expectedScheme,
        int expectedCount)
    {
        using var stream = typeof(PinyinSearchIndexTests).Assembly.GetManifestResourceStream(resourceName);
        Assert.NotNull(stream);
        using var snapshot = JsonDocument.Parse(stream);
        Assert.Equal(expectedScheme, snapshot.RootElement.GetProperty("scheme").GetString());

        var count = 0;
        foreach (var entry in snapshot.RootElement.GetProperty("codes").EnumerateObject())
        {
            var expected = entry.Value.ValueKind == JsonValueKind.Null
                ? Array.Empty<string>()
                : [entry.Value.GetString()!];
            Assert.Equal(expected, PinyinSearchIndex.ToCommonShuangpinCodes(entry.Name, mode));
            count++;
        }
        Assert.Equal(expectedCount, count);
    }

    [Theory]
    [InlineData(PinyinFilterModes.ShenyunU357, "btxkpbyb")]
    [InlineData(PinyinFilterModes.ShenyunU357, "bxpy")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "brxgpcyc")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "bxpy")]
    public void MatchesToken_AcceptsShenyunFullCodesAndInitialKeyString(string mode, string token)
    {
        Assert.True(PinyinSearchIndex.MatchesToken("冰雪拼音", token, mode));
    }

    [Theory]
    [InlineData(PinyinFilterModes.Ziranma, "zhuang", "vd")]
    [InlineData(PinyinFilterModes.Microsoft, "zhuang", "vd")]
    [InlineData(PinyinFilterModes.Sogou, "zhuang", "vd")]
    [InlineData(PinyinFilterModes.IntelligentAbc, "zhuang", "at")]
    [InlineData(PinyinFilterModes.PinyinJiajia, "zhuang", "vh")]
    [InlineData(PinyinFilterModes.Ziguang, "zhuang", "ug")]
    public void ToCommonShuangpinCodes_FollowsSelectedRimeLayout(
        string mode,
        string syllable,
        string expected)
    {
        Assert.Contains(expected, PinyinSearchIndex.ToCommonShuangpinCodes(syllable, mode));
    }

    [Theory]
    [InlineData(PinyinFilterModes.Ziranma, "nihk")]
    [InlineData(PinyinFilterModes.Microsoft, "nihk")]
    [InlineData(PinyinFilterModes.Sogou, "nihk")]
    [InlineData(PinyinFilterModes.IntelligentAbc, "nihk")]
    [InlineData(PinyinFilterModes.PinyinJiajia, "nihd")]
    [InlineData(PinyinFilterModes.Ziguang, "nihq")]
    public void MatchesToken_AcceptsEveryCommonShuangpinLayout(string mode, string code)
    {
        Assert.True(PinyinSearchIndex.MatchesToken("你好", code, mode));
        Assert.True(PinyinSearchIndex.MatchesToken("你好", "nh", mode));
    }

    [Theory]
    [InlineData(PinyinFilterModes.Ziranma, "ang", "ah", null)]
    [InlineData(PinyinFilterModes.Ziranma, "er", "er", null)]
    [InlineData(PinyinFilterModes.Microsoft, "ai", "al", "ol")]
    [InlineData(PinyinFilterModes.Sogou, "ai", "al", "ol")]
    [InlineData(PinyinFilterModes.IntelligentAbc, "ai", "ol", null)]
    [InlineData(PinyinFilterModes.PinyinJiajia, "ai", "as", "os")]
    [InlineData(PinyinFilterModes.Ziguang, "ai", "op", null)]
    public void ToCommonShuangpinCodes_HandlesZeroInitialRules(
        string mode,
        string syllable,
        string expected,
        string? alternative)
    {
        var codes = PinyinSearchIndex.ToCommonShuangpinCodes(syllable, mode);

        Assert.Contains(expected, codes);
        if (alternative != null) Assert.Contains(alternative, codes);
    }

    [Theory]
    [InlineData(PinyinFilterModes.Microsoft, "xing", "x;")]
    [InlineData(PinyinFilterModes.Ziguang, "xing", "x;")]
    public void ToCommonShuangpinCodes_PreservesSemicolonFinal(string mode, string syllable, string expected)
    {
        Assert.Contains(expected, PinyinSearchIndex.ToCommonShuangpinCodes(syllable, mode));
    }

    [Theory]
    [InlineData(PinyinFilterModes.ShenyunU357, "无飞键道(U357) 2121 双拼")]
    [InlineData(PinyinFilterModes.ShenyunOverall17, "神韵(Overall-17) 2126 双拼")]
    [InlineData(PinyinFilterModes.Ziranma, "自然码双拼")]
    [InlineData(PinyinFilterModes.Microsoft, "微软双拼")]
    [InlineData(PinyinFilterModes.Sogou, "搜狗双拼")]
    [InlineData(PinyinFilterModes.IntelligentAbc, "智能ABC双拼")]
    [InlineData(PinyinFilterModes.PinyinJiajia, "拼音加加双拼")]
    [InlineData(PinyinFilterModes.Ziguang, "紫光双拼")]
    public void FilterModes_AcceptAndDisplayCommonLayouts(string mode, string displayName)
    {
        Assert.True(PinyinFilterModes.IsValid(mode.ToLowerInvariant()));
        Assert.Equal(mode, PinyinFilterModes.Normalize(mode.ToLowerInvariant()));
        Assert.Equal(displayName, PinyinFilterModes.DisplayName(mode));
    }

    [Fact]
    public void FilterModes_MigratesLegacyShenyunR9ToU357()
    {
        Assert.True(PinyinFilterModes.IsValid("ShenyunR9"));
        Assert.Equal(PinyinFilterModes.ShenyunU357, PinyinFilterModes.Normalize("ShenyunR9"));
    }
}
