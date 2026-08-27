using System.Runtime.InteropServices;
using System.Threading;

namespace ClipboardManager;

internal delegate List<FileJumpCandidate> FileJumpCandidateCollector(
    FileJumpCandidateCollectionRequest request,
    bool quick,
    Func<bool> shouldAbort);

internal sealed class FileJumpCandidateCollectionWorker
{
    private const int MaxWaitMs = 5000;
    private const int QuietMs = 420;
    private const int StepMs = 60;

    private readonly FileJumpCandidateCollector _collect;
    private readonly Func<bool> _isPrimaryMouseButtonDown;
    private readonly Func<IntPtr, bool> _isWindowThreadInMoveSize;
    private readonly Action<int> _delayMilliseconds;
    private readonly Action<string> _writeDiagnostic;

    internal FileJumpCandidateCollectionWorker()
        : this(
            static (request, quick, shouldAbort) => FileManagerPathCollector.CollectCandidates(
                request.DialogHwnd,
                request.RememberedFolder,
                skipAlternateUiAutomation: quick,
                stopAfterCandidateCount: quick ? 2 : 0,
                shouldAbort: shouldAbort,
                recentFolders: request.RecentFolders),
            IsPrimaryMouseButtonDown,
            IsWindowThreadInMoveSize,
            Thread.Sleep,
            static message => ShellNavigateLog.Write("filejump", message))
    {
    }

    internal FileJumpCandidateCollectionWorker(
        FileJumpCandidateCollector collect,
        Func<bool> isPrimaryMouseButtonDown,
        Func<IntPtr, bool> isWindowThreadInMoveSize,
        Action<int> delayMilliseconds,
        Action<string> writeDiagnostic)
    {
        _collect = collect;
        _isPrimaryMouseButtonDown = isPrimaryMouseButtonDown;
        _isWindowThreadInMoveSize = isWindowThreadInMoveSize;
        _delayMilliseconds = delayMilliseconds;
        _writeDiagnostic = writeDiagnostic;
    }

    internal FileJumpCandidateCollectionResult CollectInitial(
        FileJumpCandidateCollectionRequest request,
        FileJumpCandidateCollectionTicket ticket,
        Func<bool> shouldAbort)
    {
        if (shouldAbort())
            return FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Initial);

        List<FileJumpCandidate> quickCandidates;
        try
        {
            quickCandidates = _collect(request, quick: true, shouldAbort);
        }
        catch (Exception ex)
        {
            _writeDiagnostic("CollectCandidates quick recovered: " + ex);
            return CollectFull(request, ticket, shouldAbort);
        }

        if (shouldAbort())
            return FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Initial);

        return quickCandidates.Count >= 2
            ? FileJumpCandidateCollectionResult.Succeeded(
                ticket,
                FileJumpCandidateCollectionPhase.Initial,
                quickCandidates)
            : CollectFull(request, ticket, shouldAbort);
    }

    internal FileJumpCandidateCollectionResult CollectDeferredFull(
        FileJumpCandidateCollectionRequest request,
        FileJumpCandidateCollectionTicket ticket,
        Func<bool> shouldAbort)
    {
        var waitedMs = 0;
        var quietForMs = 0;

        while (waitedMs < MaxWaitMs)
        {
            if (shouldAbort())
                return FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Final);

            var delayMs = Math.Min(StepMs, MaxWaitMs - waitedMs);
            if (_isPrimaryMouseButtonDown() || _isWindowThreadInMoveSize(request.DialogHwnd))
                quietForMs = 0;
            else
                quietForMs += delayMs;

            _delayMilliseconds(delayMs);
            waitedMs += delayMs;

            if (shouldAbort())
                return FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Final);

            if (quietForMs >= QuietMs)
                return CollectFull(request, ticket, shouldAbort);
        }

        return FileJumpCandidateCollectionResult.Failed(
            ticket,
            FileJumpCandidateCollectionPhase.Final,
            FileJumpCandidateCollectionFailureStage.QuietWait,
            $"File-jump full collection did not reach a quiet window within {MaxWaitMs}ms.");
    }

    private FileJumpCandidateCollectionResult CollectFull(
        FileJumpCandidateCollectionRequest request,
        FileJumpCandidateCollectionTicket ticket,
        Func<bool> shouldAbort)
    {
        if (shouldAbort())
            return FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Final);

        List<FileJumpCandidate> candidates;
        try
        {
            candidates = _collect(request, quick: false, shouldAbort);
        }
        catch (Exception ex)
        {
            return FileJumpCandidateCollectionResult.Failed(
                ticket,
                FileJumpCandidateCollectionPhase.Final,
                FileJumpCandidateCollectionFailureStage.Full,
                ex.Message);
        }

        return shouldAbort()
            ? FileJumpCandidateCollectionResult.Cancelled(ticket, FileJumpCandidateCollectionPhase.Final)
            : FileJumpCandidateCollectionResult.Succeeded(
                ticket,
                FileJumpCandidateCollectionPhase.Final,
                candidates);
    }

    private static bool IsPrimaryMouseButtonDown() =>
        (Win32.GetAsyncKeyState(0x01) & 0x8000) != 0;

    private static bool IsWindowThreadInMoveSize(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd)) return false;
        var threadId = Win32.GetWindowThreadProcessId(hwnd, out _);
        if (threadId == 0) return false;
        var info = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
        return Win32.GetGUIThreadInfo(threadId, ref info) && info.hwndMoveSize != IntPtr.Zero;
    }
}
