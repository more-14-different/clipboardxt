namespace ClipboardManager;

/// <summary>
/// Captures one physical modifier snapshot and applies the FileJump picker's
/// panel/action-hotkey matching rules without coupling them to the WPF window.
/// </summary>
internal static class FileJumpPickerHotkeyMatcher
{
    internal readonly record struct ModifierState(
        bool Control,
        bool Shift,
        bool Alt,
        bool Win,
        bool Caps);

    public static ModifierState Capture() => new(
        Control: IsDown(0x11),
        Shift: IsDown(0x10) || IsDown(0xA0) || IsDown(0xA1),
        Alt: IsDown(0x12),
        Win: IsDown(0x5B) || IsDown(0x5C),
        Caps: IsDown(0x14));

    public static string PanelModifierDisplayName(string key) => key switch
    {
        "Alt" => "Alt",
        "Win" => "Win",
        "CapsLock" => "CapsLk",
        _ => "Ctrl",
    };

    public static bool MatchesPanelModifier(string configuredKey, ModifierState state) =>
        configuredKey switch
        {
            "Alt" => state.Alt && !state.Control,
            "Win" => state.Win && !state.Control && !state.Alt,
            "CapsLock" => state.Caps && !state.Control && !state.Alt,
            _ => state.Control && !state.Alt,
        };

    public static bool MatchesConfigured(
        uint modifiers,
        uint configuredKey,
        uint actualKey,
        ModifierState state)
    {
        if (actualKey != configuredKey) return false;

        return state.Control == ((modifiers & Win32.MOD_CONTROL) != 0)
            && state.Shift == ((modifiers & Win32.MOD_SHIFT) != 0)
            && state.Alt == ((modifiers & Win32.MOD_ALT) != 0)
            && state.Win == ((modifiers & Win32.MOD_WIN) != 0);
    }

    private static bool IsDown(int virtualKey) =>
        (Win32.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
}
