using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ModifierLatchReconciliationTests
{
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
