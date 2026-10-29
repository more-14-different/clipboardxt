namespace ClipboardManager;

internal enum FileJumpCandidateCollectionChannel { Hotkey, AutoForeground }

internal readonly record struct FileJumpCandidateCollectionTicket(
    FileJumpCandidateCollectionChannel Channel,
    int Token);

internal sealed record FileJumpCandidateCollectionRequest(
    FileJumpCandidateCollectionChannel Channel,
    IntPtr DialogHwnd,
    IntPtr DialogRootHwnd,
    string? RememberedFolder,
    IReadOnlyList<string> RecentFolders,
    long RequestStartedTick = 0);
