using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpCandidateCollectionWorkerTests
{
    [Fact]
    public void CollectInitial_WhenQuickReturnsTwo_ProducesInitialWithoutFullCollect()
    {
        var calls = new List<bool>();
        var worker = CreateWorker((_, quick, _) =>
        {
            calls.Add(quick);
            return quick ? Candidates("C:\\one", "C:\\two") : Candidates("C:\\full");
        });

        var result = worker.CollectInitial(Request(), Ticket(), () => false);

        Assert.Equal([true], calls);
        Assert.Equal(FileJumpCandidateCollectionPhase.Initial, result.Phase);
        Assert.Equal(FileJumpCandidateCollectionOutcome.Succeeded, result.Outcome);
    }

    [Fact]
    public void CollectInitial_WhenQuickReturnsOne_FallsThroughToFull()
    {
        var calls = new List<bool>();
        var worker = CreateWorker((_, quick, _) =>
        {
            calls.Add(quick);
            return quick ? Candidates("C:\\one") : Candidates("C:\\one", "C:\\full");
        });

        var result = worker.CollectInitial(Request(), Ticket(), () => false);

        Assert.Equal([true, false], calls);
        Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void CollectInitial_QuickFailureStillAttemptsFull()
    {
        var calls = new List<bool>();
        var diagnostics = new List<string>();
        var worker = CreateWorker((_, quick, _) =>
        {
            calls.Add(quick);
            if (quick) throw new InvalidOperationException("quick unavailable");
            return Candidates("C:\\one", "C:\\full");
        }, writeDiagnostic: diagnostics.Add);

        var result = worker.CollectInitial(Request(), Ticket(), () => false);

        Assert.Equal([true, false], calls);
        Assert.Equal(FileJumpCandidateCollectionOutcome.Succeeded, result.Outcome);
        Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
        Assert.Single(diagnostics);
    }

    [Fact]
    public void CollectInitial_FullFailureReturnsBoundedFailure()
    {
        var worker = CreateWorker((_, quick, _) => quick
            ? Candidates("C:\\one")
            : throw new InvalidOperationException(new string('x', 513)));

        var result = worker.CollectInitial(Request(), Ticket(), () => false);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Failed, result.Outcome);
        Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
        Assert.Equal(FileJumpCandidateCollectionFailureStage.Full, result.FailureStage);
        Assert.Empty(result.Candidates);
        Assert.Equal(512, result.FailureSummary.Length);
    }

    [Fact]
    public void CollectInitial_AbortBeforeQuickReturnsCancelled()
    {
        var calls = 0;
        var worker = CreateWorker((_, _, _) =>
        {
            calls++;
            return Candidates("C:\\one");
        });

        var result = worker.CollectInitial(Request(), Ticket(), () => true);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Cancelled, result.Outcome);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CollectInitial_AbortAfterCollectorReturnsDiscardsCandidates()
    {
        var afterCollector = false;
        var worker = CreateWorker((_, _, _) =>
        {
            afterCollector = true;
            return Candidates("C:\\one", "C:\\two");
        });

        var result = worker.CollectInitial(Request(), Ticket(), () => afterCollector);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Cancelled, result.Outcome);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void CollectDeferredFull_QuietWindowRunsFullAfterFourHundredTwentyMilliseconds()
    {
        var delays = new List<int>();
        var calls = new List<bool>();
        var worker = CreateWorker(
            (_, quick, _) =>
            {
                calls.Add(quick);
                return Candidates("C:\\full");
            },
            delayMilliseconds: delays.Add);

        var result = worker.CollectDeferredFull(Request(), Ticket(), () => false);

        Assert.Equal([60, 60, 60, 60, 60, 60, 60], delays);
        Assert.Equal([false], calls);
        Assert.Equal(FileJumpCandidateCollectionOutcome.Succeeded, result.Outcome);
        Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
    }

    [Fact]
    public void CollectDeferredFull_BusySampleResetsQuietProgress()
    {
        var busySamples = 0;
        var delays = new List<int>();
        var calls = 0;
        var worker = CreateWorker(
            (_, _, _) =>
            {
                calls++;
                return Candidates("C:\\full");
            },
            isPrimaryMouseButtonDown: () => ++busySamples == 4,
            delayMilliseconds: delays.Add);

        var result = worker.CollectDeferredFull(Request(), Ticket(), () => false);

        Assert.Equal(11, delays.Count);
        Assert.Equal(1, calls);
        Assert.Equal(FileJumpCandidateCollectionOutcome.Succeeded, result.Outcome);
    }

    [Fact]
    public void CollectDeferredFull_TimeoutReturnsQuietWaitFailure()
    {
        var calls = 0;
        var worker = CreateWorker(
            (_, _, _) =>
            {
                calls++;
                return Candidates("C:\\full");
            },
            isPrimaryMouseButtonDown: () => true);

        var result = worker.CollectDeferredFull(Request(), Ticket(), () => false);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Failed, result.Outcome);
        Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
        Assert.Equal(FileJumpCandidateCollectionFailureStage.QuietWait, result.FailureStage);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CollectDeferredFull_TimeoutNeverRequestsMoreThanFiveThousandMillisecondsOfDelay()
    {
        var delays = new List<int>();
        var worker = CreateWorker(
            (_, _, _) => Candidates("C:\\full"),
            isPrimaryMouseButtonDown: () => true,
            delayMilliseconds: delays.Add);

        var result = worker.CollectDeferredFull(Request(), Ticket(), () => false);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Failed, result.Outcome);
        Assert.Equal(5000, delays.Sum());
    }

    [Fact]
    public void CollectDeferredFull_AbortAfterTerminalAllowedDelayWinsOverTimeout()
    {
        var delayedMilliseconds = 0;
        var calls = 0;
        var worker = CreateWorker(
            (_, _, _) =>
            {
                calls++;
                return Candidates("C:\\full");
            },
            isPrimaryMouseButtonDown: () => true,
            delayMilliseconds: milliseconds => delayedMilliseconds += milliseconds);

        var result = worker.CollectDeferredFull(
            Request(),
            Ticket(),
            () => delayedMilliseconds >= 5000);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Cancelled, result.Outcome);
        Assert.Equal(5000, delayedMilliseconds);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CollectDeferredFull_AbortDuringWaitReturnsCancelled()
    {
        var delays = 0;
        var calls = 0;
        var worker = CreateWorker(
            (_, _, _) =>
            {
                calls++;
                return Candidates("C:\\full");
            },
            delayMilliseconds: _ => delays++);

        var result = worker.CollectDeferredFull(Request(), Ticket(), () => delays >= 2);

        Assert.Equal(FileJumpCandidateCollectionOutcome.Cancelled, result.Outcome);
        Assert.Equal(2, delays);
        Assert.Equal(0, calls);
    }

    private static FileJumpCandidateCollectionWorker CreateWorker(
        FileJumpCandidateCollector collect,
        Func<bool>? isPrimaryMouseButtonDown = null,
        Func<IntPtr, bool>? isWindowThreadInMoveSize = null,
        Action<int>? delayMilliseconds = null,
        Action<string>? writeDiagnostic = null) =>
        new(
            collect,
            isPrimaryMouseButtonDown ?? (() => false),
            isWindowThreadInMoveSize ?? (_ => false),
            delayMilliseconds ?? (_ => { }),
            writeDiagnostic ?? (_ => { }));

    private static FileJumpCandidateCollectionRequest Request() => new(
        FileJumpCandidateCollectionChannel.Hotkey,
        new IntPtr(42),
        new IntPtr(41),
        "C:\\remembered",
        ["C:\\recent"]);

    private static FileJumpCandidateCollectionTicket Ticket() => new(
        FileJumpCandidateCollectionChannel.Hotkey,
        Token: 7);

    private static List<FileJumpCandidate> Candidates(params string[] paths) =>
        paths.Select(path => new FileJumpCandidate("Explorer", path)).ToList();
}
