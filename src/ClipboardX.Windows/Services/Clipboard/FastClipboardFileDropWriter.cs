namespace ClipboardManager;

internal static class FastClipboardFileDropWriter
{
    internal static Task<bool> TrySetAsync(
        IntPtr ownerHwnd,
        IReadOnlyList<string> paths,
        int maxAttempts = 5,
        int retryDelayMs = 25)
    {
        if (ownerHwnd == IntPtr.Zero || paths.Count == 0)
            return Task.FromResult(false);

        return NativeClipboardWriteRetry.TrySetAsync(
            () => Win32.TrySetClipboardFileDropListNative(paths, ownerHwnd),
            $"quick_find_file_drop count={paths.Count}",
            ownerHwnd,
            maxAttempts,
            retryDelayMs);
    }
}
