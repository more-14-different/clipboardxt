namespace ClipboardManager;

/// <summary>
/// Shared matching and replacement rules for file tags, folder keywords and
/// clipboard shortcut phrases.
/// </summary>
internal static class TagSuggestionMatcher
{
    internal static readonly char[] TagSeparators = [',', '\uFF0C', ';', '\uFF1B', '\r', '\n'];

    internal static IReadOnlyList<string> Match(
        IEnumerable<string?> candidates,
        string? text,
        int caretIndex,
        IReadOnlyCollection<char>? separators = null,
        int maxResults = 8)
    {
        if (maxResults <= 0) return [];

        text ??= "";
        var span = FindActiveToken(text, caretIndex, separators);
        var query = text[span.Start..span.End].Trim();
        var alreadyUsed = ReadOtherTokens(text, span, separators);

        return candidates
            .Select((value, index) => new { Value = (value ?? "").Trim(), Index = index })
            .Where(item => item.Value.Length > 0)
            .Where(item => !alreadyUsed.Contains(item.Value))
            .Where(item => !string.Equals(item.Value, query, StringComparison.OrdinalIgnoreCase))
            .GroupBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(item => new
            {
                item.Value,
                item.Index,
                Rank = query.Length == 0 ? 0
                    : item.Value.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0
                    : item.Value.Contains(query, StringComparison.OrdinalIgnoreCase) ? 1
                    : 2
            })
            .Where(item => item.Rank < 2)
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Index)
            .Take(maxResults)
            .Select(item => item.Value)
            .ToArray();
    }

    internal static (string Text, int CaretIndex) Apply(
        string? text,
        int caretIndex,
        string? suggestion,
        IReadOnlyCollection<char>? separators = null)
    {
        text ??= "";
        suggestion = (suggestion ?? "").Trim();
        if (suggestion.Length == 0)
            return (text, Math.Clamp(caretIndex, 0, text.Length));

        var span = FindActiveToken(text, caretIndex, separators);
        var leadingWhitespace = span.Start;
        while (leadingWhitespace < span.End && char.IsWhiteSpace(text[leadingWhitespace]))
            leadingWhitespace++;
        var trailingWhitespace = span.End;
        while (trailingWhitespace > leadingWhitespace && char.IsWhiteSpace(text[trailingWhitespace - 1]))
            trailingWhitespace--;

        var replacementStart = leadingWhitespace;
        var replacementLength = trailingWhitespace - leadingWhitespace;
        var updated = text.Remove(replacementStart, replacementLength)
            .Insert(replacementStart, suggestion);
        return (updated, replacementStart + suggestion.Length);
    }

    private static (int Start, int End) FindActiveToken(
        string text,
        int caretIndex,
        IReadOnlyCollection<char>? separators)
    {
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);
        if (separators == null || separators.Count == 0)
            return (0, text.Length);

        var start = caretIndex;
        while (start > 0 && !separators.Contains(text[start - 1]))
            start--;
        var end = caretIndex;
        while (end < text.Length && !separators.Contains(text[end]))
            end++;
        return (start, end);
    }

    private static HashSet<string> ReadOtherTokens(
        string text,
        (int Start, int End) active,
        IReadOnlyCollection<char>? separators)
    {
        if (separators == null || separators.Count == 0)
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return text
            .Remove(active.Start, active.End - active.Start)
            .Split(separators.ToArray(), StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
