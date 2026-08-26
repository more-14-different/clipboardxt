namespace ClipboardManager;

internal static class DesktopShellSelectionResultPolicy
{
    private const int SFalse = 1;
    private const int ElementNotFound = unchecked((int)0x80070490);

    internal static bool IsAuthoritativeEmpty(
        int getSelectionHresult,
        int itemCountHresult,
        int selectedItemCount) =>
        getSelectionHresult == SFalse
        || (getSelectionHresult == ElementNotFound
            && itemCountHresult >= 0
            && selectedItemCount == 0);
}
