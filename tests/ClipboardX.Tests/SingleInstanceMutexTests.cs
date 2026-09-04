using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class SingleInstanceMutexTests
{
    [Fact]
    public void Dispose_OwningInstance_AllowsNextInstanceToAcquire()
    {
        var mutexName = $"Local\\ClipboardX.Tests.{Guid.NewGuid():N}";
        var owner = SingleInstanceMutex.Acquire(mutexName);

        Assert.True(owner.OwnsMutex);
        owner.Dispose();

        var nextInstanceOwnsMutex = false;
        var nextInstanceThread = new Thread(() =>
        {
            using var nextInstance = SingleInstanceMutex.Acquire(mutexName);
            nextInstanceOwnsMutex = nextInstance.OwnsMutex;
        });
        nextInstanceThread.Start();
        nextInstanceThread.Join();

        Assert.True(nextInstanceOwnsMutex);
    }

    [Fact]
    public void Dispose_NonOwningInstance_DoesNotReleaseOrThrow()
    {
        var mutexName = $"Local\\ClipboardX.Tests.{Guid.NewGuid():N}";
        using var owner = SingleInstanceMutex.Acquire(mutexName);

        Assert.True(owner.OwnsMutex);

        var contenderOwnsMutex = true;
        Exception? contenderError = null;
        var contenderThread = new Thread(() =>
        {
            try
            {
                using var contender = SingleInstanceMutex.Acquire(mutexName);
                contenderOwnsMutex = contender.OwnsMutex;
            }
            catch (Exception ex)
            {
                contenderError = ex;
            }
        });
        contenderThread.Start();
        contenderThread.Join();

        Assert.Null(contenderError);
        Assert.False(contenderOwnsMutex);

        var acquiredWhileOwnerAlive = true;
        var probeThread = new Thread(() =>
        {
            using var probe = new Mutex(false, mutexName);
            acquiredWhileOwnerAlive = probe.WaitOne(0);
        });
        probeThread.Start();
        probeThread.Join();

        Assert.False(acquiredWhileOwnerAlive);
    }
}
