namespace ClipboardManager;

internal readonly record struct KeyboardHookRequirements(
    bool PopupVisible,
    BatchPasteQueueMode BatchMode,
    int BatchQueueCount,
    bool AwaitingAltChordCleanup,
    bool AwaitingQueueCompletion,
    bool HasGlobalClipboardShortcutSounds,
    bool ReplacesSystemWinV,
    bool HasPendingPanelInputOwner);

internal static class KeyboardHookRequirementPolicy
{
    public static bool IsRequired(KeyboardHookRequirements requirements) =>
        requirements.PopupVisible
        || (requirements.BatchMode != BatchPasteQueueMode.Off
            && requirements.BatchQueueCount > 0)
        || requirements.AwaitingAltChordCleanup
        || requirements.AwaitingQueueCompletion
        || requirements.HasGlobalClipboardShortcutSounds
        || requirements.ReplacesSystemWinV
        || requirements.HasPendingPanelInputOwner;
}
