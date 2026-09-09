using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ClipboardManager.Services;

internal enum PanelPathTextFormat
{
    FullPath,
    QuotedFullPath,
    ParentPath,
    QuotedParentPath,
    ItemName,
    FileNameWithoutExtension,
    ParentFolderName,
}

internal enum PanelPathItemKind
{
    File,
    Folder,
    Mixed,
}

internal readonly record struct PanelPathTextMenuLabels(
    string Group,
    string FullPath,
    string QuotedFullPath,
    string ParentPath,
    string QuotedParentPath,
    string ItemName,
    string FileNameWithoutExtension,
    string ParentFolderName)
{
    internal static PanelPathTextMenuLabels Create(bool isPaste, PanelPathItemKind itemKind)
    {
        var fullPath = (isPaste, itemKind) switch
        {
            (true, PanelPathItemKind.File) => "粘贴完整路径和文件名",
            (true, PanelPathItemKind.Folder) => "粘贴完整路径和文件夹名",
            (true, _) => "粘贴完整路径和文件(夹)名",
            (false, PanelPathItemKind.File) => "复制完整路径和文件名",
            (false, PanelPathItemKind.Folder) => "复制完整路径和文件夹名",
            _ => "复制完整路径和文件(夹)名",
        };
        var quotedFullPath = (isPaste, itemKind) switch
        {
            (true, PanelPathItemKind.File) => "粘贴带引号的完整路径和文件名",
            (true, PanelPathItemKind.Folder) => "粘贴带引号的完整路径和文件夹名",
            (true, _) => "粘贴带引号的完整路径和文件(夹)名",
            (false, PanelPathItemKind.File) => "复制带引号的完整路径和文件名",
            (false, PanelPathItemKind.Folder) => "复制带引号的完整路径和文件夹名",
            _ => "复制带引号的完整路径和文件(夹)名",
        };
        var itemName = (isPaste, itemKind) switch
        {
            (true, PanelPathItemKind.File) => "粘贴文件名",
            (true, PanelPathItemKind.Folder) => "粘贴文件夹名",
            (true, _) => "粘贴文件(夹)名",
            (false, PanelPathItemKind.File) => "复制文件名",
            (false, PanelPathItemKind.Folder) => "复制文件夹名",
            _ => "复制文件(夹)名",
        };
        var group = isPaste
            ? fullPath
            : itemKind switch
            {
                PanelPathItemKind.File => "复制文件文本",
                PanelPathItemKind.Folder => "复制文件夹文本",
                _ => "复制文件(夹)文本",
            };

        return new PanelPathTextMenuLabels(
            group,
            fullPath,
            quotedFullPath,
            isPaste ? "粘贴父路径" : "复制父路径",
            isPaste ? "粘贴带引号的父路径" : "复制带引号的父路径",
            itemName,
            isPaste ? "粘贴去除扩展名的文件名" : "复制去除扩展名的文件名",
            isPaste ? "粘贴父文件夹名" : "复制父文件夹名");
    }
}

internal static class PanelPathTextFormatter
{
    internal static string Format(
        IEnumerable<string> paths,
        PanelPathTextFormat format) =>
        string.Join(
            Environment.NewLine,
            paths.Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => FormatSingle(path, format))
                .Where(value => !string.IsNullOrWhiteSpace(value)));

    internal static string FormatSingle(string path, PanelPathTextFormat format)
    {
        var fullPath = path.Trim();
        var pathWithoutEndingSeparator = Path.TrimEndingDirectorySeparator(fullPath);
        var parentPath = GetParentPath(pathWithoutEndingSeparator);

        return format switch
        {
            PanelPathTextFormat.FullPath => fullPath,
            PanelPathTextFormat.QuotedFullPath => Quote(fullPath),
            PanelPathTextFormat.ParentPath => parentPath,
            PanelPathTextFormat.QuotedParentPath => Quote(parentPath),
            PanelPathTextFormat.ItemName => Path.GetFileName(pathWithoutEndingSeparator),
            PanelPathTextFormat.FileNameWithoutExtension =>
                Path.GetFileNameWithoutExtension(pathWithoutEndingSeparator),
            PanelPathTextFormat.ParentFolderName => GetFolderName(parentPath),
            _ => fullPath,
        };
    }

    private static string GetParentPath(string path)
    {
        try
        {
            return Path.GetDirectoryName(path) ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static string GetFolderName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        }
        catch
        {
            return "";
        }
    }

    private static string Quote(string value) =>
        string.IsNullOrWhiteSpace(value) ? "" : $"\"{value}\"";
}
