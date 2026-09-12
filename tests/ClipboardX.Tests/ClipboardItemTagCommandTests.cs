using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ClipboardItemTagCommandTests
{
    [Fact]
    public void TryParse_AcceptsTextAndSource()
    {
        var parsed = ClipboardItemTagCommand.TryParse(
            [ClipboardItemTagCommand.TagArgument, "https://example.com/a?q=hello world",
                ClipboardItemTagCommand.SourceArgument, "u0-c"],
            out var request);

        Assert.True(parsed);
        Assert.Equal("https://example.com/a?q=hello world", request.Text);
        Assert.Equal("u0-c", request.Source);
    }

    [Fact]
    public void TryParse_RejectsMissingTextOrSource()
    {
        Assert.False(ClipboardItemTagCommand.TryParse(
            [ClipboardItemTagCommand.TagArgument, "https://example.com"], out _));
        Assert.False(ClipboardItemTagCommand.TryParse(
            [ClipboardItemTagCommand.TagArgument, "", ClipboardItemTagCommand.SourceArgument, "u0-c"], out _));
    }
}
