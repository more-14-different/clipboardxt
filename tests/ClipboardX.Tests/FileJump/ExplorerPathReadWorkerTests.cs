using ClipboardManager;
using System.Threading;

namespace ClipboardX.Tests;

public sealed class ExplorerPathReadWorkerTests
{
    [Fact]
    public void Schedule_RunsWorkOnPersistentBackgroundStaThread()
    {
        using var worker = new ExplorerPathReadWorker("ClipboardX-Test-ExplorerPath");
        using var firstCompleted = new ManualResetEventSlim();
        using var secondCompleted = new ManualResetEventSlim();
        var apartment = ApartmentState.Unknown;
        var isBackground = false;
        var firstThreadId = 0;
        var secondThreadId = 0;

        Assert.True(worker.Schedule(() =>
        {
            apartment = Thread.CurrentThread.GetApartmentState();
            isBackground = Thread.CurrentThread.IsBackground;
            firstThreadId = Environment.CurrentManagedThreadId;
            firstCompleted.Set();
        }));
        Assert.True(firstCompleted.Wait(TimeSpan.FromSeconds(2)));

        Assert.True(worker.Schedule(() =>
        {
            secondThreadId = Environment.CurrentManagedThreadId;
            secondCompleted.Set();
        }));
        Assert.True(secondCompleted.Wait(TimeSpan.FromSeconds(2)));

        Assert.Equal(ApartmentState.STA, apartment);
        Assert.True(isBackground);
        Assert.Equal(firstThreadId, secondThreadId);
    }

    [Fact]
    public void Schedule_AfterDisposeIsRejected()
    {
        var worker = new ExplorerPathReadWorker("ClipboardX-Test-ExplorerPath");
        worker.Dispose();

        Assert.False(worker.Schedule(() => throw new InvalidOperationException()));
    }
}
