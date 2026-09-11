using ClipboardManager;
using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class DesktopShellSelectionReaderTests
{
    [Fact]
    public void Read_ProviderUnavailableReturnsFallbackEligibleResult()
    {
        var reader = new DesktopShellSelectionReader(new FakeProvider(false, null));

        var result = reader.Read();

        Assert.False(result.IsAvailable);
        Assert.True(result.CanFallback);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public void Read_EmptyShellSelectionIsAvailableAndDisposesSource()
    {
        var source = new FakeSource([]);
        var reader = new DesktopShellSelectionReader(new FakeProvider(true, source));

        var result = reader.Read();

        Assert.True(result.IsAvailable);
        Assert.False(result.CanFallback);
        Assert.Empty(result.Paths);
        Assert.True(source.IsDisposed);
    }

    [Fact]
    public void Read_NonEmptyShellSelectionWithoutFileSystemPathsAllowsFallback()
    {
        var source = new FakeSource([null]);
        var reader = new DesktopShellSelectionReader(new FakeProvider(true, source));

        var result = reader.Read();

        Assert.False(result.IsAvailable);
        Assert.True(result.CanFallback);
        Assert.Empty(result.Paths);
        Assert.True(source.IsDisposed);
    }

    [Fact]
    public void Read_ConvertsShellSelectionToExistingPathsAndDisposesSource()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX.Tests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(root, "selected.txt");
        Directory.CreateDirectory(root);
        File.WriteAllText(file, "fixture");
        var source = new FakeSource([file]);
        try
        {
            var reader = new DesktopShellSelectionReader(new FakeProvider(true, source));

            var result = reader.Read();

            Assert.True(result.IsAvailable);
            Assert.Equal([Path.GetFullPath(file)], result.Paths);
            Assert.True(source.IsDisposed);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class FakeProvider(bool available, IDesktopShellSelectionSource? source)
        : IDesktopShellSelectionSourceProvider
    {
        public bool TryOpen(out IDesktopShellSelectionSource? selection)
        {
            selection = source;
            return available;
        }
    }

    private sealed class FakeSource(string?[] paths) : IDesktopShellSelectionSource
    {
        public int Count => paths.Length;
        public bool IsDisposed { get; private set; }

        public string? GetFileSystemPath(int index) => paths[index];

        public void Dispose() => IsDisposed = true;
    }
}
