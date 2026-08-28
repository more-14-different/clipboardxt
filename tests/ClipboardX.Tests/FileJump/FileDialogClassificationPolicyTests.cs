using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileDialogClassificationPolicyTests
{
    private readonly FileDialogClassificationPolicy _policy = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsEligibleForPassivePicker_RejectsUntitledDialogs(string? title)
    {
        Assert.False(_policy.IsEligibleForPassivePicker(title));
    }

    [Theory]
    [InlineData("打开")]
    [InlineData("Save As")]
    [InlineData("自定义文件窗口")]
    public void IsEligibleForPassivePicker_AcceptsAnyNonEmptyTitle(string title)
    {
        Assert.True(_policy.IsEligibleForPassivePicker(title));
    }

    [Theory]
    [InlineData("打开文件 - 安全警告")]
    [InlineData("Open File - Security Warning")]
    [InlineData("Save Changes?")]
    [InlineData("是否保存更改")]
    public void IsKnownNonFileDialogTitle_RejectsConfirmationDialogs(string title)
    {
        Assert.True(_policy.IsKnownNonFileDialogTitle(title));
        Assert.False(_policy.IsFileDialogTitle(title));
    }

    [Theory]
    [InlineData("打开文件")]
    [InlineData("另存为")]
    [InlineData("OPEN FILE")]
    [InlineData("Save As")]
    [InlineData("Browse for Folder")]
    public void IsFileDialogTitle_RecognizesLocalizedOpenSaveBrowseTitles(string title)
    {
        Assert.True(_policy.IsFileDialogTitle(title));
    }

    [Theory]
    [InlineData("wps")]
    [InlineData("et")]
    [InlineData("wpp")]
    [InlineData("pdf")]
    [InlineData("ksolaunch")]
    public void IsWpsSuiteExecutable_RecognizesEstablishedExecutableFamilies(string executable)
    {
        Assert.True(_policy.IsWpsSuiteExecutable(executable));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_RejectsNonWpsProcess()
    {
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "notepad", "#32770", "打开", () => true));
    }

    [Theory]
    [InlineData("#32770", "", false)]
    [InlineData("Other", "打开工作簿", false)]
    [InlineData("Qt5152QWindowIcon", "保存", false)]
    [InlineData("Qt5152QWindowIcon", "", true)]
    public void IsWpsSuiteFileDialog_RecognizesExistingWpsBranches(
        string className,
        string title,
        bool hasOwner)
    {
        Assert.True(_policy.IsWpsSuiteFileDialog("wps", className, title, () => hasOwner));
    }

    [Theory]
    [InlineData("Qt5152QWindowIcon", "", false)]
    [InlineData("Other", "", true)]
    [InlineData("Other", "主页", true)]
    public void IsWpsSuiteFileDialog_RejectsWpsMainOrUnrelatedWindows(
        string className,
        string title,
        bool hasOwner)
    {
        Assert.False(_policy.IsWpsSuiteFileDialog("wps", className, title, () => hasOwner));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_DoesNotReadOwnerOutsideEmptyQtFallback()
    {
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "", () => throw new InvalidOperationException()));
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "Other", "打开工作簿", () => throw new InvalidOperationException()));
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", "Other", "主页", () => throw new InvalidOperationException()));
    }

    [Fact]
    public void ShouldExcludeIdmMainWindow_RejectsOnlyOwnerlessNonDialogShell()
    {
        Assert.True(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: false, "IDM"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: true, "IDM"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: false, "Open File"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("other", hasOwner: false, "IDM"));
    }
}
