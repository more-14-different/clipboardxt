using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerShellWindowCatalogTests
{
    [Fact]
    public void GetEntries_ReusesFreshCacheWithinFifteenSeconds()
    {
        var now = 1_000L;
        var enumerateCount = 0;
        var catalog = new ExplorerShellWindowCatalog(
            () =>
            {
                enumerateCount++;
                return [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\One")];
            },
            () => now);

        var first = catalog.GetEntries(
            allowBlockingRefresh: true,
            allowStaleCache: false,
            out var firstCacheHit);
        now += 14_999;
        var second = catalog.GetEntries(
            allowBlockingRefresh: true,
            allowStaleCache: false,
            out var secondCacheHit);

        Assert.False(firstCacheHit);
        Assert.True(secondCacheHit);
        Assert.Equal(1, enumerateCount);
        Assert.Equal(first, second);
    }

    [Fact]
    public void GetEntries_AllowsSixtySecondStaleSnapshotForNonBlockingRead()
    {
        var now = 1_000L;
        var enumerateCount = 0;
        var catalog = new ExplorerShellWindowCatalog(
            () =>
            {
                enumerateCount++;
                return [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\One")];
            },
            () => now);
        catalog.GetEntries(true, false, out _);
        now += 30_000;

        var entries = catalog.GetEntries(
            allowBlockingRefresh: false,
            allowStaleCache: true,
            out var cacheHit);

        Assert.True(cacheHit);
        Assert.Single(entries);
        Assert.Equal(1, enumerateCount);
    }

    [Fact]
    public void GetEntries_WithoutCacheOrBlockingReturnsEmptySnapshot()
    {
        var enumerateCount = 0;
        var catalog = new ExplorerShellWindowCatalog(
            () =>
            {
                enumerateCount++;
                return [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\One")];
            },
            () => 1_000);

        var entries = catalog.GetEntries(
            allowBlockingRefresh: false,
            allowStaleCache: false,
            out var cacheHit);

        Assert.False(cacheHit);
        Assert.Empty(entries);
        Assert.Equal(0, enumerateCount);
    }

    [Fact]
    public void GetFreshEntries_BypassesAndDoesNotReplaceGeneralCache()
    {
        var now = 1_000L;
        var path = @"C:\Cached";
        var catalog = new ExplorerShellWindowCatalog(
            () => [new ExplorerShellWindowEntry(new IntPtr(42), path)],
            () => now);
        catalog.GetEntries(true, false, out _);
        path = @"D:\Fresh";

        var fresh = catalog.GetFreshEntries();
        var cached = catalog.GetEntries(true, false, out var cacheHit);

        Assert.Equal(@"D:\Fresh", Assert.Single(fresh).Path);
        Assert.True(cacheHit);
        Assert.Equal(@"C:\Cached", Assert.Single(cached).Path);
    }
}
