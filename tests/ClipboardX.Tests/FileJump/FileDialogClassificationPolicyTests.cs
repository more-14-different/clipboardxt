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
            "notepad", "#32770", "打开",
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_RejectsBareCommonConfirmationDialog()
    {
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "保存更改?",
            hasOwner: () => true,
            getDescendantClassSummary: () => Summary(),
            getWindowShape: () => new WpsWindowShape(true, true, 600, 400)));
    }

    [Theory]
    [InlineData(false, true, 600, 400)]
    [InlineData(true, false, 600, 400)]
    [InlineData(true, true, 359, 400)]
    [InlineData(true, true, 600, 239)]
    public void IsWpsSuiteFileDialog_RejectsInvalidQtShape(
        bool visible, bool enabled, int width, int height)
    {
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", "Qt5152QWindowIcon", "", () => true, () => Summary(),
            () => new WpsWindowShape(visible, enabled, width, height)));
    }

    [Theory]
    [InlineData("ToolSaveBits")]
    [InlineData("QtToolSaveBitsWindow")]
    public void IsWpsSuiteFileDialog_RejectsToolSaveBitsQtAuxiliaryWindows(string className)
    {
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", className, "", () => true, () => Summary(),
            () => new WpsWindowShape(true, true, 600, 400)));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_AcceptsFileDialogTitleOrFileDialogishCommonDialog()
    {
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "打开文件", () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "", () => throw new InvalidOperationException(),
            () => Summary("DirectUIHWND", "ToolbarWindow32", "Edit"),
            () => throw new InvalidOperationException()));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_AcceptsValidOwnerBackedEmptyQtDialog()
    {
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "Qt5152QWindowIcon", "", () => true, () => Summary(),
            () => new WpsWindowShape(true, true, 360, 240)));
    }

    [Theory]
    [InlineData("Open File")]
    [InlineData("Save As")]
    public void IsWpsSuiteFileDialog_AcceptsValidQtEnglishFileDialogTitle(string title)
    {
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "Qt5152QWindowIcon", title,
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => new WpsWindowShape(true, true, 600, 400)));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_EvaluatesDelegatesOnlyForApplicableBranches()
    {
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "打开文件", () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "Other", "打开工作簿", () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", "Other", "主页", () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException(),
            () => throw new InvalidOperationException()));
    }

    [Fact]
    public void IsWpsSuiteFileDialog_RequiresStructuredChildrenForUntitledCommonDialog()
    {
        Assert.False(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "", () => throw new InvalidOperationException(),
            () => Summary("Edit"),
            () => throw new InvalidOperationException()));
        Assert.True(_policy.IsWpsSuiteFileDialog(
            "wps", "#32770", "", () => throw new InvalidOperationException(),
            () => Summary("SysListView32", "ToolbarWindow32", "Edit"),
            () => throw new InvalidOperationException()));
    }

    [Fact]
    public void ShouldExcludeIdmMainWindow_RejectsOnlyOwnerlessNonDialogShell()
    {
        Assert.True(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: false, "IDM"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: true, "IDM"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("idman", hasOwner: false, "Open File"));
        Assert.False(_policy.ShouldExcludeIdmMainWindow("other", hasOwner: false, "IDM"));
    }

    private static FileDialogClassSummary Summary(params string[] classNames)
    {
        var summary = new FileDialogClassSummary();
        foreach (var className in classNames)
            summary.Observe(className);
        return summary;
    }
}
