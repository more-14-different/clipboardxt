using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileDialogWindowResolverTests
{
    [Fact]
    public void Resolve_ReturnsStartingWindow_WhenItIsLikelyDialog()
    {
        var dialog = Hwnd(10);
        var resolver = CreateResolver(isLikelyFileDialog: hwnd => hwnd == dialog);

        var result = resolver.Resolve(dialog);

        Assert.Equal(dialog, result);
    }

    [Fact]
    public void Resolve_WalksParentChainToLikelyDialog()
    {
        var parents = new Dictionary<IntPtr, IntPtr>
        {
            [Hwnd(1)] = Hwnd(2),
            [Hwnd(2)] = Hwnd(3),
        };
        var resolver = CreateResolver(
            isLikelyFileDialog: hwnd => hwnd == Hwnd(3),
            getParent: hwnd => parents.GetValueOrDefault(hwnd));

        var result = resolver.Resolve(Hwnd(1));

        Assert.Equal(Hwnd(3), result);
    }

    [Fact]
    public void Resolve_UsesRootActivePopupAfterParentChain()
    {
        var resolver = CreateResolver(
            isLikelyFileDialog: hwnd => hwnd == Hwnd(20),
            getRoot: _ => Hwnd(10),
            getLastActivePopup: hwnd => hwnd == Hwnd(10) ? Hwnd(20) : hwnd);

        var result = resolver.Resolve(Hwnd(1));

        Assert.Equal(Hwnd(20), result);
    }

    [Fact]
    public void Resolve_ReturnsZeroForInvalidStartingWindow()
    {
        var classificationCalls = 0;
        var resolver = CreateResolver(
            isLikelyFileDialog: _ =>
            {
                classificationCalls++;
                return true;
            },
            isWindow: _ => false);

        var result = resolver.Resolve(Hwnd(1));

        Assert.Equal(IntPtr.Zero, result);
        Assert.Equal(0, classificationCalls);
    }

    [Fact]
    public void Resolve_StopsCyclicParentWalkAfterSixtyFourNodes()
    {
        var parentCalls = 0;
        var resolver = CreateResolver(
            isLikelyFileDialog: _ => false,
            getParent: hwnd =>
            {
                parentCalls++;
                return hwnd;
            });

        var result = resolver.Resolve(Hwnd(1));

        Assert.Equal(IntPtr.Zero, result);
        Assert.Equal(64, parentCalls);
    }

    [Fact]
    public void QuickMayBeUnderFileDialog_RecognizesCommonDialogInParentChain()
    {
        var resolver = CreateResolver(
            isLikelyFileDialog: _ => throw new InvalidOperationException(),
            getParent: hwnd => hwnd == Hwnd(1) ? Hwnd(2) : Hwnd(3),
            getWindowClassName: hwnd => hwnd == Hwnd(3) ? "#32770" : "Child");

        var result = resolver.QuickMayBeUnderFileDialog(Hwnd(1));

        Assert.True(result);
    }

    [Fact]
    public void QuickMayBeUnderFileDialog_RecognizesRootActivePopup()
    {
        var resolver = CreateResolver(
            isLikelyFileDialog: _ => throw new InvalidOperationException(),
            getRoot: _ => Hwnd(10),
            getLastActivePopup: _ => Hwnd(20),
            getWindowClassName: hwnd => hwnd == Hwnd(20) ? "#32770" : "Other");

        var result = resolver.QuickMayBeUnderFileDialog(Hwnd(1));

        Assert.True(result);
    }

    [Fact]
    public void QuickMayBeUnderFileDialog_DoesNotInvokeFullClassification()
    {
        var resolver = CreateResolver(
            isLikelyFileDialog: _ => throw new InvalidOperationException("expensive path"),
            getWindowClassName: _ => "Other");

        var result = resolver.QuickMayBeUnderFileDialog(Hwnd(1));

        Assert.False(result);
    }

    [Fact]
    public void QuickMayBeUnderFileDialog_StopsBeforeFifteenthParent()
    {
        var resolver = CreateResolver(
            isLikelyFileDialog: _ => throw new InvalidOperationException(),
            getParent: hwnd => Hwnd(hwnd.ToInt32() + 1),
            getWindowClassName: hwnd => hwnd == Hwnd(15) ? "#32770" : "Child");

        var result = resolver.QuickMayBeUnderFileDialog(Hwnd(1));

        Assert.False(result);
    }

    private static FileDialogWindowResolver CreateResolver(
        Func<IntPtr, bool> isLikelyFileDialog,
        Func<IntPtr, bool>? isWindow = null,
        Func<IntPtr, IntPtr>? getParent = null,
        Func<IntPtr, IntPtr>? getRoot = null,
        Func<IntPtr, IntPtr>? getLastActivePopup = null,
        Func<IntPtr, string>? getWindowClassName = null)
    {
        return new FileDialogWindowResolver(
            isLikelyFileDialog,
            isWindow ?? (hwnd => hwnd != IntPtr.Zero),
            getParent ?? (_ => IntPtr.Zero),
            getRoot ?? (_ => IntPtr.Zero),
            getLastActivePopup ?? (hwnd => hwnd),
            getWindowClassName ?? (_ => "Other"));
    }

    private static IntPtr Hwnd(int value) => new(value);
}
