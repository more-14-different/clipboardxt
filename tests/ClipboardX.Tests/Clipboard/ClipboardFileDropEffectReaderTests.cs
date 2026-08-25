using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class ClipboardFileDropEffectReaderTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void IsMovePayload_RecognizesShellDropEffect(int effect, bool expected)
    {
        Assert.Equal(expected, ClipboardFileDropEffectReader.IsMovePayload(BitConverter.GetBytes(effect)));
    }

    [Fact]
    public void IsMovePayload_ReadsStreamWithoutChangingItsPosition()
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(2));
        stream.Position = 2;

        Assert.True(ClipboardFileDropEffectReader.IsMovePayload(stream));
        Assert.Equal(2, stream.Position);
    }

    [Fact]
    public void IsMovePayload_RejectsMissingOrShortPayload()
    {
        Assert.False(ClipboardFileDropEffectReader.IsMovePayload(null));
        Assert.False(ClipboardFileDropEffectReader.IsMovePayload(new byte[] { 2 }));
    }
}
