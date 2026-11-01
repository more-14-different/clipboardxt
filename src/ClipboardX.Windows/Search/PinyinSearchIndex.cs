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

            var full = GetPinyin(text);
            if (PinyinFilterModes.IsCommonShuangpin(normalizedMode))
                return BuildCommonShuangpinBlob(full, normalizedMode);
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
            var common when PinyinFilterModes.IsCommonShuangpin(common) =>
                MatchesCommonShuangpinToken(text, token, common),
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

    private static string BuildCommonShuangpinBlob(string fullPinyin, string mode)
    {
        if (string.IsNullOrWhiteSpace(fullPinyin)) return "";
        var choices = fullPinyin
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => ToCommonShuangpinCodes(part, mode))
            .Where(codes => codes.Length > 0)
            .ToArray();
        var blob = new StringBuilder(choices.Length * 3);
        AppendJiandaoIndexPaths(blob, choices, initialsOnly: false);
        AppendJiandaoIndexPaths(blob, choices, initialsOnly: true);
        return blob.ToString();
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
            var parts = GetPinyin(text[start..position])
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

    internal static string[] ToCommonShuangpinCodes(string syllable, string? mode)
    {
        mode = PinyinFilterModes.Normalize(mode);
        if (!PinyinFilterModes.IsCommonShuangpin(mode)) return [];
        if (mode is PinyinFilterModes.ShenyunU357 or PinyinFilterModes.ShenyunOverall17)
            return ToShenyunCodes(syllable, mode);

        syllable = Normalize(syllable).Replace("ü", "v");
        while (syllable.Length > 0 && syllable[^1] is >= '1' and <= '5')
            syllable = syllable[..^1];
        if (syllable.Length == 0) return [];

        string initial;
        string final;
        if (syllable.StartsWith("zh", StringComparison.Ordinal))
        {
            initial = CommonInitialKey("zh", mode);
            final = syllable[2..];
        }
        else if (syllable.StartsWith("ch", StringComparison.Ordinal))
        {
            initial = CommonInitialKey("ch", mode);
            final = syllable[2..];
        }
        else if (syllable.StartsWith("sh", StringComparison.Ordinal))
        {
            initial = CommonInitialKey("sh", mode);
            final = syllable[2..];
        }
        else if ("bpmfdtnlgkhjqxrzcsyw".Contains(syllable[0]))
        {
            initial = syllable[0].ToString();
            final = syllable[1..];
        }
        else
        {
            return CommonZeroInitialCodes(syllable, mode);
        }

        var codes = new List<string> { initial + CommonFinalKey(final, mode) };
        if ("jqxy".Contains(syllable[0]) && final == "u")
            codes.Add(initial + CommonFinalKey("v", mode));
        if (mode == PinyinFilterModes.Microsoft && final is "ue" or "ve")
            codes.Add(initial + "v");
        return codes.Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// 无飞键道 U357（U357-21X21-M40-D0）与神韵 Overall-17
    ///（SNOW-SHENYUN-21X26-PRODUCTION）的纯双拼部分。
    /// 映射冻结自 rime-snow-pinyin/docs/shenyun-u357-mapping.json 与
    /// config/shenyun-21x26-mapping.json；U357 mappingSha256：
    /// e8e3a96f7b929e3e947f9f15c11282349a37ea4f980892b35056badc5f9367a3。
    /// </summary>
    private static string[] ToShenyunCodes(string syllable, string mode)
    {
        syllable = Normalize(syllable).Replace("ü", "v");
        while (syllable.Length > 0 && syllable[^1] is >= '1' and <= '5')
            syllable = syllable[..^1];
        if (syllable.Length == 0 || syllable is "hng" or "m" or "n" or "ng" or "ê")
            return [];

        string initial;
        string final;
        if (syllable.StartsWith("zh", StringComparison.Ordinal))
        {
            initial = mode == PinyinFilterModes.ShenyunU357 ? "k" : "f";
            final = syllable[2..];
        }
        else if (syllable.StartsWith("ch", StringComparison.Ordinal))
        {
            initial = mode == PinyinFilterModes.ShenyunU357 ? "w" : "v";
            final = syllable[2..];
        }
        else if (syllable.StartsWith("sh", StringComparison.Ordinal))
        {
            initial = mode == PinyinFilterModes.ShenyunU357 ? "e" : "w";
            final = syllable[2..];
        }
        else if ("jqx".Contains(syllable[0]))
        {
            initial = syllable[0].ToString();
            final = NormalizeShenyunUFinal(syllable[1..]);
        }
        else if (syllable[0] == 'y')
        {
            initial = "y";
            final = NormalizeShenyunUFinal(syllable[1..]);
        }
        else if (syllable[0] == 'w')
        {
            initial = mode == PinyinFilterModes.ShenyunU357 ? "s" : "q";
            final = syllable[1..];
        }
        else if ("bpmfdtnlgkhrzcs".Contains(syllable[0]))
        {
            initial = mode == PinyinFilterModes.ShenyunOverall17 && syllable[0] == 'f'
                ? "j"
                : syllable[0].ToString();
            final = syllable[1..];
        }
        else
        {
            initial = mode == PinyinFilterModes.ShenyunU357 ? "r" : "x";
            final = syllable;
        }

        if (final == "ue") final = "ve";
        var finalKey = ShenyunFinalKey(final, mode);
        return finalKey.Length == 0 ? [] : [initial + finalKey];
    }

    private static string NormalizeShenyunUFinal(string final) => final switch
    {
        "u" => "v",
        "uan" => "van",
        "ue" => "ve",
        "un" => "vn",
        _ => final
    };

    private static string ShenyunFinalKey(string final, string mode) => mode switch
    {
        PinyinFilterModes.ShenyunU357 => final switch
        {
            "a" => "w", "ai" => "k", "an" => "j", "ang" => "n", "ao" => "f",
            "e" => "s", "ei" or "er" or "vn" => "e", "en" => "m", "eng" => "r",
            "i" => "l", "ia" => "f", "ian" or "ong" => "p", "iang" => "j",
            "iao" or "ua" => "c", "ie" => "z", "in" or "un" => "b",
            "ing" or "uang" => "t", "iong" => "n", "iu" or "o" or "uai" => "d",
            "ou" => "q", "u" => "h", "uan" => "x", "ui" or "v" => "g",
            "uo" => "y", "van" => "r", "ve" => "k",
            _ => ""
        },
        PinyinFilterModes.ShenyunOverall17 => final switch
        {
            "a" => "a", "ai" => "h", "an" => "o", "ang" => "y", "ao" => "s",
            "e" => "e", "ei" => "w", "en" => "j", "eng" => "n", "er" => "u",
            "i" => "i", "ia" or "ong" => "k", "ian" or "uang" => "p",
            "iang" or "ui" => "l", "iao" => "d", "ie" => "z", "in" => "c",
            "ing" or "uai" => "r", "iong" or "uan" => "q", "iu" or "ua" => "x",
            "o" or "uo" => "m", "ou" => "f", "u" => "u", "un" or "van" => "t",
            "v" => "v", "ve" => "g", "vn" => "b",
            _ => ""
        },
        _ => ""
    };

    private static string CommonInitialKey(string initial, string mode) => (mode, initial) switch
    {
        (PinyinFilterModes.IntelligentAbc, "zh") => "a",
        (PinyinFilterModes.IntelligentAbc, "ch") => "e",
        (PinyinFilterModes.IntelligentAbc, "sh") => "v",
        (PinyinFilterModes.PinyinJiajia, "zh") => "v",
        (PinyinFilterModes.PinyinJiajia, "ch") => "u",
        (PinyinFilterModes.PinyinJiajia, "sh") => "i",
        (PinyinFilterModes.Ziguang, "zh") => "u",
        (PinyinFilterModes.Ziguang, "ch") => "a",
        (PinyinFilterModes.Ziguang, "sh") => "i",
        (_, "zh") => "v",
        (_, "ch") => "i",
        _ => "u"
    };

    private static string[] CommonZeroInitialCodes(string syllable, string mode)
    {
        if (mode is PinyinFilterModes.IntelligentAbc or PinyinFilterModes.Ziguang)
            return ["o" + CommonFinalKey(syllable, mode)];

        if (mode == PinyinFilterModes.Ziranma)
        {
            if (syllable.Length == 1) return [syllable + syllable];
            if (syllable is "ang" or "eng" or "ong")
                return [syllable[0] + CommonFinalKey(syllable, mode)];
            if (syllable.Length == 2 && "ioun".Contains(syllable[1]))
            {
                var derived = syllable[0] + CommonFinalKey(syllable, mode);
                return new[] { syllable, derived }.Distinct(StringComparer.Ordinal).ToArray();
            }
            return [syllable];
        }

        var results = new List<string>();
        if (syllable[0] is 'a' or 'e')
            results.Add(syllable[0] + CommonFinalKey(syllable, mode));
        else
            results.Add(CommonFinalKey(syllable, mode));
        results.Add("o" + CommonFinalKey(syllable, mode));
        return results.Where(code => code.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
    }

    // 键位依据 rime/rime-double-pinyin；搜狗、紫光补充方案依据 iDvel/rime-ice。
    // 此处只保留筛选所需的声母/韵母映射，不引入 Rime 引擎或词库行为。
    private static string CommonFinalKey(string final, string mode) => mode switch
    {
        PinyinFilterModes.Ziranma => final switch
        {
            "iu" => "q", "ia" or "ua" => "w", "uan" or "van" => "r",
            "ue" or "ve" => "t", "ing" or "uai" => "y", "uo" => "o",
            "un" or "vn" => "p", "ong" or "iong" => "s", "iang" or "uang" => "d",
            "en" => "f", "eng" => "g", "ang" => "h", "ian" => "m", "an" => "j",
            "iao" => "c", "ao" => "k", "ai" => "l", "ei" => "z", "ie" => "x",
            "ui" => "v", "ou" => "b", "in" => "n", _ => final
        },
        PinyinFilterModes.Microsoft or PinyinFilterModes.Sogou => final switch
        {
            "iu" => "q", "ia" or "ua" => "w", "er" or "uan" or "van" => "r",
            "ue" or "ve" => "t", "v" or "uai" => "y", "uo" => "o",
            "un" or "vn" => "p", "ong" or "iong" => "s", "iang" or "uang" => "d",
            "en" => "f", "eng" => "g", "ang" => "h", "ian" => "m", "an" => "j",
            "iao" => "c", "ao" => "k", "ai" => "l", "ei" => "z", "ie" => "x",
            "ui" => "v", "ou" => "b", "in" => "n", "ing" => ";", _ => final
        },
        PinyinFilterModes.IntelligentAbc => final switch
        {
            "ei" => "q", "ian" => "w", "er" or "iu" => "r", "iang" or "uang" => "t",
            "ing" => "y", "uo" => "o", "uan" => "p", "ong" or "iong" => "s",
            "ia" or "ua" => "d", "en" => "f", "eng" => "g", "ang" => "h", "an" => "j",
            "iao" => "z", "ao" => "k", "in" or "uai" => "c", "ai" => "l", "ie" => "x",
            "ou" => "b", "un" or "vn" => "n", "ue" or "ve" or "ui" => "m", _ => final
        },
        PinyinFilterModes.PinyinJiajia => final switch
        {
            "iu" => "n", "ia" or "ua" => "b", "er" or "ing" => "q",
            "uan" or "van" => "c", "ue" or "ve" or "uai" => "x", "uo" => "o",
            "un" or "vn" => "z", "ong" or "iong" => "y", "iang" or "uang" => "h",
            "en" => "r", "eng" => "t", "ang" => "g", "ian" => "j", "an" => "f",
            "iao" => "k", "ao" => "d", "ai" => "s", "ei" => "w", "ie" => "m",
            "ui" => "v", "ou" => "p", "in" => "l", _ => final
        },
        PinyinFilterModes.Ziguang => final switch
        {
            "en" => "w", "eng" => "t", "in" or "uai" => "y", "uo" => "o", "ai" => "p",
            "iang" or "uang" => "g", "ang" => "s", "ie" => "d", "ian" => "f",
            "ong" or "iong" => "h", "er" or "iu" => "j", "ei" => "k", "uan" => "l",
            "ing" => ";", "ou" => "z", "ia" or "ua" => "x", "iao" => "b",
            "ue" or "ve" or "ui" => "n", "un" => "m", "ao" => "q", "an" => "r", _ => final
        },
        _ => final
    };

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

            var parts = GetPinyin(text[start..i])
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

    /// <summary>
    /// NPinyin.Core 3.0.0 incorrectly returns "e" for “二”. Convert the surrounding
    /// segments separately so the corrected "er" remains one syllable.
    /// </summary>
    internal static string GetPinyin(string text)
    {
        if (text.IndexOf('二') < 0) return NPinyin.Pinyin.GetPinyin(text);

        var segments = text.Split('二');
        var pinyin = new StringBuilder();
        for (var i = 0; i < segments.Length; i++)
        {
            if (i > 0) pinyin.Append(" er ");
            if (segments[i].Length > 0)
                pinyin.Append(NPinyin.Pinyin.GetPinyin(segments[i]));
        }
        return pinyin.ToString();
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
            var parts = GetPinyin(text[start..position])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var codes = parts.Select(ToJiandaoCodes).Where(c => c.Length > 0).ToArray();
            if (MatchesWholeJiandaoCodes(codes, token)) return true;
            if (MatchesJiandaoInitials(codes, token)) return true;
        }

        return false;
    }

    private static bool MatchesCommonShuangpinToken(string text, string token, string mode)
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
            var choices = GetPinyin(text[start..position])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => ToCommonShuangpinCodes(part, mode))
                .Where(codes => codes.Length > 0)
                .ToArray();
            if (MatchesWholeJiandaoCodes(choices, token)) return true;
            if (MatchesJiandaoInitials(choices, token)) return true;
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
