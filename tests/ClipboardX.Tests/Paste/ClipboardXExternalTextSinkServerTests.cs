using System.Text.Json;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ClipboardXExternalTextSinkServerTests
{
    [Fact]
    public void PipeName_IsVersionedAndScopedToWindowsSession()
    {
        Assert.Equal(
            "clipboardx.external-text-sink.v1.session-42",
            ClipboardXExternalTextSinkServer.PipeNameForSession(42));
    }

    [Fact]
    public void Lease_RoutesTextOnlyToTheCapturedPanelAndEndsIt()
    {
        var inserted = new List<(ClipboardXExternalTextTarget Target, string Text)>();
        var ended = new List<ClipboardXExternalTextTarget>();
        using var server = new ClipboardXExternalTextSinkServer(
            "ClipboardXExternalTextSinkServerTests-" + Guid.NewGuid().ToString("N"),
            () => ClipboardXExternalTextTarget.ExplorerQuickFind,
            (target, text) => { inserted.Add((target, text)); return true; },
            ended.Add);

        var begin = Parse(server.HandleRequestForTests(
            """{"type":"begin_overlay","protocolVersion":1,"source":"komorebi-shortcuts-tauri"}"""));
        Assert.True(begin.Accepted);
        Assert.NotNull(begin.LeaseId);

        var insert = Parse(server.HandleRequestForTests(
            $$"""{"type":"insert_text","protocolVersion":1,"leaseId":"{{begin.LeaseId}}","text":"window opacity","replaceSelection":true}"""));
        Assert.True(insert.Accepted);
        Assert.Equal(
            [(ClipboardXExternalTextTarget.ExplorerQuickFind, "window opacity")],
            inserted);

        var end = Parse(server.HandleRequestForTests(
            $$"""{"type":"end_overlay","protocolVersion":1,"leaseId":"{{begin.LeaseId}}"}"""));
        Assert.True(end.Accepted);
        Assert.Equal([ClipboardXExternalTextTarget.ExplorerQuickFind], ended);
    }

    [Fact]
    public void ReplacedLease_CannotWriteIntoTheNewTarget()
    {
        var target = ClipboardXExternalTextTarget.Clipboard;
        using var server = new ClipboardXExternalTextSinkServer(
            "ClipboardXExternalTextSinkServerTests-" + Guid.NewGuid().ToString("N"),
            () => target,
            (_, _) => true,
            _ => { });
        var first = Parse(server.HandleRequestForTests(
            """{"type":"begin_overlay","protocolVersion":1,"source":"first"}"""));
        target = ClipboardXExternalTextTarget.FileJump;
        var second = Parse(server.HandleRequestForTests(
            """{"type":"begin_overlay","protocolVersion":1,"source":"second"}"""));

        var stale = Parse(server.HandleRequestForTests(
            $$"""{"type":"insert_text","protocolVersion":1,"leaseId":"{{first.LeaseId}}","text":"stale","replaceSelection":true}"""));
        Assert.False(stale.Accepted);
        Assert.NotEqual(first.LeaseId, second.LeaseId);
    }

    [Fact]
    public void UnconfirmedBegin_RollsBackInputOwnershipImmediately()
    {
        var ended = new List<ClipboardXExternalTextTarget>();
        using var server = new ClipboardXExternalTextSinkServer(
            "ClipboardXExternalTextSinkServerTests-" + Guid.NewGuid().ToString("N"),
            () => ClipboardXExternalTextTarget.InputGuard,
            (_, _) => true,
            ended.Add);

        var begin = Parse(server.HandleRequestForTests(
            """{"type":"begin_overlay","protocolVersion":1,"source":"disconnected-launcher"}"""));
        Assert.True(begin.Accepted);

        server.RollBackUnconfirmedLeaseForTests(begin.LeaseId);

        Assert.Equal([ClipboardXExternalTextTarget.InputGuard], ended);
        var staleInsert = Parse(server.HandleRequestForTests(
            $$"""{"type":"insert_text","protocolVersion":1,"leaseId":"{{begin.LeaseId}}","text":"stale","replaceSelection":true}"""));
        Assert.False(staleInsert.Accepted);
    }

    private static ClipboardXExternalTextSinkServer.Response Parse(string json) =>
        ClipboardXExternalTextSinkServer.DeserializeResponse(json)
        ?? throw new JsonException("response did not parse");
}
