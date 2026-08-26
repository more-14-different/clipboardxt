using System.IO;

namespace ClipboardManager;

internal interface IShellItemArrayPathSource
{
    int Count { get; }

    string? GetFileSystemPath(int index);
}

internal static class ShellItemArrayPathReader
{
    internal static IReadOnlyList<string> Read(IShellItemArrayPathSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < source.Count; index++)
        {
            try
            {
                var raw = source.GetFileSystemPath(index);
                if (string.IsNullOrWhiteSpace(raw)) continue;

                var fullPath = Path.GetFullPath(raw.Trim());
                if ((File.Exists(fullPath) || Directory.Exists(fullPath)) && seen.Add(fullPath))
                    paths.Add(fullPath);
            }
            catch
            {
                // Virtual Shell items and items that disappear during capture are not file sources.
            }
        }

        return paths;
    }
}
