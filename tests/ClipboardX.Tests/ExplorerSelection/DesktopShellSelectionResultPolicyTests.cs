using ClipboardManager;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class DesktopShellSelectionResultPolicyTests
{
    [Fact]
    public void IsAuthoritativeEmpty_AcceptsDocumentedSFalse()
    {
        Assert.True(DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
            getSelectionHresult: 1,
            itemCountHresult: -1,
            selectedItemCount: -1));
    }

    [Fact]
    public void IsAuthoritativeEmpty_AcceptsElementNotFoundOnlyWhenSelectionCountConfirmsZero()
    {
        const int elementNotFound = unchecked((int)0x80070490);

        Assert.True(DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
            elementNotFound,
            itemCountHresult: 0,
            selectedItemCount: 0));
        Assert.False(DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
            elementNotFound,
            itemCountHresult: 0,
            selectedItemCount: 1));
        Assert.False(DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
            elementNotFound,
            itemCountHresult: unchecked((int)0x80004005),
            selectedItemCount: 0));
    }

    [Fact]
    public void IsAuthoritativeEmpty_RejectsUnrelatedFailure()
    {
        Assert.False(DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
            getSelectionHresult: unchecked((int)0x80004005),
            itemCountHresult: 0,
            selectedItemCount: 0));
    }
}
