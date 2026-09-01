namespace ClipboardManager;

/// <summary>
/// Reconciles the modifier high bits used by ToUnicode with the authoritative
/// low-level-hook modifier state. GetKeyboardState can retain a swallowed
/// registered-hotkey chord on the hook thread after the physical keys are up.
/// Toggle low bits such as CapsLock are preserved.
/// </summary>
internal static class KeyboardCharacterKeyState
{
    internal static void ReconcileModifiers(
        byte[] keyState,
        bool controlDown,
        bool altDown,
        bool shiftDown,
        bool windowsDown)
    {
        ArgumentNullException.ThrowIfNull(keyState);
        if (keyState.Length < 256)
            throw new ArgumentException("Keyboard state must contain 256 virtual-key entries.", nameof(keyState));

        SetFamily(keyState, shiftDown, 0x10, 0xA0, 0xA1);
        SetFamily(keyState, controlDown, 0x11, 0xA2, 0xA3);
        SetFamily(keyState, altDown, 0x12, 0xA4, 0xA5);
        SetFamily(keyState, windowsDown, 0x5B, 0x5C);
    }

    private static void SetFamily(byte[] keyState, bool down, params int[] virtualKeys)
    {
        var highBit = down ? 0x80 : 0;
        foreach (var virtualKey in virtualKeys)
            keyState[virtualKey] = (byte)((keyState[virtualKey] & 0x7F) | highBit);
    }
}
