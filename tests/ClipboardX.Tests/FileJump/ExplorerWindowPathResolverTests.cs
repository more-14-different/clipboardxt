using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerWindowPathResolverTests
{
    [Fact]
    public void Resolve_ExactComMatchSkipsUiAutomation()
    {
        var uiCalls = 0;
        var resolver = CreateResolver(
            [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\Exact")],
            (_, _) =>
            {
                uiCalls++;
                return @"D:\Ui";
            });

        var result = resolver.Resolve(
            new IntPtr(42),
            ExplorerPathResolveOptions.FreshRead);

        Assert.Equal(@"C:\Exact", result);
        Assert.Equal(0, uiCalls);
    }

    [Fact]
    public void Resolve_ChildComMatchUsesStrictUiReadAndVisiblePathWins()
    {
        bool? relaxed = null;
        var resolver = CreateResolver(
            [new ExplorerShellWindowEntry(new IntPtr(84), @"C:\Com")],
            (_, isRelaxed) =>
            {
                relaxed = isRelaxed;
                return @"D:\Ui";
            },
            isChild: (parent, child) => parent == new IntPtr(42) && child == new IntPtr(84));

        var result = resolver.Resolve(
            new IntPtr(42),
            ExplorerPathResolveOptions.FreshRead);

        Assert.Equal(@"D:\Ui", result);
        Assert.False(relaxed);
    }

    [Fact]
    public void Resolve_MissingComMatchUsesRelaxedUiRead()
    {
        bool? relaxed = null;
        var resolver = CreateResolver(
            [],
            (_, isRelaxed) =>
            {
                relaxed = isRelaxed;
                return @"D:\Ui";
            });

        var result = resolver.Resolve(
            new IntPtr(42),
            ExplorerPathResolveOptions.FreshRead);

        Assert.Equal(@"D:\Ui", result);
        Assert.True(relaxed);
    }

    [Fact]
    public void Resolve_WithPrebuiltEntriesDoesNotEnumerateCatalog()
    {
        var enumerateCount = 0;
        var catalog = new ExplorerShellWindowCatalog(
            () =>
            {
                enumerateCount++;
                return [];
            },
            () => 0);
        var resolver = new ExplorerWindowPathResolver(
            catalog,
            readUiPath: (_, _) => null);

        var result = resolver.Resolve(
            new IntPtr(42),
            ExplorerPathResolveOptions.CachedRead,
            [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\Prebuilt")]);

        Assert.Equal(@"C:\Prebuilt", result);
        Assert.Equal(0, enumerateCount);
    }

    private static ExplorerWindowPathResolver CreateResolver(
        IReadOnlyList<ExplorerShellWindowEntry> entries,
        Func<IntPtr, bool, string?> readUiPath,
        Func<IntPtr, IntPtr, bool>? isChild = null)
    {
        var catalog = new ExplorerShellWindowCatalog(() => entries, () => 0);
        return new ExplorerWindowPathResolver(
            catalog,
            isChild: isChild,
            getParent: _ => IntPtr.Zero,
            getRoot: hwnd => hwnd,
            readUiPath: readUiPath);
    }
}
