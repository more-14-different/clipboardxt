namespace ClipboardManager;

/// <summary>中文 ASCII 检索展开方式。</summary>
public static class PinyinFilterModes
{
    public const string Traditional = "Traditional";
    public const string Xiaohe = "Xiaohe";
    public const string Jiandao = "Jiandao";
    public const int CurrentIndexVersion = 4;

    public static bool IsValid(string? mode) =>
        string.Equals(mode, Traditional, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mode, Xiaohe, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mode, Jiandao, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? mode)
    {
        if (string.Equals(mode, Xiaohe, StringComparison.OrdinalIgnoreCase)) return Xiaohe;
        if (string.Equals(mode, Jiandao, StringComparison.OrdinalIgnoreCase)) return Jiandao;
        return Traditional;
    }

    public static string DisplayName(string? mode) => Normalize(mode) switch
    {
        Xiaohe => "小鹤双拼",
        Jiandao => "键道双拼",
        _ => "传统拼音"
    };
}
