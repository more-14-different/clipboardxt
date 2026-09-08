using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ModifierLatchReconciliationTests
{
    [Theory]
    [InlineData(Win32.VK_CONTROL)]
    [InlineData(Win32.VK_LCONTROL)]
    [InlineData(Win32.VK_RCONTROL)]
    public void IsControlModifierVk_RecognizesControlFamily(uint virtualKey)
    {
        Assert.True(KeyPassthroughHelper.IsControlModifierVk(virtualKey));
    }

    [Theory]
    [InlineData(Win32.VK_U)]
    [InlineData(Win32.VK_O)]
    [InlineData(Win32.VK_SHIFT)]
    [InlineData(Win32.VK_MENU)]
    public void IsControlModifierVk_RejectsNonControlKeys(uint virtualKey)
    {
        Assert.False(KeyPassthroughHelper.IsControlModifierVk(virtualKey));
    }

    [Fact]
    public void ReconcileReleasedModifierLatch_ClearsOnlyStaleBits()
    {
        var latch = Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_SHIFT;

        var reconciled = KeyPassthroughHelper.ReconcileReleasedModifierLatch(
            latch,
            bit => bit == Win32.MOD_SHIFT);

        Assert.Equal(Win32.MOD_SHIFT, reconciled);
    }
}
