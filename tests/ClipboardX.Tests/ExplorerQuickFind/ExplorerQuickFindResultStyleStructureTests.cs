using System.IO;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindResultStyleStructureTests
{
    [Fact]
    public void MatchingLocation_UsesSecondaryTextWithoutAffectingFileNameStyle()
    {
        var source = File.ReadAllText(WindowPath()).ReplaceLineEndings("\n");

        Assert.Contains("HighlightQuery=\"{Binding FileNameHighlightQuery}\"", source);
        Assert.Contains("<DataTrigger Binding=\"{Binding LocationMatchesQuery}\" Value=\"True\">", source);
        Assert.Contains("<Setter Property=\"NormalForegroundOverride\" Value=\"{DynamicResource SecondaryText}\"/>", source);
    }

    private static string WindowPath() => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind",
        "ExplorerQuickFindWindow.xaml");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
