using System.IO;

namespace ClipboardX.Tests;

public sealed class FileJumpAutomaticNavigationStructureTests
{
    [Theory]
    [InlineData("PopupWindow.FileJumpAutoOpen.cs")]
    [InlineData("PopupWindow.FileJumpAutoNavigate.cs")]
    [InlineData("PopupWindow.FileJumpAutoSync.cs")]
    [InlineData("PopupWindow.FileJumpClickAutoNavigate.cs")]
    public void UnattendedPopupNavigation_DisablesKeyboardFallback(string fileName)
    {
        Assert.Contains("allowKeyboardFallback: false", ReadPopupSource(fileName));
    }

    [Fact]
    public void StickyPickerRefresh_DisablesKeyboardFallback()
    {
        var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker",
                "FileDialogJumpPickerWindow.RefreshNavigation.cs"))
            .ReplaceLineEndings("\n");

        var start = source.IndexOf("public void NavigateKeepOpenToPath", StringComparison.Ordinal);
        var end = source.IndexOf("private void CommitAndClose", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.Contains("CommitNavigateKeepOpen(path, allowKeyboardFallback: false)", source[start..end]);
    }

    [Fact]
    public void ManualHotkeyAndPickerNavigation_KeepKeyboardFallbackEnabled()
    {
        var hotkey = ReadPopupSource("PopupWindow.FileJumpHotkey.cs");
        var picker = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker",
                "FileDialogJumpPickerWindow.RefreshNavigation.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("allowKeyboardFallback: true", hotkey);
        Assert.Contains("bool allowKeyboardFallback = true", picker);
        Assert.Contains("AllowKeyboardFallback: allowKeyboardFallback", picker);
    }

    private static string ReadPopupSource(string fileName) =>
        File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "ClipboardX.Windows", "Presentation", "Popup", fileName))
            .ReplaceLineEndings("\n");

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
