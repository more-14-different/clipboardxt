using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class AddressBarFallbackPolicyTests
{
    [Theory]
    [InlineData(true, "Edit", 20, 400, true)]
    [InlineData(false, "Edit", 20, 400, false)]
    [InlineData(true, "Button", 20, 400, false)]
    [InlineData(true, "Edit", 300, 400, false)]
    [InlineData(true, "ComboBox", 219, 400, true)]
    [InlineData(true, "DirectUIHWND", 220, 400, false)]
    public void IsSafeFocus_RequiresDialogEditableControlInUpperRegion(
        bool belongsToDialog,
        string className,
        int focusTop,
        int dialogHeight,
        bool expected)
    {
        Assert.Equal(
            expected,
            AddressBarFallbackPolicy.IsSafeFocus(
                belongsToDialog,
                className,
                focusTop,
                dialogTop: 0,
                dialogHeight));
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
            dialogTop: 0,
            dialogHeight));
    }
}
