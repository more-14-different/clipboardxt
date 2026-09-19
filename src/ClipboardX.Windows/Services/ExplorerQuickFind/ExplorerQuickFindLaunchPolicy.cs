using System.IO;

namespace ClipboardManager;

internal static class ExplorerQuickFindLaunchPolicy
{
    /// <summary>
    /// 只有完整选区恰好包含一个文件夹时，才把它作为显式搜索范围。
    /// </summary>
    internal static string? TryGetSingleSelectedFolder(
        IReadOnlyList<string>? selectedPaths)
    {
        if (selectedPaths is not { Count: 1 }) return null;
        var path = selectedPaths[0];
        return !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)
            ? path
            : null;
    }

    /// <summary>
    /// 显式单选文件夹优先；否则使用热键触发位置的就地目录；两者都不可用才回退桌面。
    /// </summary>
    internal static string ResolveFolder(
        string? singleSelectedFolder,
        string? inPlaceFolder,
        string desktopFolder) =>
        !string.IsNullOrWhiteSpace(singleSelectedFolder)
            ? singleSelectedFolder
            : !string.IsNullOrWhiteSpace(inPlaceFolder)
                ? inPlaceFolder
                : desktopFolder;

    /// <summary>
    /// Explorer 内通过 typing/paste 启动的 Quick Find，打开单个文件夹时应复用
    /// 发起搜索的窗口。桌面与显式面板没有可安全替换的普通 Explorer 视图。
    /// </summary>
    internal static string? TryGetFolderForInPlaceDefaultOpen(
        bool isExplicitSession,
        bool isDesktopSession,
        IReadOnlyList<string>? selectedPaths) =>
        !isExplicitSession && !isDesktopSession
            ? TryGetSingleSelectedFolder(selectedPaths)
            : null;
}
