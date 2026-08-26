namespace ClipboardManager.Services;

internal static class FileTransferCaptureGateProtocol
{
    private const string StartPrefix = "start:";
    internal const string Ready = "ready";
    internal const string Done = "done";

    internal static string Start(string token) => StartPrefix + token;

    internal static bool TryReadStart(string? message, out string token)
    {
        token = "";
        if (string.IsNullOrWhiteSpace(message)
            || !message.StartsWith(StartPrefix, StringComparison.Ordinal))
            return false;

        var rawToken = message[StartPrefix.Length..];
        if (!Guid.TryParseExact(rawToken, "N", out var parsed)) return false;
        token = parsed.ToString("N");
        return true;
    }
}
