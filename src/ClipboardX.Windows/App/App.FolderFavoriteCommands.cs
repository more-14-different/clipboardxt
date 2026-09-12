namespace ClipboardManager;

public partial class App
{
    private FolderFavoriteCommandServer? _folderFavoriteCommandServer;
    private FolderUseCommandServer? _folderUseCommandServer;
    private ClipboardItemTagCommandServer? _clipboardItemTagCommandServer;
    private bool _folderFavoriteCommandOnly;

    private void ShutdownFolderFavoriteCommand(int exitCode)
    {
        _folderFavoriteCommandOnly = true;
        Shutdown(exitCode);
    }

    private void StartFolderFavoriteCommandServer()
    {
        _folderFavoriteCommandServer = new FolderFavoriteCommandServer(path =>
            Dispatcher.Invoke(() =>
            {
                FolderFavoriteCommand.TryAdd(_settings, path, out var response);
                return response;
            }));
    }

    private void StartFolderUseCommandServer()
    {
        _folderUseCommandServer = new FolderUseCommandServer(request =>
            Dispatcher.Invoke(() =>
            {
                if (!FolderUseCommand.TryRecord(_settings, request, out var response))
                    return response;
                _popup?.AnnotateExternalFolderUse(request.Path, request.Source);
                return response;
            }));
    }

    private void StartClipboardItemTagCommandServer()
    {
        _clipboardItemTagCommandServer = new ClipboardItemTagCommandServer(request =>
            Dispatcher.Invoke(() => ClipboardItemTagCommand.Handle(_popup, request)));
    }
}
