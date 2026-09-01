using ClipboardManager;

namespace ClipboardX.Tests.Keyboard;

public sealed class KeyboardCharacterKeyStateTests
{
    [Fact]
    public void ReconcileModifiers_ClearsStaleHotkeyChordAndPreservesToggleBits()
    {
        var state = new byte[256];
        state[0x11] = 0x81;
        state[0xA2] = 0x80;
        state[0xA3] = 0x80;
        state[0x12] = 0x80;
        state[0xA4] = 0x80;
        state[0xA5] = 0x80;
        state[0x5B] = 0x80;
        state[0x5C] = 0x80;
        state[0x14] = 0x01;

        KeyboardCharacterKeyState.ReconcileModifiers(
            state,
            controlDown: false,
            altDown: false,
            shiftDown: false,
            windowsDown: false);

        Assert.Equal(0x01, state[0x11]);
        Assert.Equal(0x00, state[0xA2]);
        Assert.Equal(0x00, state[0xA3]);
        Assert.Equal(0x00, state[0x12]);
        Assert.Equal(0x00, state[0xA4]);
        Assert.Equal(0x00, state[0xA5]);
        Assert.Equal(0x00, state[0x5B]);
        Assert.Equal(0x00, state[0x5C]);
        Assert.Equal(0x01, state[0x14]);
    }

    [Fact]
    public void ReconcileModifiers_PublishesCurrentShiftFamily()
    {
        var state = new byte[256];

        KeyboardCharacterKeyState.ReconcileModifiers(
            state,
            controlDown: false,
            altDown: false,
            shiftDown: true,
            windowsDown: false);

        Assert.Equal(0x80, state[0x10]);
        Assert.Equal(0x80, state[0xA0]);
        Assert.Equal(0x80, state[0xA1]);
    }
}
