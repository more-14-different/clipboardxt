using System.Threading;

namespace ClipboardManager;

/// <summary>
/// Starts native dialog navigation on STA threads and admits only the latest
/// result back to the picker UI.
/// </summary>
internal sealed class FileJumpDialogNavigationCoordinator
{
    private const long StickyDuplicateWindowMs = 1500;

    private readonly FileJumpDialogNavigationWorker _worker;
    private readonly Action<Action> _startBackground;
    private readonly Action<Action> _postUi;
    private readonly LatestOperationTracker _operations = new();
    private string _recentPath = "";
    private long _recentPathUntilTick;

    internal FileJumpDialogNavigationCoordinator(
        FileJumpDialogNavigationWorker worker,
        Action<Action> postUi)
        : this(worker, StartStaThread, postUi)
    {
    }

    internal FileJumpDialogNavigationCoordinator(
        FileJumpDialogNavigationWorker worker,
        Action<Action> startBackground,
        Action<Action> postUi)
    {
        _worker = worker;
        _startBackground = startBackground;
        _postUi = postUi;
    }

    internal bool TryStart(
        FileJumpDialogNavigationRequest request,
        string duplicateKey,
        bool suppressDuplicate,
        long nowTick,
        Action<FileJumpDialogNavigationResult> apply,
        Action complete)
    {
        if (suppressDuplicate
            && _recentPathUntilTick != 0
            && nowTick <= _recentPathUntilTick
            && string.Equals(_recentPath, duplicateKey, StringComparison.OrdinalIgnoreCase))
            return false;

        if (suppressDuplicate)
        {
            _recentPath = duplicateKey;
            _recentPathUntilTick = nowTick + StickyDuplicateWindowMs;
        }

        var token = _operations.Advance();
        try
        {
            _startBackground(() =>
            {
                var result = _worker.Execute(request);
                try
                {
                    _postUi(() =>
                    {
                        if (!_operations.IsCurrent(token)) return;
                        try
                        {
                            if (result.Navigated) apply(result);
                        }
                        finally
                        {
                            complete();
                        }
                    });
                }
                catch
                {
                    // Dispatcher shutdown can reject a late post. The window is
                    // already leaving its lifetime, so there is no UI work left.
                }
            });
            return true;
        }
        catch
        {
            _operations.Advance();
            return false;
        }
    }

    internal void Invalidate()
    {
        _operations.Advance();
        _recentPath = "";
        _recentPathUntilTick = 0;
    }

    private static void StartStaThread(Action work)
    {
        var thread = new Thread(() => work())
        {
            IsBackground = true,
            Name = "ClipboardX-JumpPicker-NavigateRefresh",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}
