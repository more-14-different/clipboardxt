using System.Text;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ShellDialogNavigatePayloadCodecTests
{
    [Theory]
    [InlineData(true, 8)]
    [InlineData(false, 4)]
    public void BuildNavigate_WritesPointerAndFixedWidthUtf16Path(bool pointer64, int pathOffset)
    {
        var hwnd = new IntPtr(0x12345678);

        var payload = ShellDialogNavigatePayloadCodec.BuildNavigate(hwnd, @"C:\资料", pointer64);

        Assert.Equal(pathOffset + ShellDialogNavigatePayloadCodec.MaxPathChars * 2, payload.Length);
        Assert.Equal(0x12345678, BitConverter.ToInt32(payload, 0));
        Assert.Equal(
            @"C:\资料",
            Encoding.Unicode.GetString(payload, pathOffset, payload.Length - pathOffset).TrimEnd('\0'));
    }

    [Fact]
    public void BuildNavigate_TruncatesPathAndPreservesTerminator()
    {
        var oversizedPath = new string('x', ShellDialogNavigatePayloadCodec.MaxPathChars + 20);

        var payload = ShellDialogNavigatePayloadCodec.BuildNavigate(IntPtr.Zero, oversizedPath, pointer64: true);
        var decoded = Encoding.Unicode.GetString(payload, 8, payload.Length - 8);

        Assert.Equal(ShellDialogNavigatePayloadCodec.MaxPathChars, decoded.Length);
        Assert.Equal(new string('x', ShellDialogNavigatePayloadCodec.MaxPathChars - 1) + "\0", decoded);
    }

    [Theory]
    [InlineData(true, 8)]
    [InlineData(false, 4)]
    public void BuildRead_CreatesZeroInitializedFixedWidthBuffer(bool pointer64, int pathOffset)
    {
        var payload = ShellDialogNavigatePayloadCodec.BuildRead(new IntPtr(42), pointer64);

        Assert.Equal(pathOffset + ShellDialogNavigatePayloadCodec.MaxPathChars * 2, payload.Length);
        Assert.Equal(42, BitConverter.ToInt32(payload, 0));
        Assert.All(payload[pathOffset..], value => Assert.Equal(0, value));
    }

    [Theory]
    [InlineData(true, 8)]
    [InlineData(false, 4)]
    public void TryDecodeReadFolder_ReadsFolderAtArchitectureSpecificOffset(bool pointer64, int pathOffset)
    {
        var payload = ShellDialogNavigatePayloadCodec.BuildRead(IntPtr.Zero, pointer64);
        Encoding.Unicode.GetBytes(@"D:\work").CopyTo(payload, pathOffset);

        var decoded = ShellDialogNavigatePayloadCodec.TryDecodeReadFolder(payload, pointer64, out var folder);

        Assert.True(decoded);
        Assert.Equal(@"D:\work", folder);
    }

    [Fact]
    public void TryDecodeReadFolder_RejectsEmptyAndTruncatedPayloads()
    {
        var empty = ShellDialogNavigatePayloadCodec.BuildRead(IntPtr.Zero, pointer64: true);

        Assert.False(ShellDialogNavigatePayloadCodec.TryDecodeReadFolder(empty, pointer64: true, out _));
        Assert.False(ShellDialogNavigatePayloadCodec.TryDecodeReadFolder(new byte[16], pointer64: true, out _));
    }
}
