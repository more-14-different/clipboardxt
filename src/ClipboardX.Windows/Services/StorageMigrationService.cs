using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ClipboardManager;

/// <summary>Copy-first storage migration. Source roots are never moved or deleted.</summary>
internal static class StorageMigrationService
{
    internal sealed record MigrationResult(
        AppPaths.StorageLocations Previous,
        AppPaths.StorageLocations Current,
        bool ConfigChanged,
        bool DataChanged);

    public static MigrationResult MigrateAndCommit(string configRoot, string dataRoot)
    {
        var previous = AppPaths.Current;
        var requested = AppPaths.NormalizeAndValidate(configRoot, dataRoot);
        var configChanged = !PathsEqual(previous.ConfigRoot, requested.ConfigRoot);
        var dataChanged = !PathsEqual(previous.DataRoot, requested.DataRoot);
        if (!configChanged && !dataChanged)
            return new MigrationResult(previous, previous, false, false);

        RejectReparsePointTarget(requested.ConfigRoot);
        RejectReparsePointTarget(requested.DataRoot);
        if (configChanged)
        {
            RejectRootOverlap(requested.ConfigRoot, previous.ConfigRoot);
            RejectRootOverlap(requested.ConfigRoot, previous.DataRoot);
        }
        if (dataChanged)
        {
            RejectRootOverlap(requested.DataRoot, previous.ConfigRoot);
            RejectRootOverlap(requested.DataRoot, previous.DataRoot);
        }

        if (configChanged)
            CopyRootTransactional(previous.ConfigRoot, requested.ConfigRoot, sqliteRelativePath: null);
        if (dataChanged)
            CopyRootTransactional(
                previous.DataRoot,
                requested.DataRoot,
                Path.Combine("panels", "clipboard", "history.db"));

        // This is the only authority switch and the final throwing operation.
        AppPaths.CommitStorageLocations(requested);
        TryWriteMigrationReceipt(requested.DataRoot, previous, requested);
        return new MigrationResult(previous, requested, configChanged, dataChanged);
    }

    public static void RollBackLocations(AppPaths.StorageLocations previous) =>
        AppPaths.CommitStorageLocations(previous);

    internal static void CopySqliteDatabaseIfMissing(string source, string destination)
    {
        if (!File.Exists(source) || File.Exists(destination)) return;
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        CopySqliteDatabase(source, destination);
    }

    internal static void CopyRootForInstall(string sourceRoot, string targetRoot, bool isDataRoot) =>
        CopyRootTransactional(
            sourceRoot,
            targetRoot,
            isDataRoot ? Path.Combine("panels", "clipboard", "history.db") : null);

    private static void CopyRootTransactional(string sourceRoot, string targetRoot, string? sqliteRelativePath)
    {
        var source = Path.GetFullPath(sourceRoot);
        var target = Path.GetFullPath(targetRoot);
        if (PathsEqual(source, target)) return;
        if (!Directory.Exists(source))
        {
            Directory.CreateDirectory(target);
            return;
        }

        var parent = Path.GetDirectoryName(target)
                     ?? throw new IOException($"目标目录没有父目录：{target}");
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, $".{Path.GetFileName(target)}.clipboardx-staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);

        try
        {
            foreach (var sourceFile in EnumerateFilesWithoutFollowingLinks(source))
            {
                var relative = Path.GetRelativePath(source, sourceFile);
                if (sqliteRelativePath != null && IsSqliteFamily(relative, sqliteRelativePath))
                    continue;
                CopyFile(sourceFile, Path.Combine(stage, relative));
            }

            if (sqliteRelativePath != null)
            {
                var sourceDatabase = Path.Combine(source, sqliteRelativePath);
                if (File.Exists(sourceDatabase))
                    CopySqliteDatabase(sourceDatabase, Path.Combine(stage, sqliteRelativePath));
            }

            VerifyNoConflicts(stage, target);
            MergeStage(stage, target);
        }
        finally
        {
            TryDeleteOwnedStage(stage, parent);
        }
    }

    private static IEnumerable<string> EnumerateFilesWithoutFollowingLinks(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var file in Directory.EnumerateFiles(directory))
                yield return file;
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) == 0)
                    pending.Push(child);
            }
        }
    }

    private static bool IsSqliteFamily(string relative, string databaseRelative)
    {
        if (string.Equals(relative, databaseRelative, StringComparison.OrdinalIgnoreCase)) return true;
        return relative.StartsWith(databaseRelative + "-", StringComparison.OrdinalIgnoreCase);
    }

    private static void CopyFile(string source, string destination)
    {
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
        output.Flush(flushToDisk: true);
    }

    private static void CopySqliteDatabase(string source, string destination)
    {
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var sourceString = new SqliteConnectionStringBuilder
        {
            DataSource = source,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
        }.ToString();
        var destinationString = new SqliteConnectionStringBuilder
        {
            DataSource = destination,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
        }.ToString();
        using var sourceConnection = new SqliteConnection(sourceString);
        using var destinationConnection = new SqliteConnection(destinationString);
        sourceConnection.Open();
        destinationConnection.Open();
        sourceConnection.BackupDatabase(destinationConnection);
        using var command = destinationConnection.CreateCommand();
        command.CommandText = "PRAGMA quick_check;";
        var result = Convert.ToString(command.ExecuteScalar());
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"迁移后的数据库校验失败：{result}");
    }

    private static void VerifyNoConflicts(string stage, string target)
    {
        if (!Directory.Exists(target)) return;
        foreach (var stagedFile in EnumerateFilesWithoutFollowingLinks(stage))
        {
            var relative = Path.GetRelativePath(stage, stagedFile);
            var existing = Path.Combine(target, relative);
            if (!File.Exists(existing)) continue;
            if (!FilesEqual(stagedFile, existing))
                throw new IOException($"目标位置已有不同内容，未切换存储位置：{existing}");
        }
    }

    private static bool FilesEqual(string left, string right)
    {
        var leftInfo = new FileInfo(left);
        var rightInfo = new FileInfo(right);
        if (leftInfo.Length != rightInfo.Length) return false;
        using var leftStream = File.OpenRead(left);
        using var rightStream = File.OpenRead(right);
        return SHA256.HashData(leftStream).AsSpan().SequenceEqual(SHA256.HashData(rightStream));
    }

    private static void MergeStage(string stage, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var directory in EnumerateDirectoriesWithoutFollowingLinks(stage))
        {
            var relative = Path.GetRelativePath(stage, directory);
            Directory.CreateDirectory(Path.Combine(target, relative));
        }
        foreach (var stagedFile in EnumerateFilesWithoutFollowingLinks(stage))
        {
            var relative = Path.GetRelativePath(stage, stagedFile);
            var destination = Path.Combine(target, relative);
            if (File.Exists(destination)) continue; // preflight proved it is identical
            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.Move(stagedFile, destination);
        }
    }

    private static IEnumerable<string> EnumerateDirectoriesWithoutFollowingLinks(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                yield return child;
                pending.Push(child);
            }
        }
    }

    private static void TryWriteMigrationReceipt(
        string dataRoot,
        AppPaths.StorageLocations previous,
        AppPaths.StorageLocations current)
    {
        try
        {
            var receipt = JsonSerializer.Serialize(new
            {
                migratedAt = DateTimeOffset.Now,
                previousConfigRoot = previous.ConfigRoot,
                previousDataRoot = previous.DataRoot,
                configRoot = current.ConfigRoot,
                dataRoot = current.DataRoot,
                sourceRetained = true,
            }, new JsonSerializerOptions { WriteIndented = true });
            AtomicFile.WriteAllText(Path.Combine(dataRoot, "migration.json"), receipt, keepBackup: false);
        }
        catch { /* the receipt is informational and must not invalidate a completed cutover */ }
    }

    private static void TryDeleteOwnedStage(string stage, string expectedParent)
    {
        try
        {
            var fullStage = Path.GetFullPath(stage);
            var fullParent = Path.GetFullPath(expectedParent).TrimEnd(Path.DirectorySeparatorChar)
                             + Path.DirectorySeparatorChar;
            if (!fullStage.StartsWith(fullParent, StringComparison.OrdinalIgnoreCase)
                || !Path.GetFileName(fullStage).Contains(".clipboardx-staging-", StringComparison.Ordinal))
                return;
            if (Directory.Exists(fullStage)) Directory.Delete(fullStage, recursive: true);
        }
        catch { /* stage cleanup is best effort; user data is never in this directory */ }
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static void RejectReparsePointTarget(string path)
    {
        if (Directory.Exists(path)
            && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"存储目标不能是符号链接或目录联接：{path}");
    }

    private static void RejectRootOverlap(string target, string source)
    {
        var normalizedTarget = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedSource = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(normalizedTarget, normalizedSource, StringComparison.OrdinalIgnoreCase)
            || normalizedTarget.StartsWith(normalizedSource + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || normalizedSource.StartsWith(normalizedTarget + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("新旧配置/数据目录不能互相包含。请选择独立的目标目录。");
    }
}
