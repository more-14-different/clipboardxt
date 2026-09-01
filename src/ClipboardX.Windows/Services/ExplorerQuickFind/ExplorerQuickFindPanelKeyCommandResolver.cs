namespace ClipboardManager;

internal static class ExplorerQuickFindPanelKeyCommandResolver
{
    internal enum CommandKind
    {
        None,
        ToggleDetails,
    }

    internal static CommandKind Resolve(
        uint virtualKey,
        bool ctrl,
        bool alt,
        bool win) =>
        virtualKey == Win32.VK_F1 && !ctrl && !alt && !win
            ? CommandKind.ToggleDetails
            : CommandKind.None;
}
