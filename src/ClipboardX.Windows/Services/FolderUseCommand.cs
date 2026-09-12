using System.IO;
using System.IO.Pipes;
using System.Text.Json;

namespace ClipboardManager;

internal static class FolderUseCommand
{
    internal const string RecordArgument = "--record-folder-use";
    internal const string SourceArgument = "--source";
    internal const string DefaultSource = "external";
    private const string RecordedResponse = "recorded";

    internal sealed record Request(string Path, string Source);

    internal static string PipeName => AppPaths.MutexName + "_FolderUse_v1";

    internal static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(arg => string.Equals(arg, RecordArgument, StringComparison.OrdinalIgnoreCase));

    internal static bool TryParse(IReadOnlyList<string> args, out Request request)
    {
        request = new Request("", "");
        var path = "";
        var source = DefaultSource;
        for (var i = 0; i < args.Count; i++)
        {
            if (string.Equals(args[i], RecordArgument, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1])) return false;
                path = args[i + 1];
            }
            else if (string.Equals(args[i], SourceArgument, StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1])) return false;
                source = args[i + 1].Trim();
            }
        }

        if (!FolderFavoriteCommand.TryNormalizeExistingDirectory(path, out var normalized)) return false;
        request = new Request(normalized, source.Length > 100 ? source[..100] : source);
        return true;
    }

    internal static bool TryRecord(AppSettings settings, Request request, out string response)
    {
        response = "invalid";
        if (!FolderFavoriteCommand.TryNormalizeExistingDirectory(request.Path, out var path)) return false;

        // External directory selectors represent deliberate project-folder use:
        // promote to frequent + favorite, retain the source tag, and feed zoxide.
        settings.RecordProjectFolderUse(path, request.Source);
        settings.SaveSync();
        response = RecordedResponse;
        return true;
    }

    internal static bool TrySendToRunningInstance(Request request, int timeoutMilliseconds = 900)
    {
        try
        {
            using var timeout = new CancellationTokenSource(timeoutMilliseconds);
            using var client = new NamedPipeClientStream(
                ".", PipeName, PipeDirection.InOut, FolderFavoritePipeFactory.ClientOptions);
            client.ConnectAsync(timeoutMilliseconds, timeout.Token).GetAwaiter().GetResult();
            using var writer = new StreamWriter(client, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, leaveOpen: true);
            writer.WriteLine(JsonSerializer.Serialize(request));
            var response = reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
            return response == RecordedResponse;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed class FolderUseCommandServer : IDisposable
{
    private readonly Func<FolderUseCommand.Request, string> _handler;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _listenTask;

    internal FolderUseCommandServer(Func<FolderUseCommand.Request, string> handler)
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
                await using var server = FolderFavoritePipeFactory.CreateServer(FolderUseCommand.PipeName);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, leaveOpen: true);
                await using var writer = new StreamWriter(server, leaveOpen: true) { AutoFlush = true };
                var json = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
                FolderUseCommand.Request? request = null;
                try { request = JsonSerializer.Deserialize<FolderUseCommand.Request>(json ?? ""); }
                catch (JsonException) { }
                var response = request == null ? "invalid" : _handler(request);
                await writer.WriteLineAsync(response).ConfigureAwait(false);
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

    public void Dispose()
    {
        _stop.Cancel();
        try { _listenTask.Wait(300); } catch { }
        _stop.Dispose();
    }
}
