namespace ClipboardManager;

internal static class FileJumpPathComparer
{
    public static string Normalize(string? path) =>
        string.IsNullOrWhiteSpace(path) ? "" : path.Trim().TrimEnd('\\', '/');

    public static bool Equals(string? left, string? right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
}
