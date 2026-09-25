namespace ClipboardManager.Services;

internal static class SourceTagList
{
    private const char Separator = '|';
    private const int MaxTags = 12;
    private const string LegacyClipboardXPrefix = "cx-";

    private static readonly HashSet<string> ClipboardXActionTags = new(
        ["g", "l", "e", "d", "m", "star"],
        StringComparer.OrdinalIgnoreCase);

    internal static string Merge(string? existing, string? tag)
    {
        var tags = Split(existing).Select(NormalizeTag).ToList();
        tag = tag?.Trim();
        if (string.IsNullOrWhiteSpace(tag))
            return string.Join(Separator, tags);

        foreach (var candidate in Split(tag).Select(NormalizeTag))
        {
            tags.RemoveAll(value => string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase));
            tags.Add(candidate);
        }

        if (tags.Count > MaxTags)
            tags.RemoveRange(0, tags.Count - MaxTags);
        return string.Join(Separator, tags);
    }

    internal static string Normalize(string? value) => string.Join(
        Separator,
        Split(value).Select(NormalizeTag).Distinct(StringComparer.OrdinalIgnoreCase));

    internal static IReadOnlyList<string> Split(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        return value
            .Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(tag => tag.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal static bool IsUserFacingTag(string tag) =>
        !string.IsNullOrWhiteSpace(tag)
        && !new[]
        {
            "foreground", "clipboard_owner", "ctrl_c", "ctrl_c_snapshot",
            "last_foreground", "foreground_now",
        }.Contains(tag, StringComparer.OrdinalIgnoreCase);

    internal static bool IsClipboardXActionTag(string tag)
    {
        tag = tag?.Trim() ?? "";
        return tag.StartsWith(LegacyClipboardXPrefix, StringComparison.OrdinalIgnoreCase)
               || ClipboardXActionTags.Contains(tag);
    }

    internal static string WithoutLegacyClipboardXPrefix(string tag)
    {
        tag = tag?.Trim() ?? "";
        return tag.StartsWith(LegacyClipboardXPrefix, StringComparison.OrdinalIgnoreCase)
            ? tag[LegacyClipboardXPrefix.Length..]
            : tag;
    }

    private static string NormalizeTag(string tag) =>
        IsClipboardXActionTag(tag) ? WithoutLegacyClipboardXPrefix(tag) : tag;
}
