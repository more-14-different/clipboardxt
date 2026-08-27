using System.IO;

namespace ClipboardX.Tests;

public sealed class PopupFileJumpCollectionCoordinationStructureTests
{
    [Fact]
    public void HotkeyAndAutoOpen_DelegateCollectionToCoordinator()
    {
        var hotkey = ReadPopupSource("PopupWindow.FileJumpHotkey.cs");
        var autoOpen = ReadPopupSource("PopupWindow.FileJumpAutoOpen.cs");

        Assert.Contains("_fileJumpCandidateCollection.TryStart", hotkey);
        Assert.Contains("_fileJumpCandidateCollection.TryStart", autoOpen);
        Assert.Contains("_fileJumpCandidateCollection.TryScheduleDeferredFull", hotkey);
        Assert.Contains("_fileJumpCandidateCollection.TryScheduleDeferredFull", autoOpen);
        Assert.DoesNotContain("void StaCollect", hotkey);
        Assert.DoesNotContain("void StaCollect", autoOpen);
        Assert.DoesNotContain("FileManagerPathCollector.CollectCandidates", hotkey);
        Assert.DoesNotContain("FileManagerPathCollector.CollectCandidates", autoOpen);
    }

    [Fact]
    public void PopupState_NoLongerOwnsCollectionTrackersOrLegacyFullCollectPartial()
    {
        var state = ReadPopupSource("PopupWindow.State.cs");

        Assert.DoesNotContain("_fileJumpHotkeyCollect", state);
        Assert.DoesNotContain("_fileJumpAutoForegroundCollect", state);
        Assert.Contains("FileJumpCandidateCollectionCoordinator", state);
        Assert.False(File.Exists(PopupPath("PopupWindow.FileJumpFullCollect.cs")));
    }

    [Fact]
    public void CleanupAndExternalRefresh_OwnTheirApprovedCoordinatorBoundary()
    {
        var cleanup = ReadPopupSource("PopupWindow.SettingsCleanup.cs");
        var externalRefresh = ReadPopupSource("PopupWindow.FileJumpExternalRefresh.cs");

        Assert.Contains("_fileJumpCandidateCollection.Stop()", cleanup);
        Assert.Contains("private void TryJumpFileDialogRefreshPickerIfOpen", externalRefresh);
        Assert.Contains("ApplyDeferredFileJumpCandidates", externalRefresh);
    }

    private static string ReadPopupSource(string fileName) =>
        File.ReadAllText(PopupPath(fileName)).ReplaceLineEndings("\n");

    private static string PopupPath(string fileName) => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Presentation", "Popup",
        fileName);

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
