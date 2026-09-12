using System.IO;
using ClipboardManager.Services;

namespace ClipboardManager;

internal enum ExplorerQuickFindItemAction
{
    CopyToClipboard,
    CopyToCurrentFolder,
    MoveToCurrentFolder,
}

internal readonly record struct SelectedPathItemPresentation(
    string Noun,
    CommandIconKind IconKind,
    string DirectOpen,
    string OpenNormally,
    string OpenAsAdministrator,
    string OpenWithHelix,
    string OpenWithZed)
{
    internal static SelectedPathItemPresentation Create(PanelPathItemKind itemKind)
    {
        var noun = itemKind switch
        {
            PanelPathItemKind.File => "文件",
            PanelPathItemKind.Folder => "文件夹",
            _ => "文件(夹)",
        };
        var iconKind = itemKind switch
        {
            PanelPathItemKind.File => CommandIconKind.File,
            PanelPathItemKind.Folder => CommandIconKind.Folder,
            _ => CommandIconKind.FileFolder,
        };
        return new SelectedPathItemPresentation(
            noun,
            iconKind,
            $"直接打开{noun}",
            $"普通打开{noun}",
            $"以管理员身份打开{noun}",
            $"用 Helix 打开{noun}",
            $"用 Zed 打开{noun}");
    }
}

internal readonly record struct SelectedItemActionLabels(
    string Group,
    string CopyToClipboard,
    string CopyToCurrentFolder,
    string MoveToCurrentFolder)
{
    internal static SelectedItemActionLabels Create(PanelPathItemKind itemKind)
    {
        var noun = SelectedPathItemPresentation.Create(itemKind).Noun;
        return new SelectedItemActionLabels(
            $"所选{noun}操作",
            $"将所选{noun}复制到剪贴板",
            $"将所选{noun}复制到当前目录",
            $"将所选{noun}移动到当前目录");
    }
}

internal static class ExplorerQuickFindCurrentFolderTransferPlanner
{
    internal static IReadOnlyList<string> PrepareSources(
        IEnumerable<string> sourcePaths,
        string destinationFolder,
        ShellFileTransferOperation operation)
    {
        var sources = ShellFileTransferService.NormalizeSources(sourcePaths);
        if (sources.Count == 0) return [];

        string destination;
        try
        {
            destination = Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(destinationFolder.Trim()));
        }
        catch
        {
            return [];
        }

        return sources
            .Where(source => !string.Equals(
                Path.TrimEndingDirectorySeparator(source),
                destination,
                StringComparison.OrdinalIgnoreCase))
            .Where(source => !ContainsDestinationFolder(source, destination))
            .Where(source => operation != ShellFileTransferOperation.Move
                || !string.Equals(
                    Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(source)),
                    destination,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static bool ContainsDestinationFolder(string source, string destination)
    {
        if (!Directory.Exists(source)) return false;
        var normalizedSource = Path.TrimEndingDirectorySeparator(source);
        return destination.StartsWith(
            normalizedSource + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }
}
