using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExternalEditorLauncherTests
{
    [Fact]
    public void ResolveZedPath_ReturnsNonEmptyPath()
    {
        var zed = ExternalEditorLauncher.ResolveZedPath();
        Assert.False(string.IsNullOrWhiteSpace(zed));
        // If E:\Text_editor\Zed\Zed.exe exists, it must return that exact GUI executable
        if (File.Exists(@"E:\Text_editor\Zed\Zed.exe"))
        {
            Assert.Equal(@"E:\Text_editor\Zed\Zed.exe", zed);
        }
    }

    [Fact]
    public void ResolveRioPath_IfScoopShimExists_ReturnsIt()
    {
        if (File.Exists(@"E:\Scoop\shims\rio.exe"))
        {
            var rio = ExternalEditorLauncher.ResolveRioPath();
            Assert.Equal(@"E:\Scoop\shims\rio.exe", rio);
        }
    }

    [Fact]
    public void ResolveGhosttyPath_IfGhosttyIsOnPath_ReturnsIt()
    {
        var expected = ExternalEditorLauncher.ProbePath("ghostty.exe");
        if (!string.IsNullOrEmpty(expected))
        {
            var ghostty = ExternalEditorLauncher.ResolveGhosttyPath();
            Assert.False(string.IsNullOrEmpty(ghostty));
            Assert.True(File.Exists(ghostty));
        }
    }

    [Fact]
    public void ResolveWindowsTerminalPath_MatchesPathProbe()
    {
        Assert.Equal(
            ExternalEditorLauncher.ProbePath("wt.exe"),
            ExternalEditorLauncher.ResolveWindowsTerminalPath(),
            ignoreCase: true);
    }

    [Fact]
    public void ResolveHelixPath_ReturnsNonEmpty()
    {
        var hx = ExternalEditorLauncher.ResolveHelixPath();
        Assert.False(string.IsNullOrWhiteSpace(hx));
    }

    [Fact]
    public void OpenTerminalBatch_WithNullOrEmpty_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(null!, "codext resume"));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch([], "codext resume"));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(["C:\\Windows"], ""));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(["C:\\Windows"], "   "));
    }

    [Fact]
    public void OpenWithRio_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithRio(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithRio([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithRio([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio([nonExistent], elevated: true));
    }

    [Fact]
    public void ExplicitTerminalLaunchers_WithNullOrEmptyOrNonExistent_ReturnFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithGhostty(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithGhostty([], elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal([], elevated: true));

        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithGhostty([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithCodexResume_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithAgy_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithAgy(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithHelix_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithHelix((IReadOnlyList<string>)null!));
        Assert.False(ExternalEditorLauncher.OpenWithHelix([]));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithHelix([nonExistent]));
    }

    [Fact]
    public void OpenWithZed_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithZed((IReadOnlyList<string>)null!));
        Assert.False(ExternalEditorLauncher.OpenWithZed([]));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithZed([nonExistent]));
    }
}
