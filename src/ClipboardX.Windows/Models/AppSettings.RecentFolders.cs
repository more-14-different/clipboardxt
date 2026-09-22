using System.IO;
using System.Text.Json;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class AppSettings
{
    /// <summary>
    /// 将目录加入所有文件夹选择面板共享的收藏，并记录产生收藏的动作来源。
    /// 与面板 Ctrl+D 一样只改变收藏元数据，不把目录伪装成一次已使用记录。
    /// </summary>
    internal bool AddFolderFavorites(
        IEnumerable<string> folders,
        string sourceTag,
        bool save = true)
    {
        FolderFavorites ??= [];
        RecentFolderSources ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var folder in folders)
        {
            if (!TryNormalizePath(folder, out var normalized) || !Directory.Exists(normalized))
                continue;

            if (!FolderFavorites.Any(entry => PathsEqual(entry.Path, normalized)))
            {
                FolderFavorites.Add(new FolderFavoriteEntry
                {
                    Phrase = GuessFavoritePhrase(normalized),
                    Path = normalized,
                });
                changed = true;
            }

            var mergedSource = SourceTagList.Merge(GetRecentFolderSource(normalized), sourceTag);
            if (!string.Equals(mergedSource, GetRecentFolderSource(normalized), StringComparison.Ordinal))
            {
                RemoveEquivalentKeys(RecentFolderSources, normalized);
                RecentFolderSources[normalized] = mergedSource;
                changed = true;
            }
        }

        if (changed && save)
            Save();
        return changed;
    }

    /// <summary>
    /// 记录一次明确的路径使用（打开、导航、确认或粘贴路径）。
    /// 常用路径是 MRU 历史：首次使用即加入，再次使用移到列表头部。
    /// 调用方已经完成导航校验，或正在执行无需目录存在的纯文本粘贴；此处不得同步访问文件系统。
    /// </summary>
    public void RecordRecentFolderUse(string folder, string? source = null)
    {
        RecordRecentFolderUse(folder, source, save: true);
        FolderHistoryBridge.AddToZoxide(folder, source);
    }

    internal void RecordRecentFolderUse(string folder, string? source, bool save)
    {
        PushRecentFileDialogFolderCore(
            folder,
            requireExistingDirectory: false,
            incrementUseCount: true,
            ensureFavorite: false,
            source,
            save);
    }

    /// <summary>
    /// 记录一次项目目录使用，并在尚未收藏时用目录名作为关键词加入收藏。
    /// codext / agy 启动的目录通常是项目根目录，因此使用这一更强的语义。
    /// </summary>
    public void RecordProjectFolderUse(string folder, string? source = null)
    {
        RecordProjectFolderUse(folder, source, save: true);
        FolderHistoryBridge.AddToZoxide(folder, source);
    }

    internal void RecordProjectFolderUse(string folder, string? source, bool save)
    {
        PushRecentFileDialogFolderCore(
            folder,
            requireExistingDirectory: false,
            incrementUseCount: true,
            ensureFavorite: true,
            source,
            save);
    }

    /// <summary>
    /// Applies path metadata after Shell reports the completed top-level items.
    /// Copies count as use of the source. Moves preserve the logical item's
    /// favorite phrase and usage metadata at its actual new path.
    /// </summary>
    internal void ApplyFolderTransferResult(
        ShellFileTransferOperation operation,
        ShellFileTransferResult result,
        bool save = true)
    {
        var decisions = ShellFileTransferMetadataPlan.Build(operation, result);
        if (decisions.Count == 0) return;

        foreach (var decision in decisions)
        {
            if (string.IsNullOrWhiteSpace(decision.MovedDestinationPath))
            {
                if (TryNormalizePath(decision.SourcePath, out var sourcePath))
                    PushToRecentFileDialogFolders(
                        sourcePath,
                        incrementUseCount: true,
                        ensureFavorite: false,
                        source: null,
                        save: false);
                continue;
            }

            MoveFolderMetadata(decision.SourcePath, decision.MovedDestinationPath);
        }

        if (save)
            Save();
    }

    /// <summary>兼容旧调用名称；确认目录现在与其他明确路径使用遵循同一套 MRU 逻辑。</summary>
    public void RecordFolderConfirmation(string folder) => RecordRecentFolderUse(folder);

    /// <summary>直接将路径写入常用列表（跳过阈值检查），供手动添加或迁移等场景使用。</summary>
    public void PushRecentFileDialogFolder(string folder)
    {
        PushRecentFileDialogFolderCore(
            folder,
            requireExistingDirectory: true,
            incrementUseCount: false,
            ensureFavorite: false,
            source: null,
            save: true);
    }

    private void PushRecentFileDialogFolderCore(
        string folder,
        bool requireExistingDirectory,
        bool incrementUseCount,
        bool ensureFavorite,
        string? source,
        bool save)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        string normalized;
        try
        {
            normalized = Path.GetFullPath(folder.Trim());
        }
        catch
        {
            return;
        }

        if (requireExistingDirectory)
        {
            try
            {
                if (!Directory.Exists(normalized)) return;
            }
            catch
            {
                return;
            }
        }

        if (IsApplicationInstallDirectory(normalized)) return;

        PushToRecentFileDialogFolders(normalized, incrementUseCount, ensureFavorite, source, save);
    }

    private void PushToRecentFileDialogFolders(
        string normalized,
        bool incrementUseCount,
        bool ensureFavorite,
        string? source,
        bool save = true)
    {
        RecentFileDialogFolders ??= new List<string>();
        RecentFileDialogFolders.RemoveAll(p =>
        {
            if (string.IsNullOrWhiteSpace(p)) return true;
            try
            {
                return string.Equals(Path.GetFullPath(p.Trim()), normalized, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        });
        RecentFileDialogFolders.Insert(0, normalized);
        FolderConfirmCounts ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var currentCount = GetRecentFolderUseCount(normalized);
        RemoveEquivalentKeys(FolderConfirmCounts, normalized);
        FolderConfirmCounts[normalized] = incrementUseCount
            ? currentCount == int.MaxValue ? int.MaxValue : currentCount + 1
            : Math.Max(1, currentCount);

        source = source?.Trim();
        RecentFolderSources ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(source))
        {
            var mergedSource = SourceTagList.Merge(GetRecentFolderSource(normalized), source);
            RemoveEquivalentKeys(RecentFolderSources, normalized);
            RecentFolderSources[normalized] = mergedSource;
        }

        var maxCount = Math.Clamp(RecentFolderMaxCount, 1, 50);
        while (RecentFileDialogFolders.Count > maxCount)
            RecentFileDialogFolders.RemoveAt(RecentFileDialogFolders.Count - 1);

        PruneRecentFolderMetadata();

        if (ensureFavorite && !FolderFavorites.Any(f => PathsEqual(f.Path, normalized)))
        {
            FolderFavorites.Add(new FolderFavoriteEntry
            {
                Phrase = GuessFavoritePhrase(normalized),
                Path = normalized,
            });
        }

        LastFileDialogFolder = RecentFileDialogFolders.Count > 0 ? RecentFileDialogFolders[0] : "";
        if (save)
            Save();
    }

    private void MoveFolderMetadata(string source, string destination)
    {
        if (!TryNormalizePath(source, out var normalizedSource)
            || !TryNormalizePath(destination, out var normalizedDestination))
            return;
        if (PathsEqual(normalizedSource, normalizedDestination))
        {
            PushToRecentFileDialogFolders(
                normalizedSource,
                incrementUseCount: true,
                ensureFavorite: false,
                source: null,
                save: false);
            return;
        }

        var previousCount = GetRecentFolderUseCount(normalizedSource);
        var previousSource = GetRecentFolderSource(normalizedSource);
        FolderFavorites ??= [];
        var favorite = FolderFavorites.FirstOrDefault(entry => PathsEqual(entry.Path, normalizedSource));

        RecentFileDialogFolders ??= [];
        RecentFileDialogFolders.RemoveAll(path => PathsEqual(path, normalizedSource));
        RemoveEquivalentKeys(FolderConfirmCounts, normalizedSource);
        RemoveEquivalentKeys(RecentFolderSources, normalizedSource);
        RemoveEquivalentKeys(RecentFolderSources, normalizedDestination);
        FolderFavorites.RemoveAll(entry => PathsEqual(entry.Path, normalizedSource));

        PushToRecentFileDialogFolders(
            normalizedDestination,
            incrementUseCount: false,
            ensureFavorite: false,
            source: previousSource,
            save: false);
        FolderConfirmCounts[normalizedDestination] = previousCount == int.MaxValue
            ? int.MaxValue
            : Math.Max(1, previousCount + 1);

        if (favorite != null && !FolderFavorites.Any(entry => PathsEqual(entry.Path, normalizedDestination)))
        {
            FolderFavorites.Add(new FolderFavoriteEntry
            {
                Phrase = favorite.Phrase,
                Path = normalizedDestination,
            });
        }
    }

    private static bool TryNormalizePath(string? path, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            normalized = Path.GetFullPath(path.Trim());
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>设置中的数量上限变小时，立即裁剪最久未使用的常用路径。</summary>
    public void ApplyRecentFolderLimit()
    {
        RecentFolderMaxCount = Math.Clamp(RecentFolderMaxCount, 1, 50);
        RecentFileDialogFolders ??= new List<string>();
        while (RecentFileDialogFolders.Count > RecentFolderMaxCount)
            RecentFileDialogFolders.RemoveAt(RecentFileDialogFolders.Count - 1);
        PruneRecentFolderMetadata();
        LastFileDialogFolder = RecentFileDialogFolders.Count > 0 ? RecentFileDialogFolders[0] : "";
    }

    public int GetRecentFolderUseCount(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || FolderConfirmCounts == null) return 0;
        foreach (var entry in FolderConfirmCounts)
        {
            if (PathsEqual(entry.Key, folder))
                return Math.Max(0, entry.Value);
        }
        return 0;
    }

    public string GetRecentFolderSource(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || RecentFolderSources == null) return "";
        foreach (var entry in RecentFolderSources)
        {
            if (PathsEqual(entry.Key, folder))
                return entry.Value?.Trim() ?? "";
        }
        return "";
    }

    private static bool IsApplicationInstallDirectory(string path)
    {
        try
        {
            var programDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "ClipboardX");
            var programDirFull = Path.GetFullPath(programDir);
            var pathFull = Path.GetFullPath(path);
            return string.Equals(pathFull, programDirFull, StringComparison.OrdinalIgnoreCase) ||
                   pathFull.StartsWith(programDirFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>从常用路径列表中移除指定路径并保存。</summary>
    public void RemoveRecentFileDialogFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        string normalized;
        try
        {
            normalized = Path.GetFullPath(folder.Trim());
        }
        catch
        {
            return;
        }

        RecentFileDialogFolders ??= new List<string>();
        RecentFileDialogFolders.RemoveAll(p =>
        {
            if (string.IsNullOrWhiteSpace(p)) return true;
            try
            {
                return string.Equals(Path.GetFullPath(p.Trim()), normalized, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        });

        RemoveEquivalentKeys(FolderConfirmCounts, normalized);
        if (!FolderFavorites.Any(favorite => PathsEqual(favorite.Path, normalized)))
            RemoveEquivalentKeys(RecentFolderSources, normalized);

        LastFileDialogFolder = RecentFileDialogFolders.Count > 0 ? RecentFileDialogFolders[0] : "";
        Save();
    }

    private void PruneRecentFolderMetadata()
    {
        FolderConfirmCounts ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        RecentFolderSources ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var keep = RecentFileDialogFolders
            .Concat(FolderFavorites.Select(favorite => favorite.Path))
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToArray();

        foreach (var key in FolderConfirmCounts.Keys.ToArray())
        {
            if (!keep.Any(path => PathsEqual(path, key)))
                FolderConfirmCounts.Remove(key);
        }
        foreach (var key in RecentFolderSources.Keys.ToArray())
        {
            if (!keep.Any(path => PathsEqual(path, key)))
                RecentFolderSources.Remove(key);
        }
    }

    private static void RemoveEquivalentKeys<T>(Dictionary<string, T>? values, string path)
    {
        if (values == null) return;
        foreach (var key in values.Keys.Where(key => PathsEqual(key, path)).ToArray())
            values.Remove(key);
    }

    private static string GuessFavoritePhrase(string path)
    {
        try
        {
            var phrase = Path.GetFileName(path.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar));
            return string.IsNullOrWhiteSpace(phrase) ? path : phrase;
        }
        catch
        {
            return "收藏";
        }
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try
        {
            return string.Equals(
                Path.GetFullPath(left.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(right.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}

