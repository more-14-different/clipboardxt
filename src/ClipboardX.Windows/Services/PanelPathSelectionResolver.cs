namespace ClipboardManager;

internal static class PanelPathSelectionResolver
{
    internal static IReadOnlyList<string> Resolve(
        IEnumerable<string> visiblePaths,
        IEnumerable<string> selectedPaths,
        string? currentPath)
    {
        var selected = new HashSet<string>(
            selectedPaths.Where(path => !string.IsNullOrWhiteSpace(path)),
            StringComparer.OrdinalIgnoreCase);
        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in visiblePaths)
        {
            if (string.IsNullOrWhiteSpace(path)
                || !selected.Contains(path)
                || !seen.Add(path))
            {
                continue;
            }
            resolved.Add(path);
        }

        if (resolved.Count == 0
            && !string.IsNullOrWhiteSpace(currentPath)
            && seen.Add(currentPath))
        {
            resolved.Add(currentPath);
        }

        return resolved;
    }
}
