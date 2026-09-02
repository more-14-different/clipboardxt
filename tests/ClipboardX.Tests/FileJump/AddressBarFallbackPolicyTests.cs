using ClipboardManager;
using System.IO;

namespace ClipboardX.Tests;

public sealed class AddressBarFallbackPolicyTests
{
    [Theory]
    [InlineData(true, "Edit", 20, 40, 400, true)]
    [InlineData(false, "Edit", 20, 40, 400, false)]
    [InlineData(true, "Button", 20, 40, 400, false)]
    [InlineData(true, "Edit", 200, 220, 400, false)]
    [InlineData(true, "ComboBox", 199, 219, 400, true)]
    [InlineData(true, "DirectUIHWND", 200, 220, 400, false)]
    public void IsSafeFocus_RequiresDialogEditableControlInUpperRegion(
        bool belongsToDialog,
        string className,
        int focusTop,
        int focusBottom,
        int dialogHeight,
        bool expected)
    {
        Assert.Equal(
            expected,
            AddressBarFallbackPolicy.IsSafeFocus(
                belongsToDialog,
                className,
                focusTop,
                focusBottom,
                dialogTop: 0,
                dialogBottom: dialogHeight));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void IsSafeFocus_RejectsNonPositiveDialogHeight(int dialogHeight)
    {
        Assert.False(AddressBarFallbackPolicy.IsSafeFocus(
            belongsToDialog: true,
            className: "Edit",
            focusTop: 0,
            focusBottom: 1,
            dialogTop: 0,
            dialogBottom: dialogHeight));
    }

    [Theory]
    [InlineData(-1, 20)]
    [InlineData(20, 401)]
    [InlineData(-1, 401)]
    public void IsSafeFocus_RejectsControlsOutsideTheDialogBounds(int focusTop, int focusBottom)
    {
        Assert.False(AddressBarFallbackPolicy.IsSafeFocus(
            belongsToDialog: true,
            className: "Edit",
            focusTop,
            focusBottom,
            dialogTop: 0,
            dialogBottom: 400));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void CanSendKeyboardInput_RequiresSuccessfulActivationAndTargetForeground(
        bool activationSucceeded,
        bool foregroundRootMatchesTarget,
        bool expected)
    {
        Assert.Equal(expected, AddressBarFallbackPolicy.CanSendKeyboardInput(
            activationSucceeded,
            foregroundRootMatchesTarget));
    }

    [Theory]
    [InlineData(42, 42, true)]
    [InlineData(42, 43, false)]
    [InlineData(0, 42, false)]
    public void IsExpectedAddressFocus_RejectsSameRootFocusDrift(
        long expectedFocus,
        long currentFocus,
        bool expected)
    {
        Assert.Equal(expected, AddressBarFallbackPolicy.IsExpectedAddressFocus(
            (IntPtr)expectedFocus,
            (IntPtr)currentFocus));
    }

    [Fact]
    public void IsSafeFocus_UsesLongArithmeticForExtremeCoordinates()
    {
        Assert.False(AddressBarFallbackPolicy.IsSafeFocus(
            belongsToDialog: true,
            className: "Edit",
            focusTop: 0,
            focusBottom: int.MaxValue - 1,
            dialogTop: int.MinValue,
            dialogBottom: int.MaxValue));
    }

    [Fact]
    public void ReBarF4_ValidatesFocusedControlBeforeWritingPathOrPressingEnter()
    {
        var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "ClipboardX.Windows", "Features", "FileJump",
                "FileDialogJumpHelper.Navigation.Standard.cs"))
            .ReplaceLineEndings("\n");
        var start = source.IndexOf("private static bool TryNavigateReBarF4AddressEdit(", StringComparison.Ordinal);
        var end = source.IndexOf("private static IntPtr FindFirstHwndByClass(", start, StringComparison.Ordinal);

        Assert.True(start >= 0 && end > start);
        var rebarMethod = source[start..end];
        var gate = rebarMethod.IndexOf("IsSafeAddressControl(dialogHwnd, focused, className)", StringComparison.Ordinal);
        var writeAndEnter = rebarMethod.IndexOf("TryWpsFillEditWithFolderAndEnter", StringComparison.Ordinal);

        Assert.True(gate >= 0 && gate < writeAndEnter,
            "The ReBar/F4 path must validate root, class and geometry before it writes a path or presses Enter.");
        Assert.Contains("TryWpsFillEditWithFolderAndEnter(dialogHwnd, focused, folderWithSlash)", rebarMethod);
        Assert.Contains("TrySetWin32EditTextWithReadback", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Win32EditFallbacks_RestoreOldTextFromFinally()
    {
        var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "ClipboardX.Windows", "Features", "FileJump",
                "FileDialogJumpHelper.Navigation.Standard.cs"))
            .ReplaceLineEndings("\n");
        var sysListStart = source.IndexOf("private static bool TryNavigateSysListViewStyle(", StringComparison.Ordinal);
        var sysListEnd = source.IndexOf("private static IntPtr FindFirstEditControl(", sysListStart, StringComparison.Ordinal);

        Assert.True(sysListStart >= 0 && sysListEnd > sysListStart);
        var sysListMethod = source[sysListStart..sysListEnd];
        Assert.Contains("TrySetWin32EditTextWithReadback(edit, folderWithSlash)", sysListMethod);
        Assert.Contains("finally", sysListMethod);
        Assert.Contains("TrySetWin32EditTextWithReadback(edit, oldText)", sysListMethod);

        var wpsSource = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "src", "ClipboardX.Windows", "Features", "FileJump",
                "FileDialogJumpHelper.Navigation.Wps.cs"))
            .ReplaceLineEndings("\n");
        var wpsStart = wpsSource.IndexOf("private static bool TryWpsFillEditWithFolderAndEnter(", StringComparison.Ordinal);
        var wpsEnd = wpsSource.IndexOf("private static bool TryWpsSetPathViaValuePattern(", wpsStart, StringComparison.Ordinal);

        Assert.True(wpsStart >= 0 && wpsEnd > wpsStart);
        var wpsMethod = wpsSource[wpsStart..wpsEnd];
        Assert.Contains("finally", wpsMethod);
        Assert.Contains("TrySetWin32EditTextWithReadback(hwnd, oldText)", wpsMethod);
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
