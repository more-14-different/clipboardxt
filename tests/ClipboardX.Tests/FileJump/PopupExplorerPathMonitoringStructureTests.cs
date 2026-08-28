using System.IO;

namespace ClipboardX.Tests;

public sealed class PopupExplorerPathMonitoringStructureTests
{
    [Fact]
    public void ExternalRefresh_OwnsCandidateRefreshWithoutPollMechanics()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "Popup",
            "PopupWindow.FileJumpExternalRefresh.cs"));

        Assert.DoesNotContain("ExplorerPathPollTick", source);
        Assert.DoesNotContain("TryGetFolderForWindow(poll.TargetHwnd, fresh: true)", source);
        Assert.DoesNotContain("TimeSpan.FromMilliseconds(600)", source);
        Assert.DoesNotContain("StartExplorerPathMonitoring", source);
        Assert.Contains("RefreshPickerCandidatesFromExternalManagers", source);
    }

    [Fact]
    public void ExplorerPathMonitoring_DelegatesMechanicsToCoordinator()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "Popup",
            "PopupWindow.ExplorerPathMonitoring.cs"));

        Assert.DoesNotContain("TryGetFolderForWindow", source);
        Assert.DoesNotContain("TimeSpan.FromMilliseconds(600)", source);
        Assert.Contains("_explorerPathPollCoordinator", source);
        Assert.Contains("_explorerNavigationHints.Start", source);
        Assert.Contains("ExplorerPathReadTrigger.NavigationHint", source);
        Assert.Contains("_explorerNavigationHints.Stop", source);
        Assert.DoesNotContain("TryGetFolderForWindow", source);
    }

    [Fact]
    public void PopupState_DoesNotOwnLegacyExplorerPollTimerOrTracker()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "Popup",
            "PopupWindow.State.cs"));

        Assert.DoesNotContain("_explorerPathPollTimer", source);
        Assert.DoesNotContain("ExplorerPathPollTracker", source);
        Assert.Contains("ExplorerPathPollCoordinator", source);
        Assert.Contains("IExplorerNavigationHintSource _explorerNavigationHints", source);
    }

    [Fact]
    public void Cleanup_DisposesHintSourceBeforePollCoordinator()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "Popup",
            "PopupWindow.SettingsCleanup.cs"));

        var hintDispose = source.IndexOf("_explorerNavigationHints.Dispose()", StringComparison.Ordinal);
        var pollDispose = source.IndexOf("_explorerPathPollCoordinator.Dispose()", StringComparison.Ordinal);
        Assert.True(hintDispose >= 0);
        Assert.True(pollDispose > hintDispose);
    }

    [Fact]
    public void AutoSync_DelegatesExplorerFolderReadsToBackgroundResolver()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "Popup",
            "PopupWindow.FileJumpAutoSync.cs"));

        Assert.DoesNotContain("TryGetFolderForWindow", source);
        Assert.Contains("_fileJumpExternalFolderResolver.Resolve", source);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
