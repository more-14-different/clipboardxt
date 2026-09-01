using System.IO.Pipes;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Linq;

namespace ClipboardManager.Services;

internal sealed record FileTransferCommandRequest(
    ShellFileTransferOperation Operation,
    string[] SourcePaths,
    bool AggregateAdjacent = false,
    bool OpenQuickFind = false,
    long SourceWindowHandle = 0);

internal static class FileTransferCommand
{
    internal const string CopyArgument = "--clipboardx-copy-to-selection";
    internal const string MoveArgument = "--clipboardx-move-to-selection";
    internal const string QuickFindArgument = "--clipboardx-quick-find-selection";
    internal const string SourceWindowArgumentPrefix = "--clipboardx-source-window=";
    internal static string PipeName => AppPaths.MutexName + "_FileTransfer_v1";

    internal static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(IsCommandArgument);

    internal static bool TryCaptureThroughUnelevatedExplorer(
        ShellFileTransferOperation operation,
        IntPtr sourceWindow)
    {
        var argument = operation == ShellFileTransferOperation.Move
            ? MoveArgument
            : CopyArgument;
        var launched = ProcessElevation.TryStartUnelevatedCopy(
            [argument, FormatSourceWindowArgument(sourceWindow)]);
        ClipboardDiagnosticsLog.Write(
            $"explorer selection broker launch operation={operation} source=0x{sourceWindow.ToInt64():X} ok={launched}");
        return launched;
    }

    internal static bool TryCaptureQuickFindThroughUnelevatedExplorer(IntPtr sourceWindow)
    {
        var launched = ProcessElevation.TryStartUnelevatedCopy(
            [QuickFindArgument, FormatSourceWindowArgument(sourceWindow)]);
        ClipboardDiagnosticsLog.Write(
            $"quick-find selection broker launch source=0x{sourceWindow.ToInt64():X} ok={launched}");
        return launched;
    }

    internal static string FormatSourceWindowArgument(IntPtr sourceWindow) =>
        $"{SourceWindowArgumentPrefix}{sourceWindow.ToInt64():X}";

    internal static IntPtr ReadSourceWindowArgument(
        IReadOnlyList<string> args,
        IntPtr fallback)
    {
        foreach (var arg in args)
        {
            if (!arg.StartsWith(SourceWindowArgumentPrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            var raw = arg[SourceWindowArgumentPrefix.Length..];
            if (long.TryParse(
                    raw,
                    System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var value))
                return new IntPtr(value);
        }
        return fallback;
    }

    internal static bool TryCapture(IReadOnlyList<string> args, out FileTransferCommandRequest request)
    {
        request = new FileTransferCommandRequest(ShellFileTransferOperation.Copy, []);
        var foreground = Win32.GetForegroundWindow();
        var sourceWindow = ReadSourceWindowArgument(args, foreground);
        if (args.Any(arg => string.Equals(arg, QuickFindArgument, StringComparison.OrdinalIgnoreCase)))
        {
            var selectedPaths = ShellFileTransferService.NormalizeSources(
                ExplorerSelectionCollector.Collect(sourceWindow));
            request = new FileTransferCommandRequest(
                ShellFileTransferOperation.Copy,
                selectedPaths.ToArray(),
                OpenQuickFind: true,
                SourceWindowHandle: sourceWindow.ToInt64());
            ClipboardDiagnosticsLog.Write(
                $"quick-find selection broker capture source=0x{sourceWindow.ToInt64():X} count={selectedPaths.Count}");
            // 空选区也是有效结果：主进程会继续解析来源窗口的就地目录。
            return true;
        }

        var operationIndex = -1;
        var operation = ShellFileTransferOperation.Copy;
        for (var i = 0; i < args.Count; i++)
        {
            if (string.Equals(args[i], CopyArgument, StringComparison.OrdinalIgnoreCase))
            {
                operationIndex = i;
                operation = ShellFileTransferOperation.Copy;
                break;
            }
            if (string.Equals(args[i], MoveArgument, StringComparison.OrdinalIgnoreCase))
            {
                operationIndex = i;
                operation = ShellFileTransferOperation.Move;
                break;
            }
        }
        if (operationIndex < 0) return false;

        var explicitPaths = args.Skip(operationIndex + 1).Where(arg => !arg.StartsWith("--")).ToArray();
        var sources = ShellFileTransferService.NormalizeSources(explicitPaths);
        if (sources.Count == 0)
        {
            sources = ShellFileTransferService.NormalizeSources(
                ExplorerSelectionCollector.Collect(sourceWindow));
        }
        request = new FileTransferCommandRequest(
            operation,
            sources.ToArray(),
            AggregateAdjacent: explicitPaths.Length > 0);
        ClipboardDiagnosticsLog.Write(
            $"explorer selection broker capture operation={operation} explicit={explicitPaths.Length} count={sources.Count}");
        return sources.Count > 0;
    }

    internal static bool TrySendToRunningInstance(
        FileTransferCommandRequest request,
        int timeoutMilliseconds = 1200)
    {
        try
        {
            using var timeout = new CancellationTokenSource(timeoutMilliseconds);
            using var client = new NamedPipeClientStream(
                ".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            client.ConnectAsync(timeoutMilliseconds, timeout.Token).GetAwaiter().GetResult();
            using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, leaveOpen: true);
            writer.WriteLine(JsonSerializer.Serialize(request));
            var queued = string.Equals(
                reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult(),
                "queued",
                StringComparison.Ordinal);
            ClipboardDiagnosticsLog.Write(
                $"explorer selection broker send operation={request.Operation} count={request.SourcePaths.Length} queued={queued}");
            return queued;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"explorer selection broker send failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static bool IsCommandArgument(string value) =>
        string.Equals(value, CopyArgument, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, MoveArgument, StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, QuickFindArgument, StringComparison.OrdinalIgnoreCase);
}

internal sealed class FileTransferCommandServer : IDisposable
{
    private readonly Action<FileTransferCommandRequest> _handler;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _listenTask;

    internal FileTransferCommandServer(Action<FileTransferCommandRequest> handler)
    {
        _handler = handler;
        _listenTask = Task.Run(ListenAsync);
    }

    private async Task ListenAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = CreateServer();
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, leaveOpen: true);
                await using var writer = new StreamWriter(server, leaveOpen: true) { AutoFlush = true };
                var json = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
                var request = string.IsNullOrWhiteSpace(json)
                    ? null
                    : JsonSerializer.Deserialize<FileTransferCommandRequest>(json);
                if (request is { SourcePaths.Length: > 0 } || request?.OpenQuickFind == true)
                {
                    ClipboardDiagnosticsLog.Write(
                        $"explorer selection broker receive operation={request.Operation} quickFind={request.OpenQuickFind} count={request.SourcePaths.Length}");
                    _handler(request);
                    await writer.WriteLineAsync("queued").ConfigureAwait(false);
                }
                else
                {
                    await writer.WriteLineAsync("invalid").ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
            catch
            {
                if (_stop.IsCancellationRequested) break;
                await Task.Delay(80).ConfigureAwait(false);
            }
        }
    }

    private static NamedPipeServerStream CreateServer()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("Cannot determine current user SID.");
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(sid);
        security.AddAccessRule(new PipeAccessRule(sid, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            FileTransferCommand.PipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            0,
            0,
            security,
            HandleInheritability.None,
            0);
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listenTask.Wait(300); } catch { }
        _stop.Dispose();
    }
}
