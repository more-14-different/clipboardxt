namespace ClipboardManager;

/// <summary>
/// Stable process-wide identities used by pending, active and sequential panel
/// input owners. Every keyboard hook must use this vocabulary when deciding
/// whether to consume, defer or pass an event.
/// </summary>
internal enum PanelInputOwner
{
    None,
    Clipboard,
    FileJump,
    ExplorerQuickFind,
    TargetFolder,
    ExternalLauncher,
}
