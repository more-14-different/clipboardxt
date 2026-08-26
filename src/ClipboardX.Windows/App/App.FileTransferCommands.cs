using ClipboardManager.Services;

namespace ClipboardManager;

public partial class App
{
    private FileTransferCommandServer? _fileTransferCommandServer;
    private FileTransferCaptureGateServer? _fileTransferCaptureGateServer;
    private FileTransferCommandRequest? _startupFileTransferRequest;

    private bool TryPrepareFileTransferCommand(IReadOnlyList<string> args)
    {
        if (!FileTransferCommand.IsRequested(args)) return false;
        if (!FileTransferCommand.TryCapture(args, out var request))
        {
            LocalizedMessageBox.Show(
                "未能读取 Explorer 当前选择。请先选择文件或文件夹后再试。",
                "ClipboardX",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
            Shutdown(2);
            return true;
        }

        if (FileTransferCommand.TrySendToRunningInstance(request))
        {
            Shutdown(0);
            return true;
        }

        _startupFileTransferRequest = request;
        return false;
    }

    private void StartFileTransferCommandServer()
    {
        _fileTransferCaptureGateServer = new FileTransferCaptureGateServer();
        _fileTransferCommandServer = new FileTransferCommandServer(request =>
            Dispatcher.BeginInvoke(() =>
                _popup?.BeginExplorerTransfer(request.Operation, request.SourcePaths)));
    }

    private void DispatchStartupFileTransferRequest()
    {
        var request = _startupFileTransferRequest;
        _startupFileTransferRequest = null;
        if (request != null)
            Dispatcher.BeginInvoke(() => _popup?.BeginExplorerTransfer(request.Operation, request.SourcePaths));
    }
}
