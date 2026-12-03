using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExternalEditorLauncherTests
{
    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\中文 folder\chapters")]
    [InlineData(@"D:\中文 folder\chapters\")]
    public void GhosttyCommandArguments_PreserveWorkingDirectoryAndPowerShellScript(string directory)
    {
        const string command = "& 'C:\\editor path\\hx.exe' 'D:\\中文 $file`name\\O''Brien;$(value).tex'";
        var arguments = ParseWindowsArguments(ExternalEditorLauncher.BuildGhosttyArguments(
            new ExternalEditorLauncher.TerminalTabSpec(directory, command)));

        Assert.Equal($"--working-directory={directory}", arguments[0]);
        Assert.Equal("--shell-integration=none", arguments[1]);
        Assert.Equal("-e", arguments[2]);
        Assert.Equal("pwsh", arguments[3]);
        Assert.Equal("-NoLogo", arguments[4]);
        Assert.Equal("-NoExit", arguments[5]);
        Assert.Equal("-EncodedCommand", arguments[6]);
        Assert.Equal(command, Encoding.Unicode.GetString(Convert.FromBase64String(arguments[7])));
        Assert.Equal(8, arguments.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GhosttyWithoutCommand_KeepsDefaultShellIntegration(string? command)
    {
        var arguments = ParseWindowsArguments(ExternalEditorLauncher.BuildGhosttyArguments(
            new ExternalEditorLauncher.TerminalTabSpec(@"C:\", command)));

        Assert.Equal(new[] { @"--working-directory=C:\" }, arguments);
    }

    [Fact]
    public void HelixCommand_UsesResolvedExecutableAndLiteralPaths()
    {
        var paths = new[]
        {
            @"D:\C2D\Desktop\Code\Latex\TexStudio\0.njuthesis\NJU_thesis_doctor__xcz\docs\chapters\chapter5.tex",
            @"D:\中文 folder\O'Brien $file`name;$(value).tex",
        };

        var command = ExternalEditorLauncher.BuildHelixCommand(paths);

        Assert.Equal($"& '{ExternalEditorLauncher.ResolveHelixPath().Replace("'", "''")}' " +
            $"'{paths[0]}' 'D:\\中文 folder\\O''Brien $file`name;$(value).tex'", command);
    }

    private static string[] ParseWindowsArguments(string arguments)
    {
        var argv = CommandLineToArgvW("ghostty.exe " + arguments, out var count);
        Assert.NotEqual(IntPtr.Zero, argv);
        try
        {
            return Enumerable.Range(1, count - 1)
                .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!)
                .ToArray();
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [Fact]
    public void ResolveZedPath_ReturnsNonEmptyPath()
    {
        var zed = ExternalEditorLauncher.ResolveZedPath();
        Assert.False(string.IsNullOrWhiteSpace(zed));
        // If E:\Text_editor\Zed\Zed.exe exists, it must return that exact GUI executable
        if (File.Exists(@"E:\Text_editor\Zed\Zed.exe"))
        {
            Assert.Equal(@"E:\Text_editor\Zed\Zed.exe", zed);
        }
    }

    [Fact]
    public void ResolveRioPath_IfScoopShimExists_ReturnsIt()
    {
        if (File.Exists(@"E:\Scoop\shims\rio.exe"))
        {
            var rio = ExternalEditorLauncher.ResolveRioPath();
            Assert.Equal(@"E:\Scoop\shims\rio.exe", rio);
        }
    }

    [Fact]
    public void ResolveGhosttyPath_IfGhosttyIsOnPath_ReturnsIt()
    {
        var expected = ExternalEditorLauncher.ProbePath("ghostty.exe");
        if (!string.IsNullOrEmpty(expected))
        {
            var ghostty = ExternalEditorLauncher.ResolveGhosttyPath();
            Assert.False(string.IsNullOrEmpty(ghostty));
            Assert.True(File.Exists(ghostty));
        }
    }

    [Fact]
    public void ResolveWindowsTerminalPath_MatchesPathProbe()
    {
        Assert.Equal(
            ExternalEditorLauncher.ProbePath("wt.exe"),
            ExternalEditorLauncher.ResolveWindowsTerminalPath(),
            ignoreCase: true);
    }

    [Fact]
    public void ResolveHelixPath_ReturnsNonEmpty()
    {
        var hx = ExternalEditorLauncher.ResolveHelixPath();
        Assert.False(string.IsNullOrWhiteSpace(hx));
    }

    [Fact]
    public void OpenTerminalBatch_WithNullOrEmpty_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(null!, "codext resume"));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch([], "codext resume"));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(["C:\\Windows"], ""));
        Assert.False(ExternalEditorLauncher.OpenTerminalBatch(["C:\\Windows"], "   "));
    }

    [Fact]
    public void OpenWithRio_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithRio(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithRio([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithRio([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithRio([nonExistent], elevated: true));
    }

    [Fact]
    public void ExplicitTerminalLaunchers_WithNullOrEmptyOrNonExistent_ReturnFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithGhostty(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithGhostty([], elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal([], elevated: true));

        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithGhostty([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithWindowsTerminal([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithCodexResume_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithCodexResume([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithAgy_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithAgy(null!, elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy(null!, elevated: true));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([], elevated: true));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([nonExistent], elevated: false));
        Assert.False(ExternalEditorLauncher.OpenWithAgy([nonExistent], elevated: true));
    }

    [Fact]
    public void OpenWithHelix_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithHelix((IReadOnlyList<string>)null!));
        Assert.False(ExternalEditorLauncher.OpenWithHelix([]));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithHelix([nonExistent]));
    }

    [Fact]
    public void OpenWithZed_WithNullOrEmptyOrNonExistent_ReturnsFalse()
    {
        Assert.False(ExternalEditorLauncher.OpenWithZed((IReadOnlyList<string>)null!));
        Assert.False(ExternalEditorLauncher.OpenWithZed([]));
        var nonExistent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.False(ExternalEditorLauncher.OpenWithZed([nonExistent]));
    }
}
