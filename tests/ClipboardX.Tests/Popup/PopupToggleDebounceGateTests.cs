using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PopupToggleDebounceGateTests
{
    [Fact]
    public void TryAccept_SecondToggleWithinWindow_IsRejected()
    {
        var gate = new PopupToggleDebounceGate();

        Assert.True(gate.TryAccept(1_000, 45));
        Assert.False(gate.TryAccept(1_044, 45));
    }

    [Fact]
    public void TryAccept_SecondToggleAtWindowBoundary_IsAccepted()
    {
        var gate = new PopupToggleDebounceGate();

        Assert.True(gate.TryAccept(1_000, 45));
        Assert.True(gate.TryAccept(1_045, 45));
    }

    [Fact]
    public void TryAccept_RejectedToggleDoesNotExtendWindow()
    {
        var gate = new PopupToggleDebounceGate();

        Assert.True(gate.TryAccept(1_000, 45));
        Assert.False(gate.TryAccept(1_044, 45));
        Assert.True(gate.TryAccept(1_045, 45));
    }
}
