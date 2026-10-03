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
    [InlineData("bing", "bd")]
    [InlineData("xue", "xy")]
    [InlineData("ni", "nk")]
    [InlineData("hao", "hz")]
    [InlineData("an", "ql")]
    [InlineData("ju", "jr")]
    [InlineData("juan", "je")]
    [InlineData("jue", "jy")]
    [InlineData("jun", "jq")]
    [InlineData("zhang", "fm")]
    [InlineData("chang", "wm")]
    [InlineData("shang", "em")]
    [InlineData("ben", "bq")]
    [InlineData("bo", "be")]
    [InlineData("duan", "de")]
    [InlineData("yun", "yq")]
    [InlineData("yo", "ye")]
    [InlineData("ou", "qf")]
    [InlineData("er", "qj")]
    public void ToCommonShuangpinCodes_FollowsFrozenShenyunR9Layout(string syllable, string expected)
    {
        Assert.Equal(
            [expected],
            PinyinSearchIndex.ToCommonShuangpinCodes(syllable, PinyinFilterModes.ShenyunR9));
    }

    [Theory]
    [InlineData("hng")]
    [InlineData("m")]
    [InlineData("n")]
    [InlineData("ng")]
    [InlineData("ê")]
    public void ToCommonShuangpinCodes_LeavesUnsupportedShenyunR9SyllablesUnencoded(string syllable)
    {
        Assert.Empty(PinyinSearchIndex.ToCommonShuangpinCodes(syllable, PinyinFilterModes.ShenyunR9));
    }

    [Fact]
    public void ToCommonShuangpinCodes_MatchesAllFrozenShenyunR9Syllables()
    {
        using var stream = typeof(PinyinSearchIndexTests).Assembly.GetManifestResourceStream(
            "ClipboardX.Tests.TestData.ShenyunR9Mapping.json");
        Assert.NotNull(stream);
        using var snapshot = JsonDocument.Parse(stream);
        Assert.Equal("R9-21X21-M40-02", snapshot.RootElement.GetProperty("scheme").GetString());
        Assert.Equal(
            "cef4fa7d303739e432d007331eb2028a241135e2d1c89a81772c14a4a619c6f2",
            snapshot.RootElement.GetProperty("mappingSha256").GetString());

        var count = 0;
        foreach (var entry in snapshot.RootElement.GetProperty("codes").EnumerateObject())
        {
            var expected = entry.Value.ValueKind == JsonValueKind.Null
                ? Array.Empty<string>()
                : [entry.Value.GetString()!];
            Assert.Equal(
                expected,
                PinyinSearchIndex.ToCommonShuangpinCodes(entry.Name, PinyinFilterModes.ShenyunR9));
            count++;
        }
        Assert.Equal(421, count);
    }

    [Theory]
    [InlineData("bdxypgyg")]
    [InlineData("bxpy")]
    public void MatchesToken_AcceptsShenyunR9FullCodesAndInitialKeyString(string token)
    {
        Assert.True(PinyinSearchIndex.MatchesToken("冰雪拼音", token, PinyinFilterModes.ShenyunR9));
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
    [InlineData(PinyinFilterModes.ShenyunR9, "神韵 R9 双拼")]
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
}
