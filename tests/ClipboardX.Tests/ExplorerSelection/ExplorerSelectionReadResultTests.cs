using ClipboardManager.Services;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class ExplorerSelectionReadResultTests
{
    [Fact]
    public void AvailableEmpty_IsAuthoritativeAndDoesNotAllowFallback()
    {
        var result = ExplorerSelectionReadResult.Available([]);

        Assert.True(result.IsAvailable);
        Assert.False(result.CanFallback);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public void Unavailable_AllowsFallbackAndCarriesNoPaths()
    {
        var result = ExplorerSelectionReadResult.Unavailable();

        Assert.False(result.IsAvailable);
        Assert.True(result.CanFallback);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public void Available_PreservesReaderOrder()
    {
        var result = ExplorerSelectionReadResult.Available([@"C:\first.txt", @"D:\second"]);

        Assert.Equal([@"C:\first.txt", @"D:\second"], result.Paths);
    }
}
