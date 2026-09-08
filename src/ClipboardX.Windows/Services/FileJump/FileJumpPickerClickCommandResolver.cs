namespace ClipboardManager;

internal static class FileJumpPickerClickCommandResolver
{
    internal enum SelectionKind
    {
        Replace,
        ExtendRange,
        Toggle,
    }

    internal readonly record struct Command(
        SelectionKind Selection,
        bool Commit,
        bool PasteText);

    internal static Command Resolve(bool isTargetFolderMode, bool ctrl, bool shift)
    {
        if (shift)
            return new Command(SelectionKind.ExtendRange, Commit: false, PasteText: false);

        if (ctrl && isTargetFolderMode)
            return new Command(SelectionKind.Toggle, Commit: false, PasteText: false);

        return new Command(
            SelectionKind.Replace,
            Commit: true,
            PasteText: !isTargetFolderMode && !ctrl);
    }
}
