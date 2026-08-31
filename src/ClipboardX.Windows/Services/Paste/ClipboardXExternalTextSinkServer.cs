using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClipboardManager;

internal enum ClipboardXExternalTextTarget
{
    Clipboard,
    FileJump,
    ExplorerQuickFind,
    InputGuard,
}

internal sealed class ClipboardXExternalTextSinkServer : IDisposable
{
    internal const int ProtocolVersion = 1;
    private const int MaxRequestChars = 1024 * 1024;
    private static readonly TimeSpan LeaseLifetime = TimeSpan.FromMinutes(2);

    private readonly string _pipeName;
    private readonly Func<ClipboardXExternalTextTarget?> _tryBeginOverlay;
    private readonly Func<ClipboardXExternalTextTarget, string, bool> _tryInsertText;
    private readonly Action<ClipboardXExternalTextTarget> _endOverlay;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _leaseGate = new();
    private readonly Task _listenTask;
    private LeaseState? _lease;
    private long _nextTargetSessionId;

    private sealed record LeaseState(
        string LeaseId,
        long TargetSessionId,
        ClipboardXExternalTextTarget Target,
        long ExpiresAtMs);

    private sealed class Request
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("protocolVersion")]
        public int ProtocolVersion { get; set; }

        [JsonPropertyName("source")]
        public string? Source { get; set; }

        [JsonPropertyName("leaseId")]
        public string? LeaseId { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }

        [JsonPropertyName("replaceSelection")]
        public bool ReplaceSelection { get; set; } = true;
    }

    internal sealed class Response
    {
        [JsonPropertyName("protocolVersion")]
        public int ProtocolVersion { get; set; } = ClipboardXExternalTextSinkServer.ProtocolVersion;

        [JsonPropertyName("accepted")]
        public bool Accepted { get; set; }

        [JsonPropertyName("leaseId")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? LeaseId { get; set; }

        [JsonPropertyName("targetSessionId")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? TargetSessionId { get; set; }

        [JsonPropertyName("expiresAtMs")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public long? ExpiresAtMs { get; set; }

        [JsonPropertyName("error")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Error { get; set; }
    }

    internal ClipboardXExternalTextSinkServer(
        Func<ClipboardXExternalTextTarget?> tryBeginOverlay,
        Func<ClipboardXExternalTextTarget, string, bool> tryInsertText,
        Action<ClipboardXExternalTextTarget> endOverlay)
        : this(
            PipeNameForSession(Process.GetCurrentProcess().SessionId),
            tryBeginOverlay,
            tryInsertText,
            endOverlay)
    {
    }

    internal ClipboardXExternalTextSinkServer(
        string pipeName,
        Func<ClipboardXExternalTextTarget?> tryBeginOverlay,
        Func<ClipboardXExternalTextTarget, string, bool> tryInsertText,
        Action<ClipboardXExternalTextTarget> endOverlay)
    {
        _pipeName = pipeName;
        _tryBeginOverlay = tryBeginOverlay;
        _tryInsertText = tryInsertText;
        _endOverlay = endOverlay;
        _listenTask = Task.Run(ListenAsync);
    }

    internal static string PipeNameForSession(int sessionId) =>
        $"clipboardx.external-text-sink.v{ProtocolVersion}.session-{sessionId}";

    internal static Response? DeserializeResponse(string json) =>
        JsonSerializer.Deserialize<Response>(json);

    internal string HandleRequestForTests(string json) =>
        JsonSerializer.Serialize(HandleRequest(json));

    private async Task ListenAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            string? unconfirmedLeaseId = null;
            try
            {
                await using var server = CreateServer(_pipeName);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, new UTF8Encoding(false), leaveOpen: true);
                await using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };
                var line = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
                var response = HandleRequest(line);
                // begin_overlay changes input ownership before the response is written.
                // If the launcher disconnects before receiving that response, it cannot
                // know the lease id and therefore cannot end the lease. Keep the id until
                // the write succeeds so the catch path can roll the input guard back.
                unconfirmedLeaseId = response.Accepted ? response.LeaseId : null;
                await writer.WriteLineAsync(
                    JsonSerializer.Serialize(response).AsMemory(),
                    _stop.Token).ConfigureAwait(false);
                unconfirmedLeaseId = null;
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                if (_stop.IsCancellationRequested) break;
                RollBackUnconfirmedLease(unconfirmedLeaseId);
                ClipboardDiagnosticsLog.Write(
                    $"clipboard externalTextSink server recovered {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(80).ConfigureAwait(false);
            }
        }
    }

    private void RollBackUnconfirmedLease(string? leaseId)
    {
        if (string.IsNullOrEmpty(leaseId)) return;

        LeaseState? abandoned = null;
        lock (_leaseGate)
        {
            if (_lease?.LeaseId != leaseId) return;
            abandoned = _lease;
            _lease = null;
        }

        _endOverlay(abandoned!.Target);
        ClipboardDiagnosticsLog.Write(
            $"clipboard externalTextSink rolled back unconfirmed begin lease={leaseId}");
    }

    internal void RollBackUnconfirmedLeaseForTests(string? leaseId) =>
        RollBackUnconfirmedLease(leaseId);

    private Response HandleRequest(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxRequestChars)
            return Reject("request is empty or exceeds the protocol limit");

        Request? request;
        try { request = JsonSerializer.Deserialize<Request>(json); }
        catch (JsonException ex) { return Reject("invalid request JSON: " + ex.Message); }
        if (request == null || request.ProtocolVersion != ProtocolVersion)
            return Reject($"protocol version is unsupported; expected {ProtocolVersion}");

        return request.Type switch
        {
            "begin_overlay" => BeginOverlay(request),
            "insert_text" => InsertText(request),
            "end_overlay" => EndOverlay(request),
            _ => Reject("unknown request type"),
        };
    }

    private Response BeginOverlay(Request request)
    {
        var source = request.Source?.Trim();
        if (string.IsNullOrEmpty(source) || source.Length > 128)
            return Reject("source must contain 1..128 characters");

        ExpireOrReplaceLease();
        var target = _tryBeginOverlay();
        if (target == null)
            return Reject("ClipboardX has no visible text-search panel");

        var targetSessionId = Interlocked.Increment(ref _nextTargetSessionId);
        var expiresAtMs = DateTimeOffset.UtcNow.Add(LeaseLifetime).ToUnixTimeMilliseconds();
        var lease = new LeaseState(
            $"{targetSessionId:x}-{Guid.NewGuid():N}",
            targetSessionId,
            target.Value,
            expiresAtMs);
        lock (_leaseGate) _lease = lease;
        _ = ExpireLeaseAsync(lease.LeaseId);
        ClipboardDiagnosticsLog.Write(
            $"clipboard externalTextSink begin target={lease.Target} lease={lease.LeaseId} source={source}");
        return new Response
        {
            Accepted = true,
            LeaseId = lease.LeaseId,
            TargetSessionId = lease.TargetSessionId,
            ExpiresAtMs = lease.ExpiresAtMs,
        };
    }

    private Response InsertText(Request request)
    {
        if (!request.ReplaceSelection)
            return Reject("replaceSelection=false is not supported");
        if (request.Text == null || request.Text.Length > MaxRequestChars)
            return Reject("text is missing or exceeds the protocol limit");
        var lease = GetValidLease(request.LeaseId);
        if (lease == null)
            return Reject("lease is invalid, expired, or replaced");
        if (!_tryInsertText(lease.Target, request.Text))
            return Reject("target panel is no longer available");
        return new Response { Accepted = true };
    }

    private Response EndOverlay(Request request)
    {
        LeaseState? lease;
        lock (_leaseGate)
        {
            if (_lease?.LeaseId != request.LeaseId)
                return Reject("lease is invalid or already ended");
            lease = _lease;
            _lease = null;
        }
        _endOverlay(lease!.Target);
        return new Response { Accepted = true };
    }

    private LeaseState? GetValidLease(string? leaseId)
    {
        LeaseState? expired = null;
        lock (_leaseGate)
        {
            if (_lease?.LeaseId != leaseId) return null;
            if (_lease!.ExpiresAtMs >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                return _lease;
            expired = _lease;
            _lease = null;
        }
        if (expired != null) _endOverlay(expired.Target);
        return null;
    }

    private void ExpireOrReplaceLease()
    {
        LeaseState? previous;
        lock (_leaseGate)
        {
            previous = _lease;
            _lease = null;
        }
        if (previous != null) _endOverlay(previous.Target);
    }

    private async Task ExpireLeaseAsync(string leaseId)
    {
        try { await Task.Delay(LeaseLifetime, _stop.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        LeaseState? expired = null;
        lock (_leaseGate)
        {
            if (_lease?.LeaseId != leaseId) return;
            expired = _lease;
            _lease = null;
        }
        if (expired != null) _endOverlay(expired.Target);
    }

    private static Response Reject(string error) => new() { Accepted = false, Error = error };

    private static NamedPipeServerStream CreateServer(string pipeName)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("Cannot determine current user SID.");
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(sid);
        security.AddAccessRule(new PipeAccessRule(
            sid,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            pipeName,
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
        ExpireOrReplaceLease();
        try { _listenTask.Wait(300); } catch { }
        _stop.Dispose();
    }
}
