using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ShellDialogNavigateRetryPolicyTests
{
    [Theory]
    [InlineData(0x800700AAu, 0, true)]
    [InlineData(0x80004005u, 4, true)]
    [InlineData(0x800700AAu, 5, false)]
    [InlineData(5u, 0, false)]
    [InlineData(0u, 0, false)]
    public void ShouldRetry_IsBoundedToBusyAndEFail(
        uint exitCode, int attempt, bool expected)
    {
        Assert.Equal(
            expected,
            ShellDialogNavigateRetryPolicy.ShouldRetry(exitCode, attempt));
    }

    [Fact]
    public void Delays_AreProgressiveAndBounded()
    {
        Assert.Equal(
            new[] { 0, 150, 300, 500, 800, 1200 },
            ShellDialogNavigateRetryPolicy.DelaysMilliseconds);
    }
}
