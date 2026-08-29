namespace ClipboardManager;

public partial class App
{
    private ClipboardXExternalTextSinkServer? _clipboardXExternalTextSinkServer;

    private void StartClipboardXExternalTextSinkServer()
    {
        _clipboardXExternalTextSinkServer ??= new ClipboardXExternalTextSinkServer(
            () => Dispatcher.Invoke(() => _popup?.TryBeginExternalLauncherTextOverlay()),
            (target, text) => Dispatcher.Invoke(
                () => _popup?.TryInsertExternalLauncherText(target, text) == true),
            target => Dispatcher.Invoke(
                () => _popup?.EndExternalLauncherTextOverlay(target)));
    }
}
