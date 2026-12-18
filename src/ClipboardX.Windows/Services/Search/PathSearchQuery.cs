using System.Text;

namespace ClipboardManager;

internal static class PathSearchQuery
{
    internal static SearchQuerySpec Normalize(SearchQuerySpec spec)
    {
        var normalized = NormalizeSeparators(spec.Raw);
        return normalized == spec.Raw ? spec : SearchQuerySpec.Parse(normalized);
    }

    internal static string NormalizeSeparators(string text)
    {
        if (text.IndexOfAny(['/', '\\']) < 0) return text;

        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            if (text[i] is not ('/' or '\\'))
            {
                result.Append(text[i++]);
                continue;
            }

            var start = i;
            while (i < text.Length && text[i] is '/' or '\\') i++;
            // Preserve UNC prefixes, including after a query's leading anchor space.
            var isPrefix = start == 0 || char.IsWhiteSpace(text[start - 1]);
            result.Append('\\', isPrefix && i - start >= 2 ? 2 : 1);
        }

        return result.ToString();
    }
}
