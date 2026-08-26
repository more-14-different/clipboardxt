using ClipboardManager;
using ClipboardManager.Services;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class FileTransferCaptureGateTests
{
    [Fact]
    public void ClientOptions_DoNotRequireMatchingElevationLevel()
    {
        Assert.Equal(
            (PipeOptions)0,
            FileTransferCaptureGateClient.Options & PipeOptions.CurrentUserOnly);
        Assert.NotEqual(
            (PipeOptions)0,
            FileTransferCaptureGateClient.Options & PipeOptions.Asynchronous);
    }

    [Fact]
    public void ServerSecurity_OnlyAllowsSpecifiedUser()
    {
        var userSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        var security = FileTransferCaptureGateServer.CreateSecurity(userSid);
        var rules = security.GetAccessRules(
                includeExplicit: true,
                includeInherited: false,
                typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .ToList();

        Assert.True(security.AreAccessRulesProtected);
        var rule = Assert.Single(rules);
        Assert.Equal(userSid, rule.IdentityReference);
        Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
        Assert.Equal(PipeAccessRights.FullControl, rule.PipeAccessRights);
    }

    [Fact]
    public void State_EndKeepsEchoSuppressionForConfiguredWindow()
    {
        var state = new ExternalClipboardCaptureGateState(
            maximumLeaseMilliseconds: 10_000,
            echoSuppressionMilliseconds: 500);

        state.Begin("capture-a", nowTick: 100);
        Assert.True(state.IsActive(nowTick: 150));

        state.End("capture-a", nowTick: 200);

        Assert.True(state.IsActive(nowTick: 700));
        Assert.False(state.IsActive(nowTick: 701));
    }

    [Fact]
    public void State_ExpiredLeaseCannotSuppressClipboardIndefinitely()
    {
        var state = new ExternalClipboardCaptureGateState(
            maximumLeaseMilliseconds: 1_000,
            echoSuppressionMilliseconds: 200);

        state.Begin("capture-a", nowTick: 100);

        Assert.True(state.IsActive(nowTick: 1_100));
        Assert.True(state.IsActive(nowTick: 1_300));
        Assert.False(state.IsActive(nowTick: 1_301));
    }

    [Fact]
    public void State_EndingUnknownLeaseDoesNotReleaseAnotherCapture()
    {
        var state = new ExternalClipboardCaptureGateState(
            maximumLeaseMilliseconds: 10_000,
            echoSuppressionMilliseconds: 500);
        state.Begin("capture-a", nowTick: 100);

        state.End("capture-b", nowTick: 200);

        Assert.True(state.IsActive(nowTick: 201));
    }

    [Fact]
    public void PipeLease_BeginsOnHandshakeAndEndsOnNormalDispose()
    {
        var pipeName = UniquePipeName();
        using var began = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();
        string? startedToken = null;
        string? endedToken = null;
        using var server = new FileTransferCaptureGateServer(
            pipeName,
            token => { startedToken = token; began.Set(); },
            token => { endedToken = token; ended.Set(); },
            TimeSpan.FromSeconds(2));

        using (var lease = FileTransferCaptureGateClient.TryOpen(pipeName, 2_000))
        {
            Assert.NotNull(lease);
            Assert.True(began.Wait(TimeSpan.FromSeconds(2)));
            Assert.False(string.IsNullOrWhiteSpace(startedToken));
        }

        Assert.True(ended.Wait(TimeSpan.FromSeconds(2)));
        Assert.Equal(startedToken, endedToken);
    }

    [Fact]
    public void PipeLease_ClientDisconnectStillEndsCapture()
    {
        var pipeName = UniquePipeName();
        using var began = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();
        using var server = new FileTransferCaptureGateServer(
            pipeName,
            _ => began.Set(),
            _ => ended.Set(),
            TimeSpan.FromSeconds(2));

        using (var client = new NamedPipeClientStream(
                   ".",
                   pipeName,
                   PipeDirection.InOut,
                   PipeOptions.Asynchronous))
        {
            client.Connect(2_000);
            using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, leaveOpen: true);
            writer.WriteLine(FileTransferCaptureGateProtocol.Start(Guid.NewGuid().ToString("N")));
            Assert.Equal(FileTransferCaptureGateProtocol.Ready, reader.ReadLine());
            Assert.True(began.Wait(TimeSpan.FromSeconds(2)));
            // Closing the stream without the normal completion line simulates helper termination.
        }

        Assert.True(ended.Wait(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void PipeLease_TimeoutEndsCaptureWhileClientIsStillConnected()
    {
        var pipeName = UniquePipeName();
        using var began = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();
        using var server = new FileTransferCaptureGateServer(
            pipeName,
            _ => began.Set(),
            _ => ended.Set(),
            TimeSpan.FromMilliseconds(80));
        using var client = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        client.Connect(2_000);
        using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, leaveOpen: true);
        writer.WriteLine(FileTransferCaptureGateProtocol.Start(Guid.NewGuid().ToString("N")));
        Assert.Equal(FileTransferCaptureGateProtocol.Ready, reader.ReadLine());
        Assert.True(began.Wait(TimeSpan.FromSeconds(2)));

        Assert.True(ended.Wait(TimeSpan.FromSeconds(2)));
        Assert.True(client.IsConnected);
    }

    private static string UniquePipeName() =>
        "ClipboardX.Tests.FileTransferCaptureGate." + Guid.NewGuid().ToString("N");
}
