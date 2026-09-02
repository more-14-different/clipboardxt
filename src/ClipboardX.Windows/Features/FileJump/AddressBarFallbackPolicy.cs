namespace ClipboardManager;

/// <summary>Guards input simulation after an address-bar focus shortcut.</summary>
internal static class AddressBarFallbackPolicy
{
    internal static bool IsSafeFocus(
        bool belongsToDialog,
        string className,
        int focusTop,
        int dialogTop,
        int dialogHeight)
    {
        if (!belongsToDialog || dialogHeight <= 0)
            return false;

        var isEditableAddressControl =
            className.Contains("Edit", StringComparison.OrdinalIgnoreCase)
            || className.Contains("ComboBox", StringComparison.OrdinalIgnoreCase)
            || className.Contains("DirectUIHWND", StringComparison.Ordinal);

        return isEditableAddressControl
               && (long)(focusTop - dialogTop) * 100 < (long)dialogHeight * 55;
    }
}

/// <summary>Win32-free signals used to reject WPS auxiliary Qt windows.</summary>
internal readonly record struct WpsWindowShape(
    bool Visible,
    bool Enabled,
    int Width,
    int Height);
