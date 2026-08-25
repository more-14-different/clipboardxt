using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class CyclicMenuNavigatorTests
{
    [Fact]
    public void Add_SelectsFirstItemByDefault()
    {
        var navigator = new CyclicMenuNavigator<string>();

        navigator.Add("first");
        navigator.Add("second");

        Assert.True(navigator.TryGetSelected(out var selected));
        Assert.Equal("first", selected);
        Assert.True(navigator.IsSelected(0));
    }

    [Theory]
    [InlineData(1, "second")]
    [InlineData(-1, "third")]
    [InlineData(4, "second")]
    [InlineData(-4, "third")]
    public void Move_WrapsInBothDirections(int delta, string expected)
    {
        var navigator = CreateNavigator();

        Assert.True(navigator.Move(delta));

        Assert.True(navigator.TryGetSelected(out var selected));
        Assert.Equal(expected, selected);
    }

    [Fact]
    public void Clear_RemovesItemsAndResetsSelection()
    {
        var navigator = CreateNavigator();
        navigator.Move(1);

        navigator.Clear();

        Assert.Equal(0, navigator.Count);
        Assert.Equal(0, navigator.SelectedIndex);
        Assert.False(navigator.Move(1));
        Assert.False(navigator.TryGetSelected(out _));
    }

    private static CyclicMenuNavigator<string> CreateNavigator()
    {
        var navigator = new CyclicMenuNavigator<string>();
        navigator.Add("first");
        navigator.Add("second");
        navigator.Add("third");
        return navigator;
    }
}
