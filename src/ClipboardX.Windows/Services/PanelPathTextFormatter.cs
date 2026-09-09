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
