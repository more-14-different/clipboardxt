using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests.Updates;

public sealed class HardForkIdentityTests
{
    [Fact]
    public void AppInfo_UsesClipboardXtReleaseRepository()
    {
        Assert.Equal(
            "https://github.com/more-14-different/clipboardxt",
            AppInfo.GitHubUrl);
        Assert.Equal(
            ("more-14-different", "clipboardxt"),
            AppInfo.ParseGitHubRepo());
    }

    [Fact]
    public void WindowsProjectAndInstaller_UseClipboardXtVersionAndRepository()
    {
        var root = FindRepositoryRoot();
        var project = File.ReadAllText(Path.Combine(
            root, "src", "ClipboardX.Windows", "ClipboardX.Windows.csproj"));
        var installer = File.ReadAllText(Path.Combine(
            root, "packaging", "windows", "clipboardx.iss"));

        Assert.Contains("<Version>2.0.0</Version>", project);
        Assert.Contains(
            "<RepositoryUrl>https://github.com/more-14-different/clipboardxt</RepositoryUrl>",
            project);
        Assert.Contains(
            "AppPublisherURL=https://github.com/more-14-different/clipboardxt",
            installer);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
