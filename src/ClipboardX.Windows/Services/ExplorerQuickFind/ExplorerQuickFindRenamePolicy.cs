namespace ClipboardManager;

internal static class ExplorerQuickFindRenamePolicy
{
    internal const long SuppressionMilliseconds = 1500;

    internal static bool ShouldSuppressStart(
        IntPtr f2Host,
        long f2Tick,
        IntPtr currentHost,
        long nowTick)
    {
        if (f2Host == IntPtr.Zero || f2Host != currentHost) return false;
        var elapsed = unchecked(nowTick - f2Tick);
        return elapsed >= 0 && elapsed < SuppressionMilliseconds;
    }
}
