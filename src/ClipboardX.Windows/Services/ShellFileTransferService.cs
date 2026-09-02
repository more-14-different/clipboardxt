using System.Runtime.InteropServices;
using System.IO;

namespace ClipboardManager.Services;

internal enum ShellFileTransferOperation
{
    Copy,
    Move,
}

internal readonly record struct ShellFileTransferResult(
    bool Succeeded,
    bool Aborted,
    int ErrorCode,
    int SourceCount)
{
    internal static ShellFileTransferResult Empty => new(false, false, 0, 0);
}

internal readonly record struct ShellFileTransferStep(
    string DestinationFolder,
    ShellFileTransferOperation Operation);

/// <summary>
/// 通过 Windows Shell 执行多文件复制/移动，保留资源管理器的冲突确认、进度 UI、撤销与跨卷移动语义。
/// </summary>
internal static class ShellFileTransferService
{
    private const uint FoMove = 0x0001;
    private const uint FoCopy = 0x0002;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoConfirmMkdir = 0x0200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT operation);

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
                var request = new SHFILEOPSTRUCT
                {
                    hwnd = ownerHwnd,
                    wFunc = operation == ShellFileTransferOperation.Move ? FoMove : FoCopy,
                    pFrom = string.Join('\0', normalizedSources) + "\0\0",
                    pTo = destination.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "\0\0",
                    fFlags = FofAllowUndo | FofNoConfirmMkdir,
                };
                var error = SHFileOperation(ref request);
                completion.TrySetResult(new ShellFileTransferResult(
                    error == 0 && !request.fAnyOperationsAborted,
                    request.fAnyOperationsAborted,
                    error,
                    normalizedSources.Count));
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

        var result = ShellFileTransferResult.Empty;
        foreach (var step in steps)
        {
            result = await ExecuteAsync(sources, step.DestinationFolder, step.Operation, ownerHwnd)
                .ConfigureAwait(false);
            if (!result.Succeeded)
                return result;
        }

        return result;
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
