namespace ClipboardManager;

/// <summary>
/// Shared mutation rules for the three tag-like metadata fields exposed by the
/// file, folder and clipboard panels.
/// </summary>
internal enum TagMutationKind
{
    Append,
    Set,
    Remove,
    Clear
}

internal static class TagMutation
{
    internal static IReadOnlyList<string> Parse(string? text) => Normalize(
        (text ?? "").Split(
            TagSuggestionMatcher.TagSeparators,
            StringSplitOptions.RemoveEmptyEntries));

    internal static IReadOnlyList<string> Apply(
        IEnumerable<string>? existing,
        TagMutationKind kind,
        IEnumerable<string>? requested = null)
    {
        var current = Normalize(existing ?? []);
        var changes = Normalize(requested ?? []);

        return kind switch
        {
            TagMutationKind.Append => Normalize(current.Concat(changes)),
            TagMutationKind.Set => changes,
            TagMutationKind.Remove => current
                .Where(value => !changes.Contains(value, StringComparer.OrdinalIgnoreCase))
                .ToArray(),
            TagMutationKind.Clear => [],
            _ => current
        };
    }

    internal static string ApplyText(string? existing, TagMutationKind kind, string? requested = null) =>
        Format(Apply(Parse(existing), kind, Parse(requested)));

    internal static string Format(IEnumerable<string> values) =>
        string.Join(", ", Normalize(values));

    private static string[] Normalize(IEnumerable<string> values) => values
        .Select(value => value?.Trim() ?? "")
        .Where(value => value.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
