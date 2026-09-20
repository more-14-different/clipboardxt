using System.IO;

namespace ClipboardManager.Services;

internal sealed record ExplorerQuickFindFavoriteSelection(string Path, bool IsDirectory);

internal sealed record ExplorerQuickFindParentTagMutation(string Tag, IReadOnlyList<string> Paths);

internal static class ExplorerQuickFindFavoriteTagPlanner
{
    internal static IReadOnlyList<ExplorerQuickFindParentTagMutation> Build(
        IEnumerable<ExplorerQuickFindFavoriteSelection> selectedItems,
        bool isAddingFavorites)
    {
        var items = selectedItems
            .Where(item => !string.IsNullOrWhiteSpace(item.Path))
            .DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (!isAddingFavorites || items.Length <= 1) return [];

        var pathsByTag = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item.IsDirectory) continue;
            var tag = GetParentFolderName(item.Path);
            if (tag.Length == 0) continue;

            if (!pathsByTag.TryGetValue(tag, out var paths))
            {
                paths = [];
                pathsByTag.Add(tag, paths);
            }
            paths.Add(item.Path);
        }

        return pathsByTag
            .Select(pair => new ExplorerQuickFindParentTagMutation(pair.Key, pair.Value))
            .ToArray();
    }

    private static string GetParentFolderName(string path)
    {
        try
        {
            var parent = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(parent)) return "";
            return Path.GetFileName(Path.TrimEndingDirectorySeparator(parent));
        }
        catch (ArgumentException)
        {
            return "";
        }
    }
}
