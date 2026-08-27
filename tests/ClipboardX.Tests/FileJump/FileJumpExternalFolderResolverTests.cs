using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpExternalFolderResolverTests
{
    [Fact]
    public void Resolve_InvalidOrPopupWindowSkipsPathReads()
    {
        var reads = 0;
        var resolver = CreateResolver(
            isWindow: hwnd => hwnd != new IntPtr(10),
            readFolder: (_, _) =>
            {
                reads++;
                return @"C:\Unexpected";
            });

        Assert.Equal("", resolver.Resolve(new IntPtr(10), new IntPtr(99), @"D:\Recent"));
        Assert.Equal("", resolver.Resolve(new IntPtr(99), new IntPtr(99), @"D:\Recent"));
        Assert.Equal(0, reads);
    }

    [Fact]
    public void Resolve_ConfirmedManagerUsesFreshExistingFolder()
    {
        var readModes = new List<bool>();
        var resolver = CreateResolver(readFolder: (_, fresh) =>
        {
            readModes.Add(fresh);
            return fresh ? @" C:\Fresh " : @"C:\Cached";
        });

        var result = resolver.Resolve(new IntPtr(10), new IntPtr(99), @"D:\Recent");

        Assert.Equal(@"C:\Fresh", result);
        Assert.Equal([false, true], readModes);
    }

    [Fact]
    public void Resolve_UnavailableFreshFolderFallsBackToRecentSnapshot()
    {
        var resolver = CreateResolver(
            readFolder: (_, fresh) => fresh ? null : @"C:\Cached");

        var result = resolver.Resolve(new IntPtr(10), new IntPtr(99), @"D:\Recent");

        Assert.Equal(@"D:\Recent", result);
    }

    [Fact]
    public void Resolve_UnrecognizedManagerDoesNotUseUnrelatedRecentSnapshot()
    {
        var resolver = CreateResolver(readFolder: (_, _) => null);

        var result = resolver.Resolve(new IntPtr(10), new IntPtr(99), @"D:\Recent");

        Assert.Equal("", result);
    }

    [Fact]
    public void Resolve_FileDialogDoesNotReadExternalFolder()
    {
        var reads = 0;
        var resolver = CreateResolver(
            isFileDialog: _ => true,
            readFolder: (_, _) =>
            {
                reads++;
                return @"C:\Unexpected";
            });

        var result = resolver.Resolve(new IntPtr(10), new IntPtr(99), @"D:\Recent");

        Assert.Equal("", result);
        Assert.Equal(0, reads);
    }

    private static FileJumpExternalFolderResolver CreateResolver(
        Func<IntPtr, bool>? isWindow = null,
        Func<IntPtr, bool>? isFileDialog = null,
        Func<IntPtr, bool, string?>? readFolder = null)
    {
        return new FileJumpExternalFolderResolver(
            isWindow ?? (_ => true),
            isFileDialog ?? (_ => false),
            readFolder ?? ((_, fresh) => fresh ? @"C:\Fresh" : @"C:\Cached"),
            _ => true);
    }
}
