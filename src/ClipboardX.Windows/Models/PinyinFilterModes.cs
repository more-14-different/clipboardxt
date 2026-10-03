namespace ClipboardManager;

/// <summary>中文 ASCII 检索展开方式。</summary>
public static class PinyinFilterModes
{
    public const string Traditional = "Traditional";
    public const string Xiaohe = "Xiaohe";
    public const string ShenyunR9 = "ShenyunR9";
    public const string Jiandao = "Jiandao";
    public const string Ziranma = "Ziranma";
    public const string Microsoft = "Microsoft";
    public const string Sogou = "Sogou";
    public const string IntelligentAbc = "IntelligentAbc";
    public const string PinyinJiajia = "PinyinJiajia";
    public const string Ziguang = "Ziguang";
    public const int CurrentIndexVersion = 6;

    public static IReadOnlyList<string> All { get; } =
    [
        Traditional,
        Xiaohe,
        ShenyunR9,
        Jiandao,
        Ziranma,
        Microsoft,
        Sogou,
        IntelligentAbc,
        PinyinJiajia,
        Ziguang
    ];

    public static bool IsValid(string? mode) => All.Any(
        candidate => string.Equals(mode, candidate, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string? mode)
    {
        return All.FirstOrDefault(
                   candidate => string.Equals(mode, candidate, StringComparison.OrdinalIgnoreCase))
               ?? Traditional;
    }

    public static string DisplayName(string? mode) => Normalize(mode) switch
    {
        Xiaohe => "小鹤双拼",
        ShenyunR9 => "神韵 R9 双拼",
        Jiandao => "键道双拼",
        Ziranma => "自然码双拼",
        Microsoft => "微软双拼",
        Sogou => "搜狗双拼",
        IntelligentAbc => "智能ABC双拼",
        PinyinJiajia => "拼音加加双拼",
        Ziguang => "紫光双拼",
        _ => "传统拼音"
    };

    public static string MenuHint(string? mode) => Normalize(mode) switch
    {
        Traditional => "使用全拼和首字母过滤中文，例如 nihao / nh。",
        Xiaohe => "使用小鹤双拼全码和声母串过滤中文。",
        ShenyunR9 => "使用神韵 R9 双拼全码和首键串过滤中文。",
        Jiandao => "使用冰雪键道双拼全码和首键串过滤中文。",
        _ => $"使用{DisplayName(mode)}全码和声母串过滤中文。"
    };

    public static string SearchHint(string? mode) => Normalize(mode) switch
    {
        Traditional => "可试拼音全拼或首字母，如「nihao」「nh」",
        Xiaohe => "可试小鹤双拼全码或声母串，如「nihc」「nh」",
        ShenyunR9 => "可试神韵 R9 双拼全码或首键串，如「bdxypgyg」「bxpy」",
        Jiandao => "可试键道双拼全码或首键串，如「nkhz」「nh」",
        PinyinJiajia => "可试拼音加加双拼全码或声母串，如「nihd」「nh」",
        Ziguang => "可试紫光双拼全码或声母串，如「nihq」「nh」",
        _ => $"可试{DisplayName(mode)}全码或声母串，如「nihk」「nh」"
    };

    public static bool IsCommonShuangpin(string? mode) => Normalize(mode) is
        ShenyunR9 or Ziranma or Microsoft or Sogou or IntelligentAbc or PinyinJiajia or Ziguang;
}
