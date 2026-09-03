namespace ClipboardManager;

internal static class ShellDialogNavigateRetryPolicy
{
    internal const uint Busy = 0x800700AA;
    internal const uint EFail = 0x80004005;

    internal static IReadOnlyList<int> DelaysMilliseconds { get; } =
        [0, 150, 300, 500, 800, 1200];

    internal static bool ShouldRetry(uint exitCode, int attempt) =>
        attempt < DelaysMilliseconds.Count - 1
        && exitCode is Busy or EFail;
}
