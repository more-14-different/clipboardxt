using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class HotkeyBindingTests
{
    [Fact]
    public void Equality_UsesModifiersAndKeyTogether()
    {
        var binding = new HotkeyBinding(Win32.MOD_CONTROL, 0x47);

        Assert.Equal(new HotkeyBinding(Win32.MOD_CONTROL, 0x47), binding);
        Assert.NotEqual(new HotkeyBinding(Win32.MOD_ALT, 0x47), binding);
        Assert.NotEqual(new HotkeyBinding(Win32.MOD_CONTROL, 0x48), binding);
    }

    [Fact]
    public void HasModifier_RecognizesModifierFlags()
    {
        var binding = new HotkeyBinding(Win32.MOD_CONTROL | Win32.MOD_ALT, 0x47);

        Assert.True(binding.HasModifier(Win32.MOD_CONTROL));
        Assert.True(binding.HasModifier(Win32.MOD_ALT));
        Assert.False(binding.HasModifier(Win32.MOD_SHIFT));
    }
}
