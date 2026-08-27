using ClipboardManager;
using System.IO;

namespace ClipboardX.Tests;

public sealed class ExplorerPathMergePolicyTests
{
    [Fact]
    public void Merge_HandlesMissingSources()
    {
        Assert.Null(ExplorerPathMergePolicy.Merge(null, null));
        Assert.Equal(@"C:\Com", ExplorerPathMergePolicy.Merge(@"C:\Com", null));
        Assert.Equal(@"C:\Uia", ExplorerPathMergePolicy.Merge(null, @"C:\Uia"));
    }

    [Fact]
    public void Merge_PreservesEquivalentComRepresentation()
    {
        var root = CreateTempDirectory();
        try
        {
            var comPath = root + Path.DirectorySeparatorChar;

            Assert.Equal(comPath, ExplorerPathMergePolicy.Merge(comPath, root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Merge_PrefersMoreSpecificDescendantFromEitherSource()
    {
        var root = CreateTempDirectory();
        var child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
        try
        {
            Assert.Equal(child, ExplorerPathMergePolicy.Merge(root, child));
            Assert.Equal(child, ExplorerPathMergePolicy.Merge(child, root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Merge_PrefersVisibleUiPathWhenSourcesAreUnrelated()
    {
        var root = CreateTempDirectory();
        var comPath = Directory.CreateDirectory(Path.Combine(root, "com")).FullName;
        var uiPath = Directory.CreateDirectory(Path.Combine(root, "ui")).FullName;
        try
        {
            Assert.Equal(uiPath, ExplorerPathMergePolicy.Merge(comPath, uiPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
