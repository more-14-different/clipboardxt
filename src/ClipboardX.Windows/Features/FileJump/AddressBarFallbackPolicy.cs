namespace ClipboardManager;

/// <summary>Guards input simulation after an address-bar focus shortcut.</summary>
internal static class AddressBarFallbackPolicy
{
    internal static bool IsSafeFocus(
        bool belongsToDialog,
        string className,
        int focusTop,
        int focusBottom,
        int dialogTop,
        int dialogBottom)
    {
        if (!belongsToDialog || dialogBottom <= dialogTop
            || focusTop < dialogTop || focusBottom > dialogBottom || focusBottom <= focusTop)
            return false;

        var isEditableAddressControl =
            className.Contains("Edit", StringComparison.OrdinalIgnoreCase)
            || className.Contains("ComboBox", StringComparison.OrdinalIgnoreCase)
            || className.Contains("DirectUIHWND", StringComparison.Ordinal);

        return isEditableAddressControl
               && ((long)focusBottom - dialogTop) * 100 < ((long)dialogBottom - dialogTop) * 55;
    }

    internal static bool CanSendKeyboardInput(
        bool activationSucceeded,
        bool foregroundRootMatchesTarget) =>
        activationSucceeded && foregroundRootMatchesTarget;

    internal static bool IsExpectedAddressFocus(IntPtr expectedFocus, IntPtr currentFocus) =>
        expectedFocus != IntPtr.Zero && expectedFocus == currentFocus;
}

/// <summary>Win32-free signals used to reject WPS auxiliary Qt windows.</summary>
internal readonly record struct WpsWindowShape(
    bool Visible,
    bool Enabled,
    int Width,
    int Height);
