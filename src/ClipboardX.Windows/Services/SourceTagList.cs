namespace ClipboardManager.Services;

internal static class SourceTagList
{
    private const char Separator = '|';
    private const int MaxTags = 12;

    internal static string Merge(string? existing, string? tag)
    {
        var tags = Split(existing).ToList();
        tag = tag?.Trim();
        if (string.IsNullOrWhiteSpace(tag))
            return string.Join(Separator, tags);

        foreach (var candidate in Split(tag))
        {
            tags.RemoveAll(value => string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase));
            tags.Add(candidate);
        }

        if (tags.Count > MaxTags)
            tags.RemoveRange(0, tags.Count - MaxTags);
        return string.Join(Separator, tags);
    }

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
}
