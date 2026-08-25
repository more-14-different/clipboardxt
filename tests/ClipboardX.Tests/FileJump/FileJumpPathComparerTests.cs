using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPathComparerTests
{
    [Theory]
    [InlineData(@" C:\Work\ ", @"c:\work")]
    [InlineData(@"C:\Work/", @"C:\Work")]
    [InlineData(null, "")]
    public void Equals_NormalizesWhitespaceSeparatorsAndCase(string? left, string? right)
    {
        Assert.True(FileJumpPathComparer.Equals(left, right));
    }

    [Fact]
    public void Equals_ReturnsFalseForDifferentPaths()
    {
        Assert.False(FileJumpPathComparer.Equals(@"C:\Work", @"C:\Other"));
    }
}
