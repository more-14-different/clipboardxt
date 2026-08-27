using System.IO;

namespace ClipboardX.Tests;

public sealed class PopupFileJumpPickerLifecycleStructureTests
{
    [Fact]
    public void PopupState_OwnsOnlyPickerOpenCoordinatorState()
    {
        var state = ReadPopupSource("PopupWindow.State.cs");

        Assert.DoesNotContain("_fileJumpPickerOpenInProgress", state);
        Assert.DoesNotContain("_fileJumpPickerSession", state);
        Assert.DoesNotContain("_fileJumpPickerOpenDelay", state);
        Assert.DoesNotContain("_fileJumpDelaySession", state);
        Assert.Contains("FileJumpPickerOpenCoordinator _fileJumpPickerOpen", state);
    }

    [Fact]
    public void PickerOwnership_IsSplitBetweenLifecycleAndTargetSelectionPartials()
    {
        Assert.False(File.Exists(PopupPath("PopupWindow.FileJumpPicker.cs")));
        Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpPickerLifecycle.cs")));
        Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpTargetSelection.cs")));

        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        Assert.Contains("TrySchedule", lifecycle);
        Assert.Contains("FileDialogJumpPickerWindow", lifecycle);
        Assert.Contains("picker.Show()", lifecycle);
        Assert.Contains("picker.Closed", lifecycle);
        Assert.Contains("_fileJumpPickerOpen.Close", lifecycle);

        var targetSelection = ReadPopupSource("PopupWindow.FileJumpTargetSelection.cs");
        Assert.Contains("ResolveFileJumpTargetHwndInternal", targetSelection);
        Assert.Contains("PreferCandidateIndex", targetSelection);
        Assert.DoesNotContain("FileDialogJumpPickerWindow", targetSelection);
        Assert.DoesNotContain("TrySchedule", targetSelection);
        Assert.DoesNotContain("DispatcherTimer", targetSelection);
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
