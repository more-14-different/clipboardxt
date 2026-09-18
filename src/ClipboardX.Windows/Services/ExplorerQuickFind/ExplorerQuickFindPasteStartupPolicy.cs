namespace ClipboardManager;

internal enum ExplorerQuickFindPasteChord
{
    None,
    CtrlV,
    ShiftInsert,
}

internal static class ExplorerQuickFindPasteStartupPolicy
{
    internal static bool ShouldOpenExplicitPanel(bool isDesktop) => isDesktop;

    internal static ExplorerQuickFindPasteChord MatchChord(
        uint virtualKey,
        bool control,
        bool alt,
        bool shift,
        bool windows)
    {
        if (!alt && !windows && control && !shift && virtualKey == Win32.VK_V)
            return ExplorerQuickFindPasteChord.CtrlV;
        if (!alt && !windows && !control && shift && virtualKey == Win32.VK_INSERT)
            return ExplorerQuickFindPasteChord.ShiftInsert;
        return ExplorerQuickFindPasteChord.None;
    }

    internal static bool FocusAcceptsPasteToSearch(
        IntPtr focus,
        string className,
        IntPtr caret,
        int left,
        int top,
        int right,
        int bottom)
    {
        if (!ExplorerQuickFindForegroundPolicy.FocusAcceptsTyping(
                focus,
                className,
                caret,
                left,
                top,
                right,
                bottom))
        {
            return false;
        }

        // Typing may legitimately drive Explorer's navigation tree. Pasting a
        // search phrase must be narrower: only the folder/desktop item surface
        // owns this otherwise meaningless text-paste gesture.
        return !className.Equals("SysTreeView32", StringComparison.OrdinalIgnoreCase);
    }
}
