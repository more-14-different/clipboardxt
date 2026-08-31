namespace ClipboardManager;

internal static class ExplorerQuickFindLaunchPolicy
{
    /// <summary>
    /// 有 FileJump picker 时只接受其单选文件夹；null 表示当前 picker 应继续持有输入。
    /// 没有 picker 时使用桌面范围。
    /// </summary>
    internal static string? ResolveFolder(
        bool hasFileJumpPicker,
        string? singleSelectedFolder,
        string desktopFolder) =>
        hasFileJumpPicker ? singleSelectedFolder : desktopFolder;
}
