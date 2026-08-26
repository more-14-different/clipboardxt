using ClipboardManager.Services;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class DesktopSelectionCaptureStrategyTests
{
    [Fact]
    public void Capture_AvailableEmptyNativeResultDoesNotInvokeLegacyOrClipboardFallback()
    {
        var strategy = new DesktopSelectionCaptureStrategy(
            () => ExplorerSelectionReadResult.Available([]),
            () => throw new InvalidOperationException("legacy reader must not run"),
            () => throw new InvalidOperationException("clipboard fallback must not run"));

        var paths = strategy.Capture();

        Assert.Empty(paths);
    }

    [Fact]
    public void Capture_AvailableNativePathsAreReturnedDirectly()
    {
        var strategy = new DesktopSelectionCaptureStrategy(
            () => ExplorerSelectionReadResult.Available([@"C:\selected.txt"]),
            () => throw new InvalidOperationException("legacy reader must not run"),
            () => throw new InvalidOperationException("clipboard fallback must not run"));

        var paths = strategy.Capture();

        Assert.Equal([@"C:\selected.txt"], paths);
    }

    [Fact]
    public void Capture_UnavailableNativeResultUsesLegacySelectionBeforeClipboard()
    {
        var strategy = new DesktopSelectionCaptureStrategy(
            ExplorerSelectionReadResult.Unavailable,
            () => [@"C:\legacy.txt"],
            () => throw new InvalidOperationException("clipboard fallback must not run"));

        var paths = strategy.Capture();

        Assert.Equal([@"C:\legacy.txt"], paths);
    }

    [Fact]
    public void Capture_UnavailableNativeAndEmptyLegacyResultUseClipboardFallback()
    {
        var strategy = new DesktopSelectionCaptureStrategy(
            ExplorerSelectionReadResult.Unavailable,
            () => [],
            () => [@"C:\clipboard.txt"]);

        var paths = strategy.Capture();

        Assert.Equal([@"C:\clipboard.txt"], paths);
    }
}
