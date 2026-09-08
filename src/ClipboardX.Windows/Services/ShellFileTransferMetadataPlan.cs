namespace ClipboardManager.Services;

internal readonly record struct ShellFileTransferMetadataDecision(
    string SourcePath,
    string? MovedDestinationPath);

internal static class ShellFileTransferMetadataPlan
{
    internal static IReadOnlyList<ShellFileTransferMetadataDecision> Build(
        ShellFileTransferOperation requestedOperation,
        ShellFileTransferResult result)
    {
        return result.Completed
            .Where(item => !string.IsNullOrWhiteSpace(item.SourcePath))
            .GroupBy(item => item.SourcePath, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ShellFileTransferMetadataDecision(
                group.Key,
                requestedOperation == ShellFileTransferOperation.Move
                    ? group.LastOrDefault(item => item.Operation == ShellFileTransferOperation.Move)
                        .DestinationPath
                    : null))
            .ToArray();
    }
}
