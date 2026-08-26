using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ClipboardManager.Services;

internal sealed class FileTransferCaptureGateServer : IDisposable
{
    private static readonly TimeSpan DefaultMaximumLease = TimeSpan.FromSeconds(15);
    private readonly string _pipeName;
    private readonly Action<string> _captureStarted;
    private readonly Action<string> _captureEnded;
    private readonly TimeSpan _maximumLease;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _listenTask;

    internal static string PipeName => AppPaths.MutexName + "_FileTransferCaptureGate_v1";

    internal FileTransferCaptureGateServer()
        : this(
            PipeName,
            ClipboardGate.EnterExternalCapture,
            ClipboardGate.ExitExternalCapture,
            DefaultMaximumLease)
    {
    }

    internal FileTransferCaptureGateServer(
        string pipeName,
        Action<string> captureStarted,
        Action<string> captureEnded,
        TimeSpan maximumLease)
    {
        _pipeName = pipeName;
        _captureStarted = captureStarted;
        _captureEnded = captureEnded;
        _maximumLease = maximumLease;
        _listenTask = Task.Run(ListenAsync);
    }

    private async Task ListenAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = CreateServer(_pipeName);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                await HandleConnectionAsync(server).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                if (_stop.IsCancellationRequested) break;
                await Task.Delay(80).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleConnectionAsync(NamedPipeServerStream server)
    {
        using var reader = new StreamReader(server, leaveOpen: true);
        await using var writer = new StreamWriter(server, leaveOpen: true) { AutoFlush = true };
        var message = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
        if (!FileTransferCaptureGateProtocol.TryReadStart(message, out var token))
        {
            await writer.WriteLineAsync("invalid").ConfigureAwait(false);
            return;
        }

        var began = false;
        try
        {
            _captureStarted(token);
            began = true;
            await writer.WriteLineAsync(FileTransferCaptureGateProtocol.Ready).ConfigureAwait(false);

            using var leaseTimeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            leaseTimeout.CancelAfter(_maximumLease);
            try
            {
                await reader.ReadLineAsync(leaseTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_stop.IsCancellationRequested)
            {
                // A bounded lease prevents a hung or crashed helper from suppressing indefinitely.
            }
        }
        finally
        {
            if (began) _captureEnded(token);
        }
    }

    private static NamedPipeServerStream CreateServer(string pipeName)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User
                  ?? throw new InvalidOperationException("Cannot determine current Windows user SID.");
        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            0,
            0,
            CreateSecurity(sid),
            HandleInheritability.None,
            0);
    }

    internal static PipeSecurity CreateSecurity(SecurityIdentifier sid)
    {
        ArgumentNullException.ThrowIfNull(sid);

        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(sid);
        security.AddAccessRule(new PipeAccessRule(
            sid,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        return security;
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listenTask.Wait(300); } catch { }
        _stop.Dispose();
    }
}
