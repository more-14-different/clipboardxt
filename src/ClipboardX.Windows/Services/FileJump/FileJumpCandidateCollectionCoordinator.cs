using System.Threading;

namespace ClipboardManager;

/// <summary>
/// Coordinates candidate collection work while keeping hotkey and automatic
/// foreground requests on independent latest-operation channels.
/// </summary>
internal sealed class FileJumpCandidateCollectionCoordinator
{
    private static readonly TimeSpan DeferredFullDelay = TimeSpan.FromMilliseconds(900);

    private readonly object _gate = new();
    private readonly FileJumpCandidateCollectionWorker _worker;
    private readonly Action<Action> _startSta;
    private readonly Action<FileJumpCandidateCollectionPhase, Action> _postUi;
    private readonly ChannelState _hotkey;
    private readonly ChannelState _autoForeground;
    private bool _stopped;

    internal FileJumpCandidateCollectionCoordinator(
        Action<FileJumpCandidateCollectionPhase, Action> postUi)
        : this(
            new FileJumpCandidateCollectionWorker(),
            StartStaThread,
            postUi,
            new FileJumpOneShotTimer(),
            new FileJumpOneShotTimer())
    {
    }

    internal FileJumpCandidateCollectionCoordinator(
        FileJumpCandidateCollectionWorker worker,
        Action<Action> startSta,
        Action<FileJumpCandidateCollectionPhase, Action> postUi,
        FileJumpOneShotTimer hotkeyTimer,
        FileJumpOneShotTimer autoForegroundTimer)
    {
        _worker = worker;
        _startSta = startSta;
        _postUi = postUi;
        _hotkey = new ChannelState(hotkeyTimer);
        _autoForeground = new ChannelState(autoForegroundTimer);
    }

    internal bool TryStart(
        FileJumpCandidateCollectionRequest request,
        Action<FileJumpCandidateCollectionResult> apply,
        out FileJumpCandidateCollectionTicket ticket)
    {
        ChannelState channel;
        CollectionContext context;
        lock (_gate)
        {
            if (_stopped)
            {
                ticket = default;
                return false;
            }

            channel = GetChannel(request.Channel);
            channel.Timer.Cancel();
            ticket = new FileJumpCandidateCollectionTicket(
                request.Channel,
                channel.Tracker.Advance());
            context = new CollectionContext(request, ticket, AcceptedPhase: null);
            channel.CurrentContext = context;
        }

        try
        {
            _startSta(() => CollectInitial(channel, context, apply));
            return true;
        }
        catch (Exception ex)
        {
            ShellNavigateLog.Write("filejump", "Candidate collection launch recovered: " + ex);
            InvalidateCurrent(channel, context.Ticket);
            return false;
        }
    }

    internal bool TryScheduleDeferredFull(
        FileJumpCandidateCollectionTicket ticket,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        lock (_gate)
        {
            if (_stopped) return false;

            var channel = GetChannel(ticket.Channel);
            var context = channel.CurrentContext;
            if (context is null
                || context.Ticket != ticket
                || !channel.Tracker.IsCurrent(ticket.Token)
                || context.AcceptedPhase != FileJumpCandidateCollectionPhase.Initial)
                return false;

            channel.Timer.Schedule(
                DeferredFullDelay,
                () => StartDeferredFull(channel, context, apply));
            return true;
        }
    }

    internal void Invalidate(FileJumpCandidateCollectionTicket ticket)
    {
        lock (_gate)
        {
            if (_stopped) return;

            var channel = GetChannel(ticket.Channel);
            if (channel.CurrentContext?.Ticket != ticket
                || !channel.Tracker.IsCurrent(ticket.Token))
                return;

            channel.Timer.Cancel();
            channel.Tracker.Advance();
            channel.CurrentContext = null;
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            if (_stopped) return;

            _stopped = true;
            _hotkey.Timer.Cancel();
            _autoForeground.Timer.Cancel();
            _hotkey.Tracker.Advance();
            _autoForeground.Tracker.Advance();
            _hotkey.CurrentContext = null;
            _autoForeground.CurrentContext = null;
        }
    }

    private void CollectInitial(
        ChannelState channel,
        CollectionContext context,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        var result = _worker.CollectInitial(
            context.Request,
            context.Ticket,
            () => !IsCurrent(channel, context.Ticket));
        PostCurrent(channel, result, apply);
    }

    private void StartDeferredFull(
        ChannelState channel,
        CollectionContext context,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        if (!IsCurrent(channel, context.Ticket)) return;

        try
        {
            _startSta(() => CollectDeferredFull(channel, context, apply));
        }
        catch (Exception ex)
        {
            ShellNavigateLog.Write("filejump", "Deferred candidate collection launch recovered: " + ex);
        }
    }

    private void CollectDeferredFull(
        ChannelState channel,
        CollectionContext context,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        var result = _worker.CollectDeferredFull(
            context.Request,
            context.Ticket,
            () => !IsCurrent(channel, context.Ticket));
        PostCurrent(channel, result, apply);
    }

    private void PostCurrent(
        ChannelState channel,
        FileJumpCandidateCollectionResult result,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        if (result.Outcome == FileJumpCandidateCollectionOutcome.Cancelled
            || !IsCurrent(channel, result.Ticket))
            return;

        try
        {
            _postUi(result.Phase, () => ApplyCurrent(channel, result, apply));
        }
        catch
        {
            // A dispatcher can reject a late post during shutdown. The UI
            // composition layer owns diagnostics for unexpected adapter faults.
        }
    }

    private void ApplyCurrent(
        ChannelState channel,
        FileJumpCandidateCollectionResult result,
        Action<FileJumpCandidateCollectionResult> apply)
    {
        lock (_gate)
        {
            if (_stopped
                || !channel.Tracker.IsCurrent(result.Ticket.Token)
                || channel.CurrentContext?.Ticket != result.Ticket)
                return;

            channel.CurrentContext = channel.CurrentContext with
            {
                AcceptedPhase = result.Phase,
            };
            apply(result);
        }
    }

    private bool IsCurrent(
        ChannelState channel,
        FileJumpCandidateCollectionTicket ticket)
    {
        lock (_gate)
        {
            return !_stopped
                && channel.Tracker.IsCurrent(ticket.Token)
                && channel.CurrentContext?.Ticket == ticket;
        }
    }

    private void InvalidateCurrent(
        ChannelState channel,
        FileJumpCandidateCollectionTicket ticket)
    {
        lock (_gate)
        {
            if (channel.CurrentContext?.Ticket != ticket
                || !channel.Tracker.IsCurrent(ticket.Token))
                return;

            channel.Timer.Cancel();
            channel.Tracker.Advance();
            channel.CurrentContext = null;
        }
    }

    private ChannelState GetChannel(FileJumpCandidateCollectionChannel channel) => channel switch
    {
        FileJumpCandidateCollectionChannel.Hotkey => _hotkey,
        FileJumpCandidateCollectionChannel.AutoForeground => _autoForeground,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
    };

    private static void StartStaThread(Action work)
    {
        var thread = new Thread(() =>
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "Candidate collection worker recovered: " + ex);
            }
        })
        {
            IsBackground = true,
            Name = "ClipboardX-JumpPicker-CandidateCollection",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private sealed class ChannelState(FileJumpOneShotTimer timer)
    {
        internal LatestOperationTracker Tracker { get; } = new();
        internal FileJumpOneShotTimer Timer { get; } = timer;
        internal CollectionContext? CurrentContext { get; set; }
    }

    private sealed record CollectionContext(
        FileJumpCandidateCollectionRequest Request,
        FileJumpCandidateCollectionTicket Ticket,
        FileJumpCandidateCollectionPhase? AcceptedPhase);
}
