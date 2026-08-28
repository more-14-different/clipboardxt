using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerPathPollTelemetryTests
{
    [Fact]
    public void RecordObservation_EmitsBoundedBatchWithTriggerCountsAndPercentiles()
    {
        var telemetry = new ExplorerPathPollTelemetry(batchSize: 4);
        var target = new IntPtr(42);
        telemetry.Start(target);

        telemetry.RecordSignal(ExplorerPathReadTrigger.Baseline, coalesced: false);
        telemetry.RecordSignal(ExplorerPathReadTrigger.Timer, coalesced: false);
        telemetry.RecordSignal(ExplorerPathReadTrigger.Timer, coalesced: true);
        telemetry.RecordSignal(ExplorerPathReadTrigger.NavigationHint, coalesced: false);

        Assert.Null(telemetry.RecordObservation(
            target, ExplorerPathReadTrigger.Baseline,
            ExplorerPathObservationKind.Baseline, 10));
        Assert.Null(telemetry.RecordObservation(
            target, ExplorerPathReadTrigger.Timer,
            ExplorerPathObservationKind.Unchanged, 20));
        Assert.Null(telemetry.RecordObservation(
            target, ExplorerPathReadTrigger.Timer,
            ExplorerPathObservationKind.Unavailable, 30));
        var snapshot = telemetry.RecordObservation(
            target, ExplorerPathReadTrigger.NavigationHint,
            ExplorerPathObservationKind.Changed, 100);

        Assert.NotNull(snapshot);
        Assert.Equal(target, snapshot.Value.TargetHwnd);
        Assert.Equal(4, snapshot.Value.ReadCount);
        Assert.Equal(1, snapshot.Value.BaselineSignals);
        Assert.Equal(2, snapshot.Value.TimerSignals);
        Assert.Equal(1, snapshot.Value.NavigationHintSignals);
        Assert.Equal(1, snapshot.Value.CoalescedSignals);
        Assert.Equal(2, snapshot.Value.TimerReads);
        Assert.Equal(1, snapshot.Value.NavigationHintReads);
        Assert.Equal(1, snapshot.Value.NavigationHintChangedObservations);
        Assert.Equal(1, snapshot.Value.BaselineObservations);
        Assert.Equal(1, snapshot.Value.UnchangedObservations);
        Assert.Equal(1, snapshot.Value.UnavailableObservations);
        Assert.Equal(1, snapshot.Value.ChangedObservations);
        Assert.Equal(20, snapshot.Value.P50Milliseconds);
        Assert.Equal(100, snapshot.Value.P90Milliseconds);
        Assert.Equal(100, snapshot.Value.P99Milliseconds);
        Assert.Equal(100, snapshot.Value.MaxMilliseconds);
    }

    [Fact]
    public void Stop_EmitsPartialBatchAndOldTargetObservationCannotPolluteReplacement()
    {
        var telemetry = new ExplorerPathPollTelemetry(batchSize: 30);
        var oldTarget = new IntPtr(42);
        var newTarget = new IntPtr(84);
        telemetry.Start(oldTarget);
        telemetry.RecordSignal(ExplorerPathReadTrigger.Timer, coalesced: false);
        telemetry.Start(newTarget);

        Assert.Null(telemetry.RecordObservation(
            oldTarget, ExplorerPathReadTrigger.Timer,
            ExplorerPathObservationKind.Changed, 999));

        telemetry.RecordSignal(ExplorerPathReadTrigger.Baseline, coalesced: false);
        telemetry.RecordObservation(
            newTarget, ExplorerPathReadTrigger.Baseline,
            ExplorerPathObservationKind.Baseline, 15);
        var snapshot = telemetry.Stop();

        Assert.NotNull(snapshot);
        Assert.Equal(newTarget, snapshot.Value.TargetHwnd);
        Assert.Equal(1, snapshot.Value.ReadCount);
        Assert.Equal(0, snapshot.Value.NavigationHintReads);
        Assert.Equal(0, snapshot.Value.NavigationHintChangedObservations);
        Assert.Equal(15, snapshot.Value.MaxMilliseconds);
    }
}
