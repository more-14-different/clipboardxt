using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindNavigationRepeatTests
{
    [Theory]
    [InlineData(-1, 250)]
    [InlineData(0, 250)]
    [InlineData(1, 500)]
    [InlineData(2, 750)]
    [InlineData(3, 1000)]
    [InlineData(4, 1000)]
    public void InitialDelay_ClampsAndMapsWindowsSetting(int setting, int expectedMilliseconds)
    {
        var delay = ExplorerQuickFindController.GetVerticalNavigationInitialRepeatDelay(setting);

        Assert.Equal(expectedMilliseconds, delay.TotalMilliseconds);
    }

    [Fact]
    public void RepeatInterval_GetsShorterAsWindowsSpeedIncreases()
    {
        var slow = ExplorerQuickFindController.GetVerticalNavigationRepeatInterval(0);
        var medium = ExplorerQuickFindController.GetVerticalNavigationRepeatInterval(15);
        var fast = ExplorerQuickFindController.GetVerticalNavigationRepeatInterval(31);

        Assert.True(slow > medium);
        Assert.True(medium > fast);
        Assert.Equal(400, slow.TotalMilliseconds);
        Assert.InRange(fast.TotalMilliseconds, 33, 34);
    }
}
