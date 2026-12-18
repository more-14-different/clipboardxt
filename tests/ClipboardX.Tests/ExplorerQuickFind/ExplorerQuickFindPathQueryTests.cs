using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerQuickFindPathQueryTests
{
    [Theory]
    [InlineData(@"chaoyue\preview.html", @"chaoyue\preview.html")]
    [InlineData("chaoyue/preview.html", @"chaoyue\preview.html")]
    [InlineData("chaoyue//preview.html", @"chaoyue\preview.html")]
    [InlineData(@"chaoyue\\preview.html", @"chaoyue\preview.html")]
    [InlineData("output//mobile-toned-semantic//chaoyue//preview.html", @"output\mobile-toned-semantic\chaoyue\preview.html")]
    [InlineData(@"output\\mobile-toned-semantic\\chaoyue\\preview.html", @"output\mobile-toned-semantic\chaoyue\preview.html")]
    [InlineData("//server//share//preview.html", @"\\server\share\preview.html")]
    [InlineData("output/mobile-toned-semantic/chaoyue/preview.html", @"output\mobile-toned-semantic\chaoyue\preview.html")]
    [InlineData(@"output\mobile-toned-semantic\chaoyue\preview.html", @"output\mobile-toned-semantic\chaoyue\preview.html")]
    [InlineData(@"output/mobile-toned-semantic\chaoyue/preview.html", @"output\mobile-toned-semantic\chaoyue\preview.html")]
    public void BuildEverythingBroadSearch_UsesNormalizedPathTokens(string query, string expected)
    {
        Assert.Equal("path:\"" + expected + "\"",
            ExplorerQuickFindController.BuildEverythingBroadSearch(SearchQuerySpec.Parse(query)));
    }

    [Theory]
    [InlineData("preview html", "\"preview\" \"html\"")]
    [InlineData("chaoyue/preview.html output", "path:\"chaoyue\\preview.html\" \"output\"")]
    [InlineData("", "")]
    public void BuildEverythingBroadSearch_PreservesOrdinaryTokens(string query, string expected)
    {
        Assert.Equal(expected,
            ExplorerQuickFindController.BuildEverythingBroadSearch(SearchQuerySpec.Parse(query)));
    }

    [Theory]
    [InlineData(@"chaoyue\preview.html")]
    [InlineData("chaoyue/preview.html")]
    [InlineData("output/mobile-toned-semantic/chaoyue/preview.html")]
    [InlineData(@"output\mobile-toned-semantic\chaoyue\preview.html")]
    [InlineData(@"output/mobile-toned-semantic\chaoyue/preview.html")]
    [InlineData("CHAOYUE/PREVIEW.HTML")]
    [InlineData("chaoyue//preview.html")]
    [InlineData(@"chaoyue\\preview.html")]
    [InlineData("output//mobile-toned-semantic//chaoyue//preview.html")]
    [InlineData(@"output\\mobile-toned-semantic\\chaoyue\\preview.html")]
    [InlineData(@"output/\mobile-toned-semantic\/chaoyue//preview.html")]
    public void FilterQuickFindPaths_MatchesLocalAndGlobalContiguousPathFragments(string query)
    {
        const string local = @"C:\work\output\mobile-toned-semantic\chaoyue\preview.html";
        const string global = @"D:\other\output\mobile-toned-semantic\chaoyue\preview.html";
        var paths = new List<string>
        {
            local, global,
            @"D:\other\output\mobile-toned-semantic\someone-else\preview.html",
            @"C:\work\output\mobile-toned-semantic\chaoyue\nested\preview.html",
        };

        ExplorerQuickFindController.FilterQuickFindPaths(paths, @"C:\work", SearchQuerySpec.Parse(query));

        Assert.Equal([local, global], paths);
    }

    [Theory]
    [InlineData("chaoyue/preview.html", true)]
    [InlineData("chaoyue/preview.html ", true)]
    [InlineData(" chaoyue/preview.html", false)]
    [InlineData("preview.html", true)]
    [InlineData("chaoyue", false)]
    public void FilterQuickFindPaths_PreservesAnchorsAndPlainGlobalFilenameMatching(string query, bool matches)
    {
        var paths = new List<string> { @"D:\other\chaoyue\preview.html" };

        ExplorerQuickFindController.FilterQuickFindPaths(paths, @"C:\work", SearchQuerySpec.Parse(query));

        Assert.Equal(matches ? 1 : 0, paths.Count);
    }

    [Theory]
    [InlineData(@"C:\work\chaoyue", @"C:\work\chaoyue\preview.html")]
    [InlineData(@"C:\work", @"D:\other\chaoyue\preview.html")]
    public void FilterQuickFindPaths_PathFragmentCanIncludeScopeAncestors(string folder, string path)
    {
        var paths = new List<string> { path };

        ExplorerQuickFindController.FilterQuickFindPaths(paths, folder, SearchQuerySpec.Parse("chaoyue/preview.html"));

        Assert.Equal(path, Assert.Single(paths));
    }

    [Theory]
    [InlineData("output/mobile-toned-semantic/chaoyue/preview.html", false)]
    [InlineData(@"output\mobile-toned-semantic\chaoyue\preview.html", false)]
    [InlineData("chaoyue/preview.html", true)]
    [InlineData("output//mobile-toned-semantic//chaoyue//preview.html", false)]
    [InlineData(@"output\\mobile-toned-semantic\\chaoyue\\preview.html", true)]
    public void PrepareResultItems_MatchesSavedCandidatesAndKeepsPathTextActive(string query, bool global)
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-PathQuery-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "output", "mobile-toned-semantic", "chaoyue", "preview.html");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "preview");
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.ToggleFavorite(path);

            var items = ExplorerQuickFindController.PrepareResultItems(
                [], data.Snapshot(), SearchQuerySpec.Parse(query),
                global ? Path.Combine(root, "elsewhere") : root, 10, ExplorerQuickFindFilterMode.All);

            var item = Assert.Single(items);
            Assert.Equal(path, item.FullPath);
            Assert.Equal(global, item.IsGlobalMatch);
            Assert.False(item.UseMutedPathText);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
