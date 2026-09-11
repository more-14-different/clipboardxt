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
        bool Commit);

    internal static Command Resolve(bool ctrl, bool shift)
    {
        if (shift)
            return new Command(SelectionKind.ExtendRange, Commit: false);

        if (ctrl)
            return new Command(SelectionKind.Toggle, Commit: false);

        return new Command(SelectionKind.Replace, Commit: true);
    }
}
