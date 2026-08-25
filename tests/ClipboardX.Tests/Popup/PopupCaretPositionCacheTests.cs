using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PopupCaretPositionCacheTests
{
    [Fact]
    public void TryGet_ReturnsStoredPositionForSameWindowWithinAgeLimit()
    {
        var cache = new PopupCaretPositionCache();
        cache.Store((IntPtr)11, x: 120, y: 240, now: 1000);

        Assert.True(cache.TryGet((IntPtr)11, now: 2500, maxAgeMilliseconds: 30000, out var position));
        Assert.Equal(120, position.X);
        Assert.Equal(240, position.Y);
        Assert.Equal(1500, position.AgeMilliseconds);
    }

    [Fact]
    public void TryGet_RejectsDifferentWindow()
    {
        var cache = new PopupCaretPositionCache();
        cache.Store((IntPtr)11, x: 120, y: 240, now: 1000);

        Assert.False(cache.TryGet((IntPtr)12, now: 1200, maxAgeMilliseconds: 30000, out _));
    }

    [Fact]
    public void TryGet_RejectsExpiredPosition()
    {
        var cache = new PopupCaretPositionCache();
        cache.Store((IntPtr)11, x: 120, y: 240, now: 1000);

        Assert.True(cache.TryGet((IntPtr)11, now: 31000, maxAgeMilliseconds: 30000, out _));
        Assert.False(cache.TryGet((IntPtr)11, now: 31001, maxAgeMilliseconds: 30000, out _));
    }
}
