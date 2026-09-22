using System.IO;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class App
{
    private void AddExplorerQuickFavorites(IReadOnlyList<string> capturedPaths)
    {
        var paths = ShellFileTransferService.NormalizeSources(capturedPaths);
        if (paths.Count == 0) return;

        _settings.AddFolderFavorites(
            paths.Where(Directory.Exists),
            ExplorerQuickFavoriteService.SourceTag);

#if CLIPX_FILEJUMP
        if (_explorerQuickFind != null)
            _explorerQuickFind.AddQuickFavorites(paths);
        else
            ExplorerQuickFavoriteService.AddToQuickFind(new ExplorerQuickFindDataStore(), paths);
#endif
    }
}
