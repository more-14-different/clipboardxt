using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class QuickFindResultItemTests
{
    [Fact]
    public void Favorite_IsRenderedAsRowStarInsteadOfRegularMetadataChip()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindStar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "favorite.txt");
        File.WriteAllText(path, "favorite");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.ToggleFavorite(path);
            var item = QuickFindResultItem.FromFullPaths([path], root).Single();

            item.ApplyMetadata(data.Snapshot());

            Assert.True(item.IsFavorite);
            Assert.DoesNotContain(item.MetadataChips, chip => chip.Tone == "Favorite" || chip.Text == "收藏");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CurrentFolderChip_IsOnlyAppliedToDirectScopedChildren()
    {
        const string folder = @"C:\work";
        var direct = QuickFindResultItem.FromFullPaths([@"C:\work\readme.txt"], folder).Single();
        var nested = QuickFindResultItem.FromFullPaths([@"C:\work\docs\readme.txt"], folder).Single();
        var global = QuickFindResultItem.FromScopedAndGlobalLists(
            [],
            [@"D:\other\readme.txt"],
            folder,
            10).Single();

        Assert.Contains(direct.MetadataChips, chip => chip.Text == "当前文件夹");
        Assert.DoesNotContain(nested.MetadataChips, chip => chip.Text == "当前文件夹");
        Assert.DoesNotContain(global.MetadataChips, chip => chip.Text == "当前文件夹");
        Assert.Contains(global.MetadataChips, chip => chip.Tone == "Global");
    }

    [Theory]
    [InlineData("当前文件夹")]
    [InlineData("Current Folder")]
    [InlineData("current folder")]
    [InlineData(" 当前文件夹")]
    [InlineData(" Current Folder")]
    public void PrepareResultItems_DoesNotInterpretLocalizedCurrentFolderLabelsAsFilters(string query)
    {
        const string folder = @"C:\work";
        var source = new[]
        {
            QuickFindResultItem.FromPath(@"C:\work\readme.txt", folder, isGlobalMatch: false),
            QuickFindResultItem.FromPath(@"C:\work\docs\readme.txt", folder, isGlobalMatch: false),
            QuickFindResultItem.FromPath(@"D:\other\readme.txt", folder, isGlobalMatch: true),
        };

        var items = ExplorerQuickFindController.PrepareResultItems(
            source,
            new ExplorerQuickFindDataStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")).Snapshot(),
            SearchQuerySpec.Parse(query),
            folder,
            10,
            ExplorerQuickFindFilterMode.All);

        Assert.Equal(3, items.Count);
        Assert.All(items, item => Assert.True(item.UseMutedPathText));
        Assert.DoesNotContain(
            items.SelectMany(item => item.MetadataChips),
            chip => chip.Tone == "CurrentFolder" && chip.IsMatch);
    }

    [Fact]
    public void PrepareResultItems_AppliesLocationAndItemTypeFiltersOrthogonally()
    {
        const string folder = @"C:\work";
        var source = new[]
        {
            new QuickFindResultItem
            {
                FullPath = @"C:\work\direct.txt",
                FileName = "direct.txt",
                IsDirectChild = true,
            },
            new QuickFindResultItem
            {
                FullPath = @"C:\work\direct-folder",
                FileName = "direct-folder",
                IsDirectory = true,
                IsDirectChild = true,
            },
            new QuickFindResultItem
            {
                FullPath = @"C:\work\nested\nested.txt",
                FileName = "nested.txt",
            },
            new QuickFindResultItem
            {
                FullPath = @"D:\other\global-folder",
                FileName = "global-folder",
                IsDirectory = true,
                IsGlobalMatch = true,
            },
        };
        var snapshot = new ExplorerQuickFindDataStore(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")).Snapshot();

        var currentFolders = ExplorerQuickFindController.PrepareResultItems(
            source,
            snapshot,
            SearchQuerySpec.Parse(""),
            folder,
            10,
            ExplorerQuickFindFilterMode.All,
            ExplorerQuickFindLocationFilterMode.CurrentFolder,
            ExplorerQuickFindItemTypeFilterMode.Folders);
        var otherFolders = ExplorerQuickFindController.PrepareResultItems(
            source,
            snapshot,
            SearchQuerySpec.Parse(""),
            folder,
            10,
            ExplorerQuickFindFilterMode.All,
            ExplorerQuickFindLocationFilterMode.OtherFolders,
            ExplorerQuickFindItemTypeFilterMode.All);

        Assert.Equal(@"C:\work\direct-folder", Assert.Single(currentFolders).FullPath);
        Assert.Equal(@"D:\other\global-folder", Assert.Single(otherFolders).FullPath);
    }

    [Fact]
    public void TagTargetResolver_KeepsMixedFileAndFolderSelections()
    {
        var file = new QuickFindResultItem { FullPath = @"C:\work\file.txt", FileName = "file.txt" };
        var folder = new QuickFindResultItem
        {
            FullPath = @"C:\work\folder",
            FileName = "folder",
            IsDirectory = true,
        };

        var targets = ExplorerQuickFindTagTargetResolver.Resolve([file, folder], focused: null);

        Assert.Equal([file, folder], targets);
    }

    [Fact]
    public void RecentChip_IncludesUseCount()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindRecent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "recent.txt");
        File.WriteAllText(path, "recent");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.RecordUse(path);
            data.RecordUse(path);
            var item = QuickFindResultItem.FromFullPaths([path], root).Single();

            item.ApplyMetadata(data.Snapshot());

            Assert.Contains(item.MetadataChips, chip => chip.Tone == "Recent" && chip.Text == SearchMetadataChip.FormatRecentText(2));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LocationLabel_ContainsOnlyLocationRatherThanRepeatingTheFileName()
    {
        const string folder = @"C:\work";
        var direct = QuickFindResultItem.FromFullPaths([@"C:\work\readme.txt"], folder).Single();
        var nested = QuickFindResultItem.FromFullPaths([@"C:\work\docs\readme.txt"], folder).Single();

        Assert.Equal("", direct.LocationLabel);
        Assert.Equal("docs", nested.LocationLabel);
    }

    [Fact]
    public void PrepareResultItems_FiltersAndPrioritizesPanelOwnedFavoritesAndUsage()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindItems-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var favoritePath = Path.Combine(root, "favorite.txt");
        var recentPath = Path.Combine(root, "recent.txt");
        File.WriteAllText(favoritePath, "favorite");
        File.WriteAllText(recentPath, "recent");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.ToggleFavorite(favoritePath);
            data.RecordUse(recentPath);
            var source = QuickFindResultItem.FromFullPaths([recentPath, favoritePath], root);

            var favorites = ExplorerQuickFindController.PrepareResultItems(
                source,
                data.Snapshot(),
                SearchQuerySpec.Parse(""),
                root,
                10,
                ExplorerQuickFindFilterMode.Favorites);
            var recent = ExplorerQuickFindController.PrepareResultItems(
                source,
                data.Snapshot(),
                SearchQuerySpec.Parse(""),
                root,
                10,
                ExplorerQuickFindFilterMode.Recent);

            Assert.Equal(favoritePath, Assert.Single(favorites).FullPath);
            Assert.Equal(recentPath, Assert.Single(recent).FullPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PrepareResultItems_MutesPathWhenOnlyMetadataMatchesQuery()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindPathMatch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var favoritePath = Path.Combine(root, "notes.txt");
        File.WriteAllText(favoritePath, "notes");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.ToggleFavorite(favoritePath);

            var metadataMatch = ExplorerQuickFindController.PrepareResultItems(
                [],
                data.Snapshot(),
                SearchQuerySpec.Parse("收藏"),
                root,
                10,
                ExplorerQuickFindFilterMode.All);
            var pathMatch = ExplorerQuickFindController.PrepareResultItems(
                QuickFindResultItem.FromFullPaths([favoritePath], root),
                data.Snapshot(),
                SearchQuerySpec.Parse("notes"),
                root,
                10,
                ExplorerQuickFindFilterMode.All);

            Assert.True(Assert.Single(metadataMatch).UseMutedPathText);
            Assert.False(Assert.Single(pathMatch).UseMutedPathText);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PrepareResultItems_FindsFileByCustomTagAndShowsMatchingChip()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindTags-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "opaque-name.bin");
        File.WriteAllText(path, "tagged");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.SetTags(path, ["客户资料", "待审核"]);

            var items = ExplorerQuickFindController.PrepareResultItems(
                [],
                data.Snapshot(),
                SearchQuerySpec.Parse("待审核"),
                root,
                10,
                ExplorerQuickFindFilterMode.All);

            var item = Assert.Single(items);
            Assert.True(item.HasFileTags);
            Assert.True(item.UseMutedPathText);
            Assert.Contains(item.MetadataChips, chip =>
                chip.Text == "待审核" && chip.IsMatch && chip.Tone == "");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MetadataChips_RenderPersistedAutomaticTagOrigins()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindTagOrigins-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "project", "item.txt");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "tagged");
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.MutateTags(
                [path],
                TagMutationKind.Append,
                ["star"],
                MetadataTagOrigins.ClipboardX);
            data.MutateTags(
                [path],
                TagMutationKind.Append,
                ["project"],
                MetadataTagOrigins.Generated);
            data.MutateTags([path], TagMutationKind.Append, ["manual"]);

            var item = Assert.Single(QuickFindResultItem.FromFullPaths([path], root));
            item.ApplyMetadata(data.Snapshot());

            Assert.Contains(item.MetadataChips, chip =>
                chip.Text == "star" && chip.Tone == SearchMetadataChip.ClipboardXTagTone);
            Assert.Contains(item.MetadataChips, chip =>
                chip.Text == "project" && chip.Tone == SearchMetadataChip.GeneratedTagTone);
            Assert.Contains(item.MetadataChips, chip => chip.Text == "manual" && chip.Tone == "");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PrepareResultItems_TaggedFilterExcludesUntaggedFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindTaggedFilter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var taggedPath = Path.Combine(root, "tagged.txt");
        var plainPath = Path.Combine(root, "plain.txt");
        File.WriteAllText(taggedPath, "tagged");
        File.WriteAllText(plainPath, "plain");
        try
        {
            var data = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));
            data.SetTags(taggedPath, ["重要"]);

            var items = ExplorerQuickFindController.PrepareResultItems(
                QuickFindResultItem.FromFullPaths([plainPath, taggedPath], root),
                data.Snapshot(),
                SearchQuerySpec.Parse(""),
                root,
                10,
                ExplorerQuickFindFilterMode.Tagged);

            Assert.Equal(taggedPath, Assert.Single(items).FullPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PrepareResultItems_RecognizesPathMatchesForFilesAndFolders()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindKinds-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var folderPath = Directory.CreateDirectory(Path.Combine(root, "matched-folder")).FullName;
        var filePath = Path.Combine(root, "matched-file.txt");
        File.WriteAllText(filePath, "matched");
        try
        {
            var items = ExplorerQuickFindController.PrepareResultItems(
                QuickFindResultItem.FromFullPaths([folderPath, filePath], root),
                new ExplorerQuickFindDataStore(Path.Combine(root, "state.json")).Snapshot(),
                SearchQuerySpec.Parse("matched"),
                root,
                10,
                ExplorerQuickFindFilterMode.All);

            Assert.Equal(2, items.Count);
            Assert.Contains(items, item => item.IsDirectory && !item.UseMutedPathText);
            Assert.Contains(items, item => !item.IsDirectory && !item.UseMutedPathText);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ApplyPathMatch_TracksFileNameAndLocationMatchesIndependently()
    {
        const string root = @"C:\work";
        var item = QuickFindResultItem.FromFullPaths(
            [@"C:\work\docs\needle.txt"],
            root).Single();

        item.ApplyPathMatch(SearchQuerySpec.Parse("needle"), @"docs\needle.txt");

        Assert.False(item.UseMutedFileNameText);
        Assert.Equal("needle", item.FileNameHighlightQuery);
        Assert.True(item.UseMutedLocationText);
        Assert.Null(item.LocationHighlightQuery);

        item.ApplyPathMatch(SearchQuerySpec.Parse("docs"), @"docs\needle.txt");

        Assert.True(item.UseMutedFileNameText);
        Assert.Null(item.FileNameHighlightQuery);
        Assert.False(item.UseMutedLocationText);
        Assert.Equal("docs", item.LocationHighlightQuery);
    }

    [Fact]
    public void QuickIndexLabel_RaisesPropertyChangedWhenChanged()
    {
        const string root = @"C:\work";
        var item = QuickFindResultItem.FromFullPaths([@"C:\work\test.txt"], root).Single();
        var raised = false;
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QuickFindResultItem.QuickIndexLabel))
                raised = true;
        };

        item.QuickIndexLabel = "1";
        Assert.True(raised);
        Assert.Equal("1", item.QuickIndexLabel);
    }
}
