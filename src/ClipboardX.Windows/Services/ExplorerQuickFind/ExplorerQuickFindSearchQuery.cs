using System.Text.RegularExpressions;

namespace ClipboardManager;

/// <summary>
/// Separates panel-owned metadata terms from the path text sent to Everything.
/// The current-folder chip is searchable in either supported UI language.
/// </summary>
internal sealed class ExplorerQuickFindSearchQuery
{
    private const string ChineseCurrentFolderLabel = "当前文件夹";

    private static readonly Regex EnglishCurrentFolderPattern = new(
        @"(?<![\p{L}\p{N}_])current\s+folder(?![\p{L}\p{N}_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private ExplorerQuickFindSearchQuery(
        SearchQuerySpec originalSpec,
        SearchQuerySpec pathSpec,
        bool requiresCurrentFolder)
    {
        OriginalSpec = originalSpec;
        PathSpec = pathSpec;
        RequiresCurrentFolder = requiresCurrentFolder;
    }

    public SearchQuerySpec OriginalSpec { get; }
    public SearchQuerySpec PathSpec { get; }
    public bool RequiresCurrentFolder { get; }

    public static ExplorerQuickFindSearchQuery Parse(string? query)
    {
        var raw = query ?? "";
        var withoutMetadata = raw.Replace(
            ChineseCurrentFolderLabel,
            " ",
            StringComparison.OrdinalIgnoreCase);
        var requiresCurrentFolder = !string.Equals(raw, withoutMetadata, StringComparison.Ordinal);

        var withoutEnglishLabel = EnglishCurrentFolderPattern.Replace(withoutMetadata, " ");
        requiresCurrentFolder |= !string.Equals(
            withoutMetadata,
            withoutEnglishLabel,
            StringComparison.Ordinal);

        var pathQuery = requiresCurrentFolder
            ? string.Join(
                ' ',
                withoutEnglishLabel.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            : raw;

        return new ExplorerQuickFindSearchQuery(
            SearchQuerySpec.Parse(raw),
            SearchQuerySpec.Parse(pathQuery),
            requiresCurrentFolder);
    }

    public bool CurrentFolderTagMatches(QuickFindResultItem item) =>
        RequiresCurrentFolder && item.IsDirectChild && !item.IsGlobalMatch;
}
