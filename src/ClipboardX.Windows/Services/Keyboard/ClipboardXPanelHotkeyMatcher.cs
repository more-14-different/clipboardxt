namespace ClipboardManager;

internal enum ClipboardXPanelHotkeyKind
{
    None,
    Clipboard,
    FileJump,
    ExplorerQuickFind,
    ExplorerCopyTo,
    ExplorerMoveTo,
}

internal static class ClipboardXPanelHotkeyMatcher
{
    internal static ClipboardXPanelHotkeyKind Match(
        AppSettings settings,
        uint key,
        bool control,
        bool alt,
        bool shift,
        bool windows)
    {
        if (Matches(settings.HotkeyModifiers, settings.HotkeyKey))
            return ClipboardXPanelHotkeyKind.Clipboard;
        if (Matches(settings.FileJumpHotkeyModifiers, settings.FileJumpHotkeyKey))
            return ClipboardXPanelHotkeyKind.FileJump;
        if (Matches(settings.ExplorerQuickFindHotkeyModifiers, settings.ExplorerQuickFindHotkeyKey))
            return ClipboardXPanelHotkeyKind.ExplorerQuickFind;
        if (Matches(settings.ExplorerCopyToHotkeyModifiers, settings.ExplorerCopyToHotkeyKey))
            return ClipboardXPanelHotkeyKind.ExplorerCopyTo;
        if (Matches(settings.ExplorerMoveToHotkeyModifiers, settings.ExplorerMoveToHotkeyKey))
            return ClipboardXPanelHotkeyKind.ExplorerMoveTo;
        return ClipboardXPanelHotkeyKind.None;

        bool Matches(uint required, uint configuredKey) =>
            configuredKey == key
            && control == ((required & Win32.MOD_CONTROL) != 0)
            && alt == ((required & Win32.MOD_ALT) != 0)
            && shift == ((required & Win32.MOD_SHIFT) != 0)
            && windows == ((required & Win32.MOD_WIN) != 0);
    }
}
