namespace ClipboardManager;

internal static class ExplorerQuickFindTagTargetResolver
{
    internal static List<QuickFindResultItem> Resolve(
        IEnumerable<QuickFindResultItem> selected,
        QuickFindResultItem? focused)
    {
        var items = selected.ToList();
        if (items.Count == 0 && focused != null)
            items.Add(focused);
        return items;
    }
}
