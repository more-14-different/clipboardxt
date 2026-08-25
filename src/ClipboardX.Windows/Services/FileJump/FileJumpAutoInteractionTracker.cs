namespace ClipboardManager;

internal sealed class FileJumpAutoInteractionTracker
{
    public IntPtr ArmedDialog { get; private set; }
    public IntPtr ArmedRoot { get; private set; }
    public IntPtr FirstJumpDoneRoot { get; private set; }
    public IntPtr PickerOpenedRoot { get; private set; }

    public void Arm(IntPtr dialog, IntPtr root)
    {
        ArmedDialog = dialog;
        ArmedRoot = root;
    }

    public void Disarm()
    {
        ArmedDialog = IntPtr.Zero;
        ArmedRoot = IntPtr.Zero;
    }

    public bool IsArmedFor(IntPtr dialog) => ArmedDialog == dialog;

    public bool IsWithinArmedRoot(IntPtr root) =>
        ArmedRoot != IntPtr.Zero && ArmedRoot == root;

    public bool HasCompletedFirstJump(IntPtr root) =>
        root != IntPtr.Zero && FirstJumpDoneRoot == root;

    public void MarkFirstJumpDone(IntPtr root) => FirstJumpDoneRoot = root;

    public void ClearFirstJumpDone() => FirstJumpDoneRoot = IntPtr.Zero;

    public bool HasOpenedPicker(IntPtr root) =>
        root != IntPtr.Zero && PickerOpenedRoot == root;

    public void MarkPickerOpened(IntPtr root) => PickerOpenedRoot = root;

    public void ClearPickerOpened() => PickerOpenedRoot = IntPtr.Zero;
}
