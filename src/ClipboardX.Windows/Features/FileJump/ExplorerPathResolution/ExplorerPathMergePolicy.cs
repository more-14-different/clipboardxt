using System.IO;

namespace ClipboardManager;

/// <summary>Combines Shell COM and visible Explorer UI paths without performing either read.</summary>
internal static class ExplorerPathMergePolicy
{
    public static string? Merge(string? comPath, string? uiPath)
    {
        if (string.IsNullOrEmpty(comPath))
            return string.IsNullOrEmpty(uiPath) ? null : uiPath;
        if (string.IsNullOrEmpty(uiPath)) return comPath;

        string normalizedCom;
        string normalizedUi;
        try
        {
            normalizedCom = Path.GetFullPath(comPath.Trim().TrimEnd('\\', '/'));
            normalizedUi = Path.GetFullPath(uiPath.Trim().TrimEnd('\\', '/'));
        }
        catch
        {
            return uiPath;
        }

        if (string.Equals(normalizedCom, normalizedUi, StringComparison.OrdinalIgnoreCase))
            return comPath;

        if (normalizedUi.StartsWith(normalizedCom + "\\", StringComparison.OrdinalIgnoreCase))
            return uiPath;
        if (normalizedCom.StartsWith(normalizedUi + "\\", StringComparison.OrdinalIgnoreCase))
            return comPath;

        if (IsDriveLetterRootOnly(normalizedCom) && !IsDriveLetterRootOnly(normalizedUi))
            return uiPath;
        if (IsDriveLetterRootOnly(normalizedUi) && !IsDriveLetterRootOnly(normalizedCom))
            return comPath;

        return uiPath;
    }

    private static bool IsDriveLetterRootOnly(string normalizedFullPath)
    {
        try
        {
            var root = Path.GetPathRoot(normalizedFullPath);
            if (string.IsNullOrEmpty(root)) return false;
            return string.Equals(
                normalizedFullPath.TrimEnd('\\', '/'),
                root.TrimEnd('\\', '/'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
