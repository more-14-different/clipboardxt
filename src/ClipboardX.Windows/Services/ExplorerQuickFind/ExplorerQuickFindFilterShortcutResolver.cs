namespace ClipboardManager;

internal enum ExplorerQuickFindFilterAxis
{
    Primary,
    Location,
    ItemType,
}

internal sealed record ExplorerQuickFindFilterShortcut(
    ExplorerQuickFindFilterAxis Axis,
    int Index);

internal static class ExplorerQuickFindFilterShortcutResolver
{
    internal static ExplorerQuickFindFilterShortcut? Resolve(
        uint virtualKey,
        bool ctrl,
        bool alt,
        bool shift,
        bool win)
    {
        if (win || !alt) return null;

        if (!ctrl && !shift && virtualKey is >= 0x31 and <= 0x34)
            return new(ExplorerQuickFindFilterAxis.Primary, (int)(virtualKey - 0x31));

        if (!ctrl && shift && virtualKey is >= 0x31 and <= 0x33)
            return new(ExplorerQuickFindFilterAxis.Location, (int)(virtualKey - 0x31));

        if (ctrl && !shift && virtualKey is >= 0x31 and <= 0x33)
            return new(ExplorerQuickFindFilterAxis.ItemType, (int)(virtualKey - 0x31));

        return null;
    }
}
