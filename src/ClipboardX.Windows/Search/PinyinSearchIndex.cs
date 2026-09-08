using System.Buffers;
using System.Text;

namespace ClipboardManager;

/// <summary>
/// 为检索构建拼音连续小写串（去空格），与键盘钩子里的 ASCII 输入配合，无需 IME、不抢前台焦点。
/// </summary>
internal static class PinyinSearchIndex
{
    /// <summary>全拼计算成本较高，仅取前缀参与转换，检索仍覆盖长文本前部。</summary>
    private const int MaxSourceChars = 8192;
    private const int MaxJiandaoIndexPaths = 64;
    private const int MaxJiandaoExpandedSyllables = 256;

    public static string BuildBlob(string text, string? mode = null)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (text.Length > MaxSourceChars)
            text = text[..MaxSourceChars];
        if (!HasCjk(text)) return "";
        try
        {
            var normalizedMode = PinyinFilterModes.Normalize(mode);
            if (normalizedMode == PinyinFilterModes.Jiandao)
                return BuildJiandaoBlob(text);

            var full = NPinyin.Pinyin.GetPinyin(text);
            return normalizedMode == PinyinFilterModes.Xiaohe
                ? BuildXiaoheBlob(full)
                : Normalize(full) + BuildInitialsFromFullPinyin(full);
        }
        catch
        {
            return "";
        }
    }

    public static bool MatchesToken(string text, string token, string? mode = null)
    {
        token = Normalize(token);
        if (string.IsNullOrEmpty(text) || token.Length == 0 || !HasCjk(text)) return false;
        return PinyinFilterModes.Normalize(mode) switch
        {
            PinyinFilterModes.Xiaohe => MatchesXiaoheToken(text, token),
            PinyinFilterModes.Jiandao => MatchesJiandaoToken(text, token),
            _ => BuildBlob(text, PinyinFilterModes.Traditional).Contains(token, StringComparison.OrdinalIgnoreCase)
        };
    }

    public static bool HasCjk(string text)
    {
        foreach (var c in text)
        {
            if (c is >= '\u4e00' and <= '\u9fff') return true;
            if (c is >= '\u3400' and <= '\u4dbf') return true; // CJK 扩展 A
        }
        return false;
    }

    private static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        char[]? rented = null;
        Span<char> buf = s.Length <= 512
            ? stackalloc char[s.Length]
            : (rented = ArrayPool<char>.Shared.Rent(s.Length)).AsSpan(0, s.Length);
        int w = 0;
        try
        {
            foreach (var c in s)
            {
                if (c is ' ' or '\t' or '\'' or '’') continue;
                buf[w++] = char.ToLowerInvariant(c);
            }

            return w == 0 ? "" : new string(buf[..w]);
        }
        finally
        {
            if (rented != null) ArrayPool<char>.Shared.Return(rented);
        }
    }

    private static string BuildInitialsFromFullPinyin(string fullPinyin)
    {
        if (string.IsNullOrWhiteSpace(fullPinyin)) return "";

        var sb = new StringBuilder(fullPinyin.Length / 4);
        var takeNext = true;
        foreach (var c in fullPinyin)
        {
            if (c is ' ' or '\t' or '\'' or '’')
            {
                takeNext = true;
                continue;
            }

            if (!takeNext) continue;
            sb.Append(char.ToLowerInvariant(c));
            takeNext = false;
        }

        return sb.ToString();
    }

    private static string BuildXiaoheBlob(string fullPinyin)
    {
        if (string.IsNullOrWhiteSpace(fullPinyin)) return "";
        var parts = fullPinyin.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sb = new System.Text.StringBuilder(parts.Length * 3);
        foreach (var part in parts)
            sb.Append(ToXiaoheCode(part));
        foreach (var part in parts)
            sb.Append(ToXiaoheInitial(part));
        return sb.ToString();
    }

    /// <summary>
    /// 按冰雪键道的无声调双拼规则构建检索字段。规则来源为 rime-snow-pinyin 的
    /// snow_jiandao.schema.yaml 所引用的 snow_sanpin.schema.yaml:/sanpin_algebra。
    /// </summary>
    private static string BuildJiandaoBlob(string text)
    {
        var blob = new StringBuilder();
        var position = 0;
        while (position < text.Length)
        {
            if (!HasCjkChar(text[position]))
            {
                position++;
                continue;
            }

            var start = position;
            while (position < text.Length && HasCjkChar(text[position])) position++;
            var parts = NPinyin.Pinyin.GetPinyin(text[start..position])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var choices = parts.Select(ToJiandaoCodes).Where(codes => codes.Length > 0).ToArray();
            AppendJiandaoIndexPaths(blob, choices, initialsOnly: false);
            AppendJiandaoIndexPaths(blob, choices, initialsOnly: true);
        }

        return blob.ToString();
    }

    private static void AppendJiandaoIndexPaths(
        StringBuilder blob,
        IReadOnlyList<string[]> codeChoices,
        bool initialsOnly)
    {
        if (codeChoices.Count == 0) return;

        var choices = codeChoices
            .Select(codes => codes
                .Where(code => code.Length > 0)
                .Select(code => initialsOnly ? code[..1] : code)
                .Distinct(StringComparer.Ordinal)
                .ToArray())
            .Where(codes => codes.Length > 0)
            .ToArray();
        if (choices.Length == 0) return;

        var pathCount = 1;
        foreach (var alternatives in choices)
        {
            if (pathCount > MaxJiandaoIndexPaths / alternatives.Length)
            {
                pathCount = MaxJiandaoIndexPaths + 1;
                break;
            }
            pathCount *= alternatives.Length;
        }

        IEnumerable<string> paths;
        if (choices.Length <= MaxJiandaoExpandedSyllables && pathCount <= MaxJiandaoIndexPaths)
        {
            var expanded = new List<string> { "" };
            foreach (var alternatives in choices)
            {
                var next = new List<string>(expanded.Count * alternatives.Length);
                foreach (var prefix in expanded)
                foreach (var alternative in alternatives)
                    next.Add(prefix + alternative);
                expanded = next;
            }
            paths = expanded;
        }
        else
        {
            var reduced = new List<string>
            {
                BuildJiandaoChoicePath(choices, useLastAlternative: false),
                BuildJiandaoChoicePath(choices, useLastAlternative: true)
            };
            if (choices.Length <= MaxJiandaoExpandedSyllables)
            {
                for (var i = 0; i < choices.Length && reduced.Count < MaxJiandaoIndexPaths; i++)
                {
                    if (choices[i].Length <= 1) continue;
                    var selected = choices.Select(codes => codes[0]).ToArray();
                    selected[i] = choices[i][^1];
                    reduced.Add(string.Concat(selected));
                }
            }
            paths = reduced.Distinct(StringComparer.Ordinal);
        }

        foreach (var path in paths)
        {
            if (path.Length == 0) continue;
            if (blob.Length > 0) blob.Append(' ');
            blob.Append(path);
        }
    }

    private static string BuildJiandaoChoicePath(IReadOnlyList<string[]> choices, bool useLastAlternative)
    {
        var path = new StringBuilder(choices.Count * 2);
        foreach (var alternatives in choices)
            path.Append(useLastAlternative ? alternatives[^1] : alternatives[0]);
        return path.ToString();
    }

    internal static string ToXiaoheCode(string syllable)
    {
        syllable = Normalize(syllable).Replace("ü", "v");
        if (syllable.Length == 0) return "";
        if (syllable.Length == 1) return syllable;

        var initial = "";
        var final = syllable;
        if (syllable.StartsWith("zh", StringComparison.Ordinal))
        {
            initial = "v";
            final = syllable[2..];
        }
        else if (syllable.StartsWith("ch", StringComparison.Ordinal))
        {
            initial = "i";
            final = syllable[2..];
        }
        else if (syllable.StartsWith("sh", StringComparison.Ordinal))
        {
            initial = "u";
            final = syllable[2..];
        }
        else if ("bpmfdtnlgkhjqxrzcsyw".Contains(syllable[0]))
        {
            initial = syllable[0].ToString();
            final = syllable[1..];
        }
        else
        {
            return ToXiaoheZeroInitialCode(syllable);
        }

        return initial + XiaoheFinalKey(final);
    }

    internal static string ToXiaoheInitial(string syllable)
    {
        syllable = Normalize(syllable).Replace("ü", "v");
        if (syllable.Length == 0) return "";
        if (syllable.StartsWith("zh", StringComparison.Ordinal)) return "v";
        if (syllable.StartsWith("ch", StringComparison.Ordinal)) return "i";
        if (syllable.StartsWith("sh", StringComparison.Ordinal)) return "u";
        return syllable[0].ToString();
    }

    internal static string[] ToJiandaoCodes(string syllable)
    {
        syllable = Normalize(syllable).Replace("ü", "v");
        while (syllable.Length > 0 && syllable[^1] is >= '1' and <= '5')
            syllable = syllable[..^1];
        if (syllable.Length == 0) return [];

        // sanpin_algebra 首先将 jqxy 后的 u/ue 还原成 v/ve。
        if ("jqxy".Contains(syllable[0])
            && (syllable[1..] == "u" || syllable[1..] == "ue"))
        {
            syllable = syllable[0] + "v" + syllable[2..];
        }

        string final;
        string[] initials;
        if (syllable is "m" or "n" or "ng")
        {
            initials = ["x"];
            final = syllable;
        }
        else if (syllable.StartsWith("zh", StringComparison.Ordinal))
        {
            final = syllable[2..];
            initials = final switch
            {
                "an" or "ang" or "ei" or "en" or "eng" or "u" or "un" => ["q"],
                "ai" or "ao" or "e" => ["f", "q"],
                _ => ["f"]
            };
        }
        else if (syllable.StartsWith("ch", StringComparison.Ordinal))
        {
            final = syllable[2..];
            initials = final switch
            {
                "ai" or "an" or "ang" or "ei" or "en" or "eng" or "u" or "un" => ["j"],
                "ao" or "e" => ["w", "j"],
                _ => ["w"]
            };
        }
        else if (syllable.StartsWith("sh", StringComparison.Ordinal))
        {
            initials = ["e"];
            final = syllable[2..];
        }
        else if ("bpmfdtnlgkhjqxrzcsyw".Contains(syllable[0]))
        {
            initials = [syllable[0].ToString()];
            final = syllable[1..];
        }
        else
        {
            initials = ["x"];
            final = syllable;
        }

        var finals = JiandaoFinalKeys(final);
        return initials
            .SelectMany(initial => finals.Select(finalKey => initial + finalKey))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] JiandaoFinalKeys(string final) => final switch
    {
        "uang" => ["x", "m"],
        "iang" => ["x"],
        "ong" or "iong" => ["y"],
        "ang" => ["p"],
        "ing" or "uai" => ["g"],
        "eng" or "ng" => ["r"],
        "ei" or "un" => ["w"],
        "en" => ["n"],
        "uan" => ["t"],
        "ian" => ["m"],
        "an" => ["f"],
        "iu" or "ua" => ["q"],
        "ie" or "ou" => ["d"],
        "ai" or "ve" or "ue" => ["h"],
        "iao" => ["c"],
        "ao" => ["z"],
        "in" or "ui" => ["b"],
        "uo" or "o" or "v" => ["l"],
        "i" => ["k"],
        "ia" or "a" => ["s"],
        "er" or "u" => ["j"],
        _ => [final]
    };

    private static string XiaoheFinalKey(string final) => final switch
    {
        "a" => "a",
        "o" or "uo" => "o",
        "e" => "e",
        "i" => "i",
        "u" => "u",
        "v" or "ve" or "ue" => "t",
        "ai" => "d",
        "ei" => "w",
        "ui" or "uei" => "v",
        "ao" => "c",
        "ou" => "z",
        "iu" or "iou" => "q",
        "ie" => "p",
        "er" => "r",
        "an" => "j",
        "en" => "f",
        "in" => "b",
        "un" or "uen" or "vn" => "y",
        "ang" => "h",
        "eng" => "g",
        "ing" => "k",
        "ong" or "iong" => "s",
        "ia" or "ua" => "x",
        "uai" => "k",
        "ian" => "m",
        "uan" => "r",
        "iang" or "uang" => "l",
        "iao" => "n",
        _ => final.Length > 0 ? final[^1].ToString() : ""
    };

    private static string ToXiaoheZeroInitialCode(string syllable)
    {
        if (syllable.Length <= 2) return syllable;
        var first = syllable[0].ToString();
        var rest = syllable[1..];
        return first + XiaoheFinalKey(rest);
    }

    private static bool MatchesXiaoheToken(string text, string token)
    {
        var i = 0;
        while (i < text.Length)
        {
            if (!HasCjkChar(text[i]))
            {
                i++;
                continue;
            }

            var start = i;
            while (i < text.Length && HasCjkChar(text[i])) i++;

            var parts = NPinyin.Pinyin.GetPinyin(text[start..i])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var codes = new string[parts.Length];
            var initials = new StringBuilder(parts.Length);
            for (var p = 0; p < parts.Length; p++)
            {
                codes[p] = ToXiaoheCode(parts[p]);
                initials.Append(ToXiaoheInitial(parts[p]));
            }

            if (MatchesWholeXiaoheCodes(codes, token)) return true;
            if (initials.ToString().Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static bool MatchesJiandaoToken(string text, string token)
    {
        var position = 0;
        while (position < text.Length)
        {
            if (!HasCjkChar(text[position]))
            {
                position++;
                continue;
            }

            var start = position;
            while (position < text.Length && HasCjkChar(text[position])) position++;
            var parts = NPinyin.Pinyin.GetPinyin(text[start..position])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var codes = parts.Select(ToJiandaoCodes).Where(c => c.Length > 0).ToArray();
            if (MatchesWholeJiandaoCodes(codes, token)) return true;
            if (MatchesJiandaoInitials(codes, token)) return true;
        }

        return false;
    }

    private static bool MatchesWholeJiandaoCodes(IReadOnlyList<string[]> choices, string token)
    {
        for (var start = 0; start < choices.Count; start++)
        {
            var offsets = new HashSet<int> { 0 };
            for (var i = start; i < choices.Count && offsets.Count > 0; i++)
            {
                var nextOffsets = new HashSet<int>();
                foreach (var offset in offsets)
                foreach (var code in choices[i])
                {
                    if (offset + code.Length > token.Length) continue;
                    if (!token.AsSpan(offset).StartsWith(code, StringComparison.OrdinalIgnoreCase)) continue;
                    var nextOffset = offset + code.Length;
                    if (nextOffset == token.Length) return true;
                    nextOffsets.Add(nextOffset);
                }
                offsets = nextOffsets;
            }
        }

        return false;
    }

    private static bool MatchesJiandaoInitials(IReadOnlyList<string[]> choices, string token)
    {
        if (token.Length > choices.Count) return false;
        for (var start = 0; start + token.Length <= choices.Count; start++)
        {
            var matches = true;
            for (var i = 0; i < token.Length; i++)
            {
                var expected = char.ToLowerInvariant(token[i]);
                if (choices[start + i].Any(code => code.Length > 0 && code[0] == expected)) continue;
                matches = false;
                break;
            }
            if (matches) return true;
        }

        return false;
    }

    private static bool MatchesWholeXiaoheCodes(IReadOnlyList<string> codes, string token)
    {
        var needle = token.AsSpan();
        for (var start = 0; start < codes.Count; start++)
        {
            var offset = 0;
            for (var i = start; i < codes.Count; i++)
            {
                var code = codes[i].AsSpan();
                if (offset + code.Length > needle.Length) break;
                if (!needle[offset..].StartsWith(code, StringComparison.OrdinalIgnoreCase)) break;

                offset += code.Length;
                if (offset == needle.Length)
                    return true;
            }
        }

        return false;
    }

    private static bool HasCjkChar(char c) =>
        c is >= '\u4e00' and <= '\u9fff'
        || c is >= '\u3400' and <= '\u4dbf';
}
