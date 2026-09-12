using System.Diagnostics;
using System.IO;
using System.Text;
using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class ShellItemLauncherTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(
        Path.GetTempPath(),
        "ClipboardX-ShellItemLauncherTests-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public void OrdinaryOpen_FromElevatedClipboardX_UsesDesktopExplorerToken()
    {
        var file = CreateFile("ordinary.txt");
        var explorerRequests = new List<(string File, string Arguments, string Directory, bool Hidden)>();
        var directStarts = new List<ProcessStartInfo>();

        var result = ShellItemLauncher.TryOpen(
            [file],
            elevated: false,
            isCurrentProcessElevated: () => true,
            executeThroughExplorer: (target, arguments, directory, hidden) =>
            {
                explorerRequests.Add((target, arguments, directory, hidden));
                return true;
            },
            start: directStarts.Add);

        Assert.True(result);
        var request = Assert.Single(explorerRequests);
        Assert.Equal(file, request.File);
        Assert.Equal("", request.Arguments);
        Assert.Equal(_root, request.Directory);
        Assert.False(request.Hidden);
        Assert.Empty(directStarts);
    }

    [Fact]
    public void OrdinaryOpen_WhenExplorerBrokerFails_DoesNotFallBackToElevatedStart()
    {
        var file = CreateFile("broker-failure.txt");
        var directStarts = new List<ProcessStartInfo>();

        var result = ShellItemLauncher.TryOpen(
            [file],
            elevated: false,
            isCurrentProcessElevated: () => true,
            executeThroughExplorer: (_, _, _, _) => false,
            start: directStarts.Add);

        Assert.False(result);
        Assert.Empty(directStarts);
    }

    [Fact]
    public void OrdinaryOpen_FromOrdinaryClipboardX_UsesOpenVerb()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "folder")).FullName;
        var starts = new List<ProcessStartInfo>();

        var result = ShellItemLauncher.TryOpen(
            [folder],
            elevated: false,
            isCurrentProcessElevated: () => false,
            executeThroughExplorer: (_, _, _, _) => throw new InvalidOperationException(),
            start: starts.Add);

        Assert.True(result);
        var start = Assert.Single(starts);
        Assert.Equal(folder, start.FileName);
        Assert.True(start.UseShellExecute);
        Assert.Equal("open", start.Verb);
    }

    [Fact]
    public void AdministratorOpen_ElevatesOneBatchAndKeepsEveryDistinctSelection()
    {
        var first = CreateFile("first.txt");
        var second = Directory.CreateDirectory(Path.Combine(_root, "second")).FullName;
        var starts = new List<ProcessStartInfo>();

        var result = ShellItemLauncher.TryOpen(
            [first, second, first],
            elevated: true,
            isCurrentProcessElevated: () => true,
            executeThroughExplorer: (_, _, _, _) => throw new InvalidOperationException(),
            start: starts.Add);

        Assert.True(result);
        var start = Assert.Single(starts);
        Assert.EndsWith("powershell.exe", start.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.True(start.UseShellExecute);
        Assert.Equal("runas", start.Verb);
        var encodedCommand = start.Arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];
        var script = Encoding.Unicode.GetString(Convert.FromBase64String(encodedCommand));
        Assert.Equal(1, CountOccurrences(script, first));
        Assert.Equal(1, CountOccurrences(script, second));
    }

    private string CreateFile(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, name);
        return path;
    }

    private static int CountOccurrences(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
