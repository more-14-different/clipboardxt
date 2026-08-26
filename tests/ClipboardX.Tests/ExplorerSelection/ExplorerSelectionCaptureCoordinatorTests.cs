using ClipboardManager.Services;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class ExplorerSelectionCaptureCoordinatorTests
{
    [Fact]
    public void Capture_DesktopHostUsesDesktopStrategyOnly()
    {
        var coordinator = new ExplorerSelectionCaptureCoordinator(
            () => [@"C:\desktop.txt"],
            _ => throw new InvalidOperationException("Explorer automation must not run"),
            _ => throw new InvalidOperationException("clipboard fallback must not run"));

        var result = coordinator.Capture(new IntPtr(123), isDesktopHost: true);

        Assert.Equal([@"C:\desktop.txt"], result);
    }

    [Fact]
    public void Capture_ExplorerAutomationResultWinsWithoutClipboardFallback()
    {
        var coordinator = new ExplorerSelectionCaptureCoordinator(
            () => throw new InvalidOperationException("desktop strategy must not run"),
            _ => [@"C:\explorer.txt"],
            _ => throw new InvalidOperationException("clipboard fallback must not run"));

        var result = coordinator.Capture(new IntPtr(456), isDesktopHost: false);

        Assert.Equal([@"C:\explorer.txt"], result);
    }

    [Fact]
    public void Capture_EmptyExplorerAutomationResultUsesClipboardFallback()
    {
        var coordinator = new ExplorerSelectionCaptureCoordinator(
            () => throw new InvalidOperationException("desktop strategy must not run"),
            _ => [],
            _ => [@"C:\fallback.txt"]);

        var result = coordinator.Capture(new IntPtr(789), isDesktopHost: false);

        Assert.Equal([@"C:\fallback.txt"], result);
    }

    [Fact]
    public void Capture_ZeroRootReturnsEmptyWithoutInvokingReaders()
    {
        var coordinator = new ExplorerSelectionCaptureCoordinator(
            () => throw new InvalidOperationException("desktop strategy must not run"),
            _ => throw new InvalidOperationException("Explorer automation must not run"),
            _ => throw new InvalidOperationException("clipboard fallback must not run"));

        var result = coordinator.Capture(IntPtr.Zero, isDesktopHost: false);

        Assert.Empty(result);
    }
}
