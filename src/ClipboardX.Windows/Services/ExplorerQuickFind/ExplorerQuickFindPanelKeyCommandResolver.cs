namespace ClipboardManager;

internal static class ExplorerQuickFindPanelKeyCommandResolver
{
    internal enum CommandKind
    {
        None,
        ToggleDetails,
        CopySelectedItemsToClipboard,
    }

    internal static CommandKind Resolve(
        uint virtualKey,
        bool ctrl,
        bool alt,
        bool win,
        bool shift = false)
    {
        if (virtualKey == Win32.VK_C && ctrl && shift && !alt && !win)
            return CommandKind.CopySelectedItemsToClipboard;

        return virtualKey == Win32.VK_F1 && !ctrl && !alt && !shift && !win
            ? CommandKind.ToggleDetails
            : CommandKind.None;
    }
}
