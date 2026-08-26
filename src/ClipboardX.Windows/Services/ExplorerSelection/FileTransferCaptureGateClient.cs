using System.IO;
using System.IO.Pipes;

namespace ClipboardManager.Services;

internal static class FileTransferCaptureGateClient
{
    internal const PipeOptions Options = PipeOptions.Asynchronous;

    internal static IDisposable? TryOpen(int timeoutMilliseconds = 350) =>
        TryOpen(FileTransferCaptureGateServer.PipeName, timeoutMilliseconds);

    internal static IDisposable? TryOpen(string pipeName, int timeoutMilliseconds)
    {
        NamedPipeClientStream? client = null;
        StreamWriter? writer = null;
        StreamReader? reader = null;
        try
        {
            client = new NamedPipeClientStream(
                ".",
                pipeName,
                PipeDirection.InOut,
                Options);
            using var timeout = new CancellationTokenSource(timeoutMilliseconds);
            client.ConnectAsync(timeoutMilliseconds, timeout.Token).GetAwaiter().GetResult();
            writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            reader = new StreamReader(client, leaveOpen: true);
            var token = Guid.NewGuid().ToString("N");
            writer.WriteLine(FileTransferCaptureGateProtocol.Start(token));
            var response = reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
            if (!string.Equals(response, FileTransferCaptureGateProtocol.Ready, StringComparison.Ordinal))
                return null;

            var lease = new FileTransferCaptureGateLease(client, writer, reader);
            client = null;
            writer = null;
            reader = null;
            return lease;
        }
        catch
        {
            return null;
        }
        finally
        {
            reader?.Dispose();
            writer?.Dispose();
            client?.Dispose();
        }
    }

    private sealed class FileTransferCaptureGateLease(
        NamedPipeClientStream client,
        StreamWriter writer,
        StreamReader reader) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { writer.WriteLine(FileTransferCaptureGateProtocol.Done); } catch { }
            reader.Dispose();
            writer.Dispose();
            client.Dispose();
        }
    }
}
