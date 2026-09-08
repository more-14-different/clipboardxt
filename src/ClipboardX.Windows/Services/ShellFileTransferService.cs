using System.IO;

namespace ClipboardManager.Services;

internal enum ShellFileTransferOperation
{
    Copy,
    Move,
}

internal readonly record struct ShellFileTransferMapping(
    string SourcePath,
    string DestinationPath,
    ShellFileTransferOperation Operation);

internal readonly record struct ShellFileTransferResult(
    bool Succeeded,
    bool Aborted,
    int ErrorCode,
    int SourceCount,
    IReadOnlyList<ShellFileTransferMapping>? CompletedItems = null)
{
    internal static ShellFileTransferResult Empty => new(false, false, 0, 0);

    internal IReadOnlyList<ShellFileTransferMapping> Completed => CompletedItems ?? [];
}

internal readonly record struct ShellFileTransferStep(
    string DestinationFolder,
    ShellFileTransferOperation Operation);

/// <summary>
/// 通过 Windows Shell 执行多文件复制/移动，保留资源管理器的冲突确认、进度 UI、撤销与跨卷移动语义。
/// </summary>
internal static class ShellFileTransferService
{
    internal static Task<ShellFileTransferResult> ExecuteAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationFolder,
        ShellFileTransferOperation operation,
        IntPtr ownerHwnd = default)
    {
        var normalizedSources = NormalizeSources(sourcePaths);
        string destination;
        try
        {
            destination = Path.GetFullPath(destinationFolder.Trim());
        }
        catch
        {
            return Task.FromResult(ShellFileTransferResult.Empty);
        }

        if (normalizedSources.Count == 0 || !Directory.Exists(destination))
            return Task.FromResult(ShellFileTransferResult.Empty);

        var completion = new TaskCompletionSource<ShellFileTransferResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                completion.TrySetResult(ShellFileOperationRunner.Execute(
                    normalizedSources,
                    destination,
                    operation,
                    ownerHwnd));
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write($"shell transfer failed: {ex}");
                completion.TrySetResult(new ShellFileTransferResult(false, false, ex.HResult, normalizedSources.Count));
            }
        })
        {
            IsBackground = true,
            Name = $"ClipboardX-Shell-{operation}",
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    internal static async Task<ShellFileTransferResult> ExecuteToDestinationsAsync(
        IReadOnlyList<string> sourcePaths,
        IReadOnlyList<string> destinationFolders,
        ShellFileTransferOperation operation,
        IntPtr ownerHwnd = default)
    {
        var sources = NormalizeSources(sourcePaths);
        var steps = BuildDestinationSteps(destinationFolders, operation);
        if (sources.Count == 0 || steps.Count == 0)
            return ShellFileTransferResult.Empty;

        var completed = new List<ShellFileTransferMapping>();
        var result = ShellFileTransferResult.Empty;
        foreach (var step in steps)
        {
            result = await ExecuteAsync(sources, step.DestinationFolder, step.Operation, ownerHwnd)
                .ConfigureAwait(false);
            completed.AddRange(result.Completed);
            if (!result.Succeeded)
                return result with { CompletedItems = completed };
        }

        return result with { CompletedItems = completed };
    }

    internal static IReadOnlyList<ShellFileTransferStep> BuildDestinationSteps(
        IEnumerable<string> destinationFolders,
        ShellFileTransferOperation operation)
    {
        var destinations = NormalizeDestinations(destinationFolders);
        if (destinations.Count == 0) return [];

        var steps = new List<ShellFileTransferStep>(destinations.Count);
        for (var index = 0; index < destinations.Count; index++)
        {
            // Multi-target move means replication to every target followed by removal
            // of the sources. Copy to all earlier targets, then let Shell move to the
            // final target so the original items disappear only after those copies work.
            var stepOperation = operation == ShellFileTransferOperation.Move
                                && index == destinations.Count - 1
                ? ShellFileTransferOperation.Move
                : ShellFileTransferOperation.Copy;
            steps.Add(new ShellFileTransferStep(destinations[index], stepOperation));
        }
        return steps;
    }

    internal static List<string> NormalizeDestinations(IEnumerable<string> destinationFolders)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in destinationFolders)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw.Trim().Trim('"')));
                if (!Directory.Exists(full) || !seen.Add(full)) continue;
                result.Add(full);
            }
            catch
            {
                // A single invalid destination does not discard other selected folders.
            }
        }
        return result;
    }

    internal static List<string> NormalizeSources(IEnumerable<string> sourcePaths)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            try
            {
                var full = Path.GetFullPath(raw.Trim().Trim('"'));
                if ((!File.Exists(full) && !Directory.Exists(full)) || !seen.Add(full)) continue;
                result.Add(full);
            }
            catch
            {
                // 单个无效路径不阻止其它已选择项目。
            }
        }
        return result;
    }
}
