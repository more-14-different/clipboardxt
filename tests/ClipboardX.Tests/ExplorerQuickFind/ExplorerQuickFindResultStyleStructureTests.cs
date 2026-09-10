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

    [Fact]
    public void Footer_UsesSharedHintCardsAndExpandableShortcutGuide()
    {
        var xaml = File.ReadAllText(WindowPath()).ReplaceLineEndings("\n");
        var code = File.ReadAllText(WindowCodePath()).ReplaceLineEndings("\n");

        Assert.Contains("Text=\"辅助操作\"", xaml);
        Assert.Contains("x:Name=\"QuickFindFooterHints\"", xaml);
        Assert.Contains("ItemTemplate=\"{StaticResource PanelHintCardTemplate}\"", xaml);
        Assert.Contains("x:Name=\"QuickFindShortcutHelpMoreBorder\"", xaml);
        Assert.Contains("x:Name=\"QuickFindShortcutHelpSections\"", xaml);
        Assert.Contains("? \"把路径送回原窗口，也可直接打开或进行文件流转。\"", code);
        Assert.Contains(": \"打开筛选结果，也可复制路径或进行文件流转。\"", code);
    }

    private static string WindowPath() => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind",
        "ExplorerQuickFindWindow.xaml");

    private static string WindowCodePath() => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind",
        "ExplorerQuickFindWindow.xaml.cs");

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
