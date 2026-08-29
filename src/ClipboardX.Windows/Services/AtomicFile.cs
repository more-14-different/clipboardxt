using System.IO;
using System.Text;

namespace ClipboardManager;

/// <summary>Writes small persistent files without exposing a partially-written destination.</summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string content, bool keepBackup = true)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
                        ?? throw new InvalidOperationException("The destination has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporary = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       temporary,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       4096,
                       FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(content);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(fullPath))
            {
                var backup = keepBackup ? fullPath + ".bak" : null;
                try
                {
                    File.Replace(temporary, fullPath, backup, ignoreMetadataErrors: true);
                    temporary = "";
                    return;
                }
                catch (PlatformNotSupportedException) { }
                catch (IOException) { }

                if (keepBackup)
                    File.Copy(fullPath, fullPath + ".bak", overwrite: true);
            }

            File.Move(temporary, fullPath, overwrite: true);
            temporary = "";
        }
        finally
        {
            if (!string.IsNullOrEmpty(temporary))
            {
                try { File.Delete(temporary); } catch { /* best effort */ }
            }
        }
    }
}
