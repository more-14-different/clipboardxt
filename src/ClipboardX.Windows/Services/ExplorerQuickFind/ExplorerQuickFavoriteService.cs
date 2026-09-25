using System.IO;

namespace ClipboardManager.Services;

/// <summary>把文件管理器选区按现有 Ctrl+D 语义写入各路径面板共享的收藏元数据。</summary>
internal static class ExplorerQuickFavoriteService
{
    internal const string SourceTag = "star";

    internal sealed record ItemResult(
        string Path,
        bool WasFavorite,
        bool IsFavorite,
        string? Error = null);

    internal sealed record StoreResult(
        IReadOnlyList<ItemResult> Items,
        bool Changed);

    internal static StoreResult AddToQuickFind(
        ExplorerQuickFindDataStore store,
        IEnumerable<string> paths)
    {
        var selections = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => new ExplorerQuickFindFavoriteSelection(path, Directory.Exists(path)))
            .Where(item => item.IsDirectory || File.Exists(item.Path))
            .DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (selections.Length == 0) return new StoreResult([], false);

        var before = store.Snapshot();
        var changed = false;
        string? error = null;

        try
        {
            // 来源标签适用于文件和文件夹；MutateTags 同时保证所有项目为收藏。
            changed = store.MutateTags(
                selections.Select(item => item.Path),
                TagMutationKind.Append,
                [SourceTag],
                MetadataTagOrigins.ClipboardX);

            // 保持 Quick Find 中批量 Ctrl+D 的既有行为：多个文件按父目录名追加标签。
            foreach (var mutation in ExplorerQuickFindFavoriteTagPlanner.Build(
                         selections,
                         isAddingFavorites: true))
            {
                changed |= store.MutateTags(
                    mutation.Paths,
                    TagMutationKind.Append,
                    [mutation.Tag],
                    MetadataTagOrigins.Generated);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            ClipboardDiagnosticsLog.Write($"explorer quick favorite metadata failed: {ex}");
        }

        var after = store.Snapshot();
        return new StoreResult(
            selections.Select(item => new ItemResult(
                item.Path,
                before.IsFavorite(item.Path),
                after.IsFavorite(item.Path),
                error)).ToArray(),
            changed);
    }
}
