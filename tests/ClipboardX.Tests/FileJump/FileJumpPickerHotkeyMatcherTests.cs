using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerHotkeyMatcherTests
{
    [Theory]
    [InlineData("Alt", "Alt")]
    [InlineData("Win", "Win")]
    [InlineData("CapsLock", "CapsLk")]
    [InlineData("Ctrl", "Ctrl")]
    [InlineData("unexpected", "Ctrl")]
    public void PanelModifierDisplayName_NormalizesConfiguredName(
        string configured,
        string expected)
    {
        Assert.Equal(expected, FileJumpPickerHotkeyMatcher.PanelModifierDisplayName(configured));
    }

    [Theory]
    [InlineData("Alt", false, false, true, false, false, true)]
    [InlineData("Alt", true, false, true, false, false, false)]
    [InlineData("Win", false, false, false, true, false, true)]
    [InlineData("CapsLock", false, false, false, false, true, true)]
    [InlineData("Ctrl", true, false, false, false, false, true)]
    [InlineData("Ctrl", true, false, true, false, false, false)]
    public void MatchesPanelModifier_PreservesPanelModifierRules(
        string configured,
        bool control,
        bool shift,
        bool alt,
        bool win,
        bool caps,
        bool expected)
    {
        var state = new FileJumpPickerHotkeyMatcher.ModifierState(
            control,
            shift,
            alt,
            win,
            caps);

        Assert.Equal(expected, FileJumpPickerHotkeyMatcher.MatchesPanelModifier(configured, state));
    }

    [Fact]
    public void MatchesConfigured_RequiresKeyAndExactStandardModifiers()
    {
        const uint key = 0x46;
        var controlOnly = new FileJumpPickerHotkeyMatcher.ModifierState(
            Control: true,
            Shift: false,
            Alt: false,
            Win: false,
            Caps: false);

        Assert.True(FileJumpPickerHotkeyMatcher.MatchesConfigured(
            Win32.MOD_CONTROL,
            key,
            key,
            controlOnly));
        Assert.False(FileJumpPickerHotkeyMatcher.MatchesConfigured(
            Win32.MOD_CONTROL | Win32.MOD_SHIFT,
            key,
            key,
            controlOnly));
        Assert.False(FileJumpPickerHotkeyMatcher.MatchesConfigured(
            Win32.MOD_CONTROL,
            key,
            0x47,
            controlOnly));
    }
}
