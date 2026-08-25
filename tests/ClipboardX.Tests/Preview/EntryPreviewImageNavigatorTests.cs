using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class EntryPreviewImageNavigatorTests
{
    [Fact]
    public void SelectSource_SameSourceKeepsPositionAndDifferentSourceResetsIt()
    {
        var navigator = new EntryPreviewImageNavigator();
        var first = new ClipboardEntry();
        var second = new ClipboardEntry();
        navigator.SelectSource(first);
        navigator.SetImageCount(3);
        Assert.True(navigator.TryMove(1));

        navigator.SelectSource(first);

        Assert.Equal(1, navigator.CurrentIndex);
        Assert.Equal(3, navigator.ImageCount);

        navigator.SelectSource(second);

        Assert.Equal(0, navigator.CurrentIndex);
        Assert.Equal(0, navigator.ImageCount);
        Assert.False(navigator.CanNavigate);
    }

    [Fact]
    public void TryMove_WrapsInBothDirections()
    {
        var navigator = new EntryPreviewImageNavigator();
        navigator.SelectSource(new ClipboardEntry());
        navigator.SetImageCount(3);

        Assert.True(navigator.TryMove(-1));
        Assert.Equal(2, navigator.CurrentIndex);

        Assert.True(navigator.TryMove(1));
        Assert.Equal(0, navigator.CurrentIndex);
    }

    [Fact]
    public void SetImageCount_NormalizesExistingPositionWhenCollectionShrinks()
    {
        var navigator = new EntryPreviewImageNavigator();
        navigator.SelectSource(new ClipboardEntry());
        navigator.SetImageCount(3);
        navigator.TryMove(-1);

        navigator.SetImageCount(2);

        Assert.Equal(0, navigator.CurrentIndex);
        Assert.Equal(2, navigator.ImageCount);
        Assert.True(navigator.CanNavigate);
    }

    [Fact]
    public void TryMove_WithFewerThanTwoImages_DoesNotChangePosition()
    {
        var navigator = new EntryPreviewImageNavigator();
        navigator.SelectSource(new ClipboardEntry());
        navigator.SetImageCount(1);

        Assert.False(navigator.TryMove(1));
        Assert.Equal(0, navigator.CurrentIndex);
        Assert.False(navigator.CanNavigate);
    }

    [Fact]
    public void Clear_RemovesNavigationSnapshot()
    {
        var navigator = new EntryPreviewImageNavigator();
        navigator.SelectSource(new ClipboardEntry());
        navigator.SetImageCount(3);
        navigator.TryMove(1);

        navigator.Clear();

        Assert.Equal(0, navigator.CurrentIndex);
        Assert.Equal(0, navigator.ImageCount);
        Assert.False(navigator.CanNavigate);
    }
}
