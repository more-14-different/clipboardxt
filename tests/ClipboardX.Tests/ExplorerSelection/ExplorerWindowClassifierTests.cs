using ClipboardManager.Services;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class ExplorerWindowClassifierTests
{
    [Theory]
    [InlineData("Progman")]
    [InlineData("progman")]
    [InlineData("WorkerW")]
    [InlineData("WORKERW")]
    public void IsDesktopHost_AcceptsDesktopWindowClasses(string windowClass)
    {
        Assert.True(ExplorerWindowClassifier.IsDesktopHost(windowClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CabinetWClass")]
    [InlineData("Shell_TrayWnd")]
    public void IsDesktopHost_RejectsNonDesktopWindowClasses(string? windowClass)
    {
        Assert.False(ExplorerWindowClassifier.IsDesktopHost(windowClass));
    }

    [Theory]
    [InlineData("CabinetWClass")]
    [InlineData("explorewclass")]
    [InlineData("Progman")]
    [InlineData("WORKERW")]
    public void IsExplorerHost_AcceptsExplorerAndDesktopWindowClasses(string windowClass)
    {
        Assert.True(ExplorerWindowClassifier.IsExplorerHost(windowClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Notepad")]
    public void IsExplorerHost_RejectsOtherWindowClasses(string? windowClass)
    {
        Assert.False(ExplorerWindowClassifier.IsExplorerHost(windowClass));
    }

    [Theory]
    [InlineData("EVERYTHING")]
    [InlineData("everything_(1.5a)")]
    [InlineData("EVERYTHING_(work)")]
    public void IsEverythingHost_AcceptsMainAndNamedInstanceWindowClasses(string windowClass)
    {
        Assert.True(ExplorerWindowClassifier.IsEverythingHost(windowClass));
        Assert.True(ExplorerWindowClassifier.IsFileSelectionHost(windowClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("EVERYTHING_TASKBAR_NOTIFICATION")]
    [InlineData("EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)")]
    [InlineData("Notepad")]
    public void IsEverythingHost_RejectsNonSearchWindows(string? windowClass)
    {
        Assert.False(ExplorerWindowClassifier.IsEverythingHost(windowClass));
    }
}
