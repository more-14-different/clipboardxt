using ClipboardManager.Services;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class App
{
    private FileTransferCommandServer? _fileTransferCommandServer;
    private FileTransferCaptureGateServer? _fileTransferCaptureGateServer;
    private FileTransferCommandRequest? _startupFileTransferRequest;
    private FileTransferCommandRequest? _pendingAdjacentFileTransferRequest;
    private DispatcherTimer? _adjacentFileTransferTimer;

    private bool TryPrepareFileTransferCommand(IReadOnlyList<string> args)
    {
        if (!FileTransferCommand.IsRequested(args)) return false;
        if (!FileTransferCommand.TryCapture(args, out var request))
        {
            LocalizedMessageBox.Show(
                "未能读取当前文件选择。请先在 Windows 资源管理器或 Everything 中选择文件或文件夹后再试。",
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
            Dispatcher.BeginInvoke(() => QueueFileTransferRequest(request)));
    }

    private void DispatchStartupFileTransferRequest()
    {
        var request = _startupFileTransferRequest;
        _startupFileTransferRequest = null;
        if (request != null)
            Dispatcher.BeginInvoke(() => QueueFileTransferRequest(request));
    }

    private void QueueFileTransferRequest(FileTransferCommandRequest request)
    {
        if (request.OpenQuickFind)
        {
            FlushPendingAdjacentFileTransfer();
            DispatchFileTransferRequest(request);
            return;
        }

        _popup?.ArmExplorerTransferIntent(request.AggregateAdjacent ? 1500 : 2500);
        if (!request.AggregateAdjacent)
        {
            FlushPendingAdjacentFileTransfer();
            DispatchFileTransferRequest(request);
            return;
        }

        if (_pendingAdjacentFileTransferRequest is { } pending
            && pending.Operation != request.Operation)
        {
            FlushPendingAdjacentFileTransfer();
        }

        var combinedSources = _pendingAdjacentFileTransferRequest == null
            ? ShellFileTransferService.NormalizeSources(request.SourcePaths)
            : ShellFileTransferService.NormalizeSources(
                _pendingAdjacentFileTransferRequest.SourcePaths.Concat(request.SourcePaths));
        _pendingAdjacentFileTransferRequest = new FileTransferCommandRequest(
            request.Operation,
            combinedSources.ToArray(),
            AggregateAdjacent: true);

        _adjacentFileTransferTimer ??= CreateAdjacentFileTransferTimer();
        _adjacentFileTransferTimer.Stop();
        _adjacentFileTransferTimer.Start();
    }

    private DispatcherTimer CreateAdjacentFileTransferTimer()
    {
        var timer = new DispatcherTimer
        {
            // Explorer invokes a legacy multi-select verb once per item. Wait
            // for the short burst to finish before opening one destination picker.
            Interval = TimeSpan.FromMilliseconds(350),
        };
        timer.Tick += (_, _) => FlushPendingAdjacentFileTransfer();
        return timer;
    }

    private void FlushPendingAdjacentFileTransfer()
    {
        _adjacentFileTransferTimer?.Stop();
        var request = _pendingAdjacentFileTransferRequest;
        _pendingAdjacentFileTransferRequest = null;
        if (request != null)
            DispatchFileTransferRequest(request);
    }

    private void DispatchFileTransferRequest(FileTransferCommandRequest request)
    {
        ClipboardDiagnosticsLog.Write(
            $"file transfer command dispatch operation={request.Operation} quickFind={request.OpenQuickFind} count={request.SourcePaths.Length} aggregated={request.AggregateAdjacent}");
        if (request.OpenQuickFind)
        {
            _popup?.OpenExplorerQuickFindFromCapturedSelection(
                request.SourcePaths,
                new IntPtr(request.SourceWindowHandle));
            return;
        }

        _popup?.BeginExplorerTransfer(request.Operation, request.SourcePaths);
    }
}
