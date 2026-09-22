using System.IO;
using ClipboardManager.Services;
using WinForms = System.Windows.Forms;

namespace ClipboardManager;

public partial class App
{
    private enum QuickFavoriteStatus
    {
        Added,
        AlreadyFavorite,
        Failed,
    }

    private sealed record QuickFavoriteTarget(string Path, bool? IsDirectory);
    private sealed record QuickFavoriteResult(
        string Path,
        bool? IsDirectory,
        QuickFavoriteStatus Status,
        string? Error = null);

    private void AddExplorerQuickFavorites(IReadOnlyList<string> capturedPaths)
    {
        var targets = NormalizeQuickFavoriteTargets(capturedPaths);
        if (targets.Count == 0) return;

        var validPaths = targets
            .Where(target => target.IsDirectory.HasValue)
            .Select(target => target.Path)
            .ToArray();
        var folders = targets.Where(target => target.IsDirectory == true).ToArray();
        var folderWasFavorite = folders.ToDictionary(
            target => target.Path,
            target => IsFolderFavorite(target.Path),
            StringComparer.OrdinalIgnoreCase);

        string? folderError = null;
        try
        {
            _settings.AddFolderFavorites(
                folders.Select(target => target.Path),
                ExplorerQuickFavoriteService.SourceTag);
        }
        catch (Exception ex)
        {
            folderError = ex.Message;
            ClipboardDiagnosticsLog.Write($"explorer quick favorite folder metadata failed: {ex}");
        }

#if CLIPX_FILEJUMP
        var quickFindResult = _explorerQuickFind != null
            ? _explorerQuickFind.AddQuickFavorites(validPaths)
            : ExplorerQuickFavoriteService.AddToQuickFind(new ExplorerQuickFindDataStore(), validPaths);
#else
        var quickFindResult = new ExplorerQuickFavoriteService.StoreResult([], false);
#endif
        var quickFindByPath = quickFindResult.Items.ToDictionary(
            item => item.Path,
            StringComparer.OrdinalIgnoreCase);

        var results = new List<QuickFavoriteResult>(targets.Count);
        foreach (var target in targets)
        {
            if (!target.IsDirectory.HasValue
                || !quickFindByPath.TryGetValue(target.Path, out var quickFind))
            {
                results.Add(new QuickFavoriteResult(
                    target.Path,
                    target.IsDirectory,
                    QuickFavoriteStatus.Failed,
                    UiLanguage.IsEnglish ? "The item no longer exists." : "项目已不存在"));
                continue;
            }

            var folderWas = target.IsDirectory == true && folderWasFavorite[target.Path];
            var folderIs = target.IsDirectory != true || IsFolderFavorite(target.Path);
            var wasFullyFavorite = quickFind.WasFavorite && (target.IsDirectory != true || folderWas);
            var isFullyFavorite = quickFind.IsFavorite && folderIs;
            var status = !isFullyFavorite
                ? QuickFavoriteStatus.Failed
                : wasFullyFavorite
                    ? QuickFavoriteStatus.AlreadyFavorite
                    : QuickFavoriteStatus.Added;
            results.Add(new QuickFavoriteResult(
                target.Path,
                target.IsDirectory,
                status,
                quickFind.Error ?? (folderIs ? null : folderError)));
        }

        ShowQuickFavoriteResult(results);
    }

    private bool IsFolderFavorite(string path) =>
        _settings.FolderFavorites.Any(favorite => PathsEqual(favorite.Path, path));

    private static List<QuickFavoriteTarget> NormalizeQuickFavoriteTargets(
        IEnumerable<string> capturedPaths)
    {
        var results = new List<QuickFavoriteTarget>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in capturedPaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string path;
            try
            {
                path = Path.GetFullPath(raw.Trim().Trim('"'));
            }
            catch
            {
                path = raw.Trim();
            }
            if (!seen.Add(path)) continue;

            bool? isDirectory = Directory.Exists(path)
                ? true
                : File.Exists(path)
                    ? false
                    : null;
            results.Add(new QuickFavoriteTarget(path, isDirectory));
        }
        return results;
    }

    private void ShowQuickFavoriteResult(IReadOnlyList<QuickFavoriteResult> results)
    {
        var added = results.Count(result => result.Status == QuickFavoriteStatus.Added);
        var existing = results.Count(result => result.Status == QuickFavoriteStatus.AlreadyFavorite);
        var failed = results.Count(result => result.Status == QuickFavoriteStatus.Failed);
        var title = UiLanguage.IsEnglish
            ? $"Quick Favorite: {added + existing}/{results.Count} starred"
            : $"快捷收藏：{added + existing}/{results.Count} 项已加星";
        var summary = UiLanguage.IsEnglish
            ? $"Added {added}; already starred {existing}; failed {failed}"
            : $"新增 {added}；原已收藏 {existing}；失败 {failed}";

        const int maxMessageLength = 240;
        var lines = new List<string> { summary };
        var shown = 0;
        foreach (var result in results)
        {
            var type = result.IsDirectory switch
            {
                true => UiLanguage.IsEnglish ? "Folder" : "文件夹",
                false => UiLanguage.IsEnglish ? "File" : "文件",
                _ => UiLanguage.IsEnglish ? "Item" : "项目",
            };
            var status = result.Status switch
            {
                QuickFavoriteStatus.Added => UiLanguage.IsEnglish ? "starred" : "加星成功",
                QuickFavoriteStatus.AlreadyFavorite => UiLanguage.IsEnglish ? "already starred" : "原已收藏",
                _ => UiLanguage.IsEnglish ? "failed" : "加星失败",
            };
            var line = $"{StatusMark(result.Status)} {type} {status}: {CompactPath(result.Path, 72)}";
            if (string.Join(Environment.NewLine, lines.Append(line)).Length > maxMessageLength)
                break;
            lines.Add(line);
            shown++;
        }
        if (shown < results.Count)
        {
            lines.Add(UiLanguage.IsEnglish
                ? $"… {results.Count - shown} more item(s); see diagnostic log for details."
                : $"…另有 {results.Count - shown} 项，完整结果见诊断日志。");
        }

        foreach (var result in results)
        {
            ClipboardDiagnosticsLog.Write(
                $"explorer quick favorite result status={result.Status} type={(result.IsDirectory == true ? "folder" : result.IsDirectory == false ? "file" : "missing")} path=\"{result.Path}\" error=\"{result.Error ?? ""}\"");
        }

        _trayIcon?.ShowBalloonTip(
            4500,
            title,
            string.Join(Environment.NewLine, lines),
            failed > 0 ? WinForms.ToolTipIcon.Warning : WinForms.ToolTipIcon.Info);
    }

    private static string StatusMark(QuickFavoriteStatus status) => status switch
    {
        QuickFavoriteStatus.Added => "✓",
        QuickFavoriteStatus.AlreadyFavorite => "=",
        _ => "✗",
    };

    private static string CompactPath(string path, int maxLength)
    {
        if (path.Length <= maxLength) return path;
        var tailLength = Math.Min(32, maxLength / 2);
        var headLength = maxLength - tailLength - 1;
        return path[..headLength] + "…" + path[^tailLength..];
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(left.Trim())),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(right.Trim())),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
