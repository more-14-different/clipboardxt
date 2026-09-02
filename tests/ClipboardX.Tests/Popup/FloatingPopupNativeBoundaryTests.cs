using ClipboardManager;

namespace ClipboardX.Tests.Popup;

public sealed class FloatingPopupNativeBoundaryTests
{
    [Fact]
    public void ContainsRoot_RecognizesRegisteredPopupRoot()
    {
        var popupRoot = new IntPtr(0x220);

        Assert.True(FloatingPopupNativeBoundary.ContainsRoot(
            [new IntPtr(0x110), popupRoot],
            popupRoot));
    }

    [Fact]
    public void ContainsRoot_RejectsExternalAndNullWindows()
    {
        IReadOnlyList<IntPtr> popupRoots = [new IntPtr(0x110), new IntPtr(0x220)];

        Assert.False(FloatingPopupNativeBoundary.ContainsRoot(popupRoots, new IntPtr(0x330)));
        Assert.False(FloatingPopupNativeBoundary.ContainsRoot(popupRoots, IntPtr.Zero));
    }
}
