using ClipboardManager;
using System.IO;

namespace ClipboardX.Tests.ExplorerSelection;

public sealed class ShellItemArrayPathReaderTests
{
    [Fact]
    public void Read_KeepsExistingFileSystemPathsInShellOrderAndDeduplicates()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX.Tests", Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "folder");
        var file = Path.Combine(root, "item.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "fixture");
        try
        {
            var source = new InMemoryShellItemArrayPathSource(
                file,
                null,
                Path.Combine(root, "missing.txt"),
                folder,
                file);

            var paths = ShellItemArrayPathReader.Read(source);

            Assert.Equal([Path.GetFullPath(file), Path.GetFullPath(folder)], paths);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Read_SkipsAnItemThatCannotExposeAFileSystemPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX.Tests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(root, "item.txt");
        Directory.CreateDirectory(root);
        File.WriteAllText(file, "fixture");
        try
        {
            var source = new ThrowingShellItemArrayPathSource(file);

            var paths = ShellItemArrayPathReader.Read(source);

            Assert.Equal([Path.GetFullPath(file)], paths);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class InMemoryShellItemArrayPathSource(params string?[] paths)
        : IShellItemArrayPathSource
    {
        public int Count => paths.Length;

        public string? GetFileSystemPath(int index) => paths[index];
    }

    private sealed class ThrowingShellItemArrayPathSource(string path)
        : IShellItemArrayPathSource
    {
        public int Count => 2;

        public string? GetFileSystemPath(int index) =>
            index == 0 ? throw new InvalidOperationException("virtual item") : path;
    }
}
