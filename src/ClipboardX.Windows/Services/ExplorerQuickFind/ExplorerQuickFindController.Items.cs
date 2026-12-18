using System.IO;

namespace ClipboardManager;

internal enum ExplorerQuickFindFilterMode
{
    All,
    Favorites,
    Recent,
    Tagged,
}

internal enum ExplorerQuickFindLocationFilterMode
{
    All,
    CurrentFolder,
    OtherFolders,
}

internal enum ExplorerQuickFindItemTypeFilterMode
{
    All,
    Files,
    Folders,
}

public sealed partial class ExplorerQuickFindController
{
    internal static List<QuickFindResultItem> PrepareResultItems(
        IReadOnlyList<QuickFindResultItem> source,
        ExplorerQuickFindDataSnapshot snapshot,
        SearchQuerySpec spec,
        string baseFolder,
        int maxResults,
        ExplorerQuickFindFilterMode filterMode,
        ExplorerQuickFindLocationFilterMode locationFilterMode = ExplorerQuickFindLocationFilterMode.All,
        ExplorerQuickFindItemTypeFilterMode itemTypeFilterMode = ExplorerQuickFindItemTypeFilterMode.All)
    {
        spec = PathSearchQuery.Normalize(spec);
        var items = source.ToList();
        var seen = new HashSet<string>(
            items.Select(item => item.FullPath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var path in snapshot.CandidatePaths)
        {
            if (seen.Contains(path) || !PathExists(path)) continue;
            var tags = snapshot.IsFavorite(path) ? " 收藏" : "";
            if (snapshot.IsRecent(path)) tags += " 常用";
            tags += " " + string.Join(" ", snapshot.Tags(path));
            if (!spec.IsEmpty && !MatchesPathOrTags(spec, PathSearchQuery.NormalizeSeparators(path) + tags)) continue;

            var global = !IsWithinFolder(path, baseFolder);
            items.Add(QuickFindResultItem.FromPath(path, baseFolder, global));
            seen.Add(path);
        }

        foreach (var item in items)
        {
            item.ApplyMetadata(snapshot);
            item.ApplyPathMatch(spec, QuickFindSearchablePath(item.FullPath, baseFolder, spec));
        }

        IEnumerable<(QuickFindResultItem item, int index)> filtered = items
            .Select((item, index) => (item, index))
            .Where(value => filterMode switch
            {
                ExplorerQuickFindFilterMode.Favorites => value.item.IsFavorite,
                ExplorerQuickFindFilterMode.Recent => value.item.IsRecent,
                ExplorerQuickFindFilterMode.Tagged => value.item.HasFileTags,
                _ => true,
            })
            .Where(value => locationFilterMode switch
            {
                ExplorerQuickFindLocationFilterMode.CurrentFolder =>
                    value.item.IsDirectChild && !value.item.IsGlobalMatch,
                ExplorerQuickFindLocationFilterMode.OtherFolders => value.item.IsGlobalMatch,
                _ => true,
            })
            .Where(value => itemTypeFilterMode switch
            {
                ExplorerQuickFindItemTypeFilterMode.Files => !value.item.IsDirectory,
                ExplorerQuickFindItemTypeFilterMode.Folders => value.item.IsDirectory,
                _ => true,
            });

        return filtered
            .OrderByDescending(value => value.item.IsFavorite)
            .ThenByDescending(value => value.item.IsRecent)
            .ThenByDescending(value => value.item.UseCount)
            .ThenByDescending(value => value.item.LastUsedUtcTicks)
            .ThenBy(value => value.item.IsGlobalMatch)
            .ThenBy(value => value.index)
            .Take(maxResults)
            .Select(value => value.item)
            .ToList();
    }

    private static bool PathExists(string path) =>
        File.Exists(path) || Directory.Exists(path);

    private static bool MatchesPathOrTags(SearchQuerySpec spec, string searchable) =>
        spec.MatchesTextOrPinyin(
            searchable,
            (_, token) => searchable.Contains(token, StringComparison.OrdinalIgnoreCase)
                || PinyinSearchIndex.MatchesToken(searchable, token, ClipboardEntry.PinyinFilterMode));

    private static bool IsWithinFolder(string path, string folder)
    {
        var normalizedPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedFolder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedPath.StartsWith(normalizedFolder + "\\", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedFolder + "/", StringComparison.OrdinalIgnoreCase);
    }
}
