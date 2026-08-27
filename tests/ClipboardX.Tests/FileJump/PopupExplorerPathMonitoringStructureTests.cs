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
