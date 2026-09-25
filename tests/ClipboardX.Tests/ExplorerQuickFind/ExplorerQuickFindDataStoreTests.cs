using System.IO;
using ClipboardManager;
using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class ExplorerQuickFindDataStoreTests
{
    [Fact]
    public void FavoritesAndUsage_PersistInThePanelOwnedStateFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindData-" + Guid.NewGuid().ToString("N"));
        var stateFile = Path.Combine(root, "panels", "explorer-quick-find", "state.json");
        try
        {
            var first = new ExplorerQuickFindDataStore(stateFile);
            Assert.True(first.ToggleFavorite(@"C:\work\readme.txt"));
            first.RecordUse(@"C:\work\readme.txt");

            var loaded = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.True(loaded.IsFavorite(@"C:\work\readme.txt"));
            Assert.True(loaded.IsRecent(@"C:\work\readme.txt"));
            Assert.Equal(1, loaded.UseCount(@"C:\work\readme.txt"));

            var second = new ExplorerQuickFindDataStore(stateFile);
            Assert.True(second.RemoveRecent(@"C:\work\readme.txt"));
            Assert.False(new ExplorerQuickFindDataStore(stateFile).Snapshot().IsRecent(@"C:\work\readme.txt"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RecordProjectUse_IncrementsUsageAndFavoritesOnlyOnce()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindProject-" + Guid.NewGuid().ToString("N"));
        var stateFile = Path.Combine(root, "panels", "explorer-quick-find", "state.json");
        try
        {
            var store = new ExplorerQuickFindDataStore(stateFile);

            store.RecordProjectUse(@"C:\work\project");
            store.RecordProjectUse(@"C:\work\project\");

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.True(snapshot.IsFavorite(@"C:\work\project"));
            Assert.Equal(2, snapshot.UseCount(@"C:\work\project"));

            Assert.False(store.ToggleFavorite(@"C:\work\project"));
            Assert.False(store.Snapshot().IsFavorite(@"C:\work\project"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ItemTags_AreNormalizedPersistedAndRemovable()
    {
        WithStore((store, stateFile) =>
        {
            const string path = @"C:\work\brief.docx";
            Assert.True(store.SetTags(path, ExplorerQuickFindDataStore.ParseTags(" 客户, 待审核，客户；2026 ")));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Equal(["客户", "待审核", "2026"], snapshot.Tags(path));
            Assert.Equal(3, snapshot.AllTags.Count);
            Assert.Contains("客户", snapshot.AllTags);
            Assert.Contains("待审核", snapshot.AllTags);
            Assert.Contains("2026", snapshot.AllTags);
            Assert.Contains(path, snapshot.CandidatePaths, StringComparer.OrdinalIgnoreCase);
            Assert.All(snapshot.Tags(path), tag => Assert.Equal("", snapshot.TagOrigin(path, tag)));

            Assert.True(store.RemoveTags([path]));
            Assert.Empty(new ExplorerQuickFindDataStore(stateFile).Snapshot().Tags(path));
        });
    }

    [Fact]
    public void ItemTagMutations_HandleMixedFileAndFolderPaths()
    {
        WithStore((store, stateFile) =>
        {
            const string first = @"C:\work\first.txt";
            const string second = @"C:\work\second-folder";

            Assert.True(store.MutateTags([first, second], TagMutationKind.Set, ["alpha", "beta"]));
            Assert.True(store.MutateTags([first, second], TagMutationKind.Append, ["BETA", "gamma"]));
            Assert.True(store.MutateTags([first, second], TagMutationKind.Remove, ["Alpha"]));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Equal(["beta", "gamma"], snapshot.Tags(first));
            Assert.Equal(["beta", "gamma"], snapshot.Tags(second));
            Assert.True(snapshot.IsFavorite(first));
            Assert.True(snapshot.IsFavorite(second));

            Assert.True(store.MutateTags([first, second], TagMutationKind.Clear));
            snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Empty(snapshot.Tags(first));
            Assert.Empty(snapshot.Tags(second));
            Assert.True(snapshot.IsFavorite(first));
            Assert.True(snapshot.IsFavorite(second));
        });
    }

    [Fact]
    public void BatchFavoriteParentTag_AppendsWithoutReplacingExistingTags()
    {
        WithStore((store, stateFile) =>
        {
            const string path = @"C:\clients\alpha\brief.docx";
            store.SetTags(path, ["important", "alpha"]);

            var mutation = Assert.Single(ExplorerQuickFindFavoriteTagPlanner.Build(
            [
                new(path, IsDirectory: false),
                new(@"C:\clients\alpha\budget.xlsx", IsDirectory: false),
            ], isAddingFavorites: true));
            Assert.True(store.MutateTags(
                mutation.Paths,
                TagMutationKind.Append,
                [mutation.Tag],
                MetadataTagOrigins.Generated));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Equal(["important", "alpha"], snapshot.Tags(path));
            Assert.Equal(["alpha"], snapshot.Tags(@"C:\clients\alpha\budget.xlsx"));
            Assert.Equal(MetadataTagOrigins.Generated, snapshot.TagOrigin(path, "alpha"));
        });
    }

    [Fact]
    public void QuickFavorite_AddsFilesAndFoldersWithSourceAndBatchParentTags()
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFavorite-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "project");
        var first = Path.Combine(folder, "first.txt");
        var second = Path.Combine(folder, "second.txt");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(first, "first");
            File.WriteAllText(second, "second");
            var store = new ExplorerQuickFindDataStore(Path.Combine(root, "state.json"));

            var result = ExplorerQuickFavoriteService.AddToQuickFind(store, [first, second, folder]);
            Assert.True(result.Changed);
            Assert.All(result.Items, item =>
            {
                Assert.False(item.WasFavorite);
                Assert.True(item.IsFavorite);
                Assert.Null(item.Error);
            });

            var snapshot = store.Snapshot();
            Assert.True(snapshot.IsFavorite(first));
            Assert.True(snapshot.IsFavorite(second));
            Assert.True(snapshot.IsFavorite(folder));
            Assert.Contains(ExplorerQuickFavoriteService.SourceTag, snapshot.Tags(first));
            Assert.Contains(ExplorerQuickFavoriteService.SourceTag, snapshot.Tags(folder));
            Assert.Contains("project", snapshot.Tags(first));
            Assert.Contains("project", snapshot.Tags(second));
            Assert.Equal(
                MetadataTagOrigins.ClipboardX,
                snapshot.TagOrigin(first, ExplorerQuickFavoriteService.SourceTag));
            Assert.Equal(
                MetadataTagOrigins.Generated,
                snapshot.TagOrigin(first, "project"));

            result = ExplorerQuickFavoriteService.AddToQuickFind(store, [first, second, folder]);
            Assert.False(result.Changed);
            Assert.All(result.Items, item =>
            {
                Assert.True(item.WasFavorite);
                Assert.True(item.IsFavorite);
                Assert.Null(item.Error);
            });
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LegacyGeneratedTags_AreMigratedWithoutVisibleCxPrefix()
    {
        WithStore((_, stateFile) =>
        {
            const string path = @"C:\clients\alpha\brief.docx";
            Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
            File.WriteAllText(stateFile, System.Text.Json.JsonSerializer.Serialize(new
            {
                Version = 2,
                Favorites = Array.Empty<string>(),
                Usage = Array.Empty<object>(),
                Tags = new[]
                {
                    new { Path = path, Tags = new[] { "cx-star", "alpha", "manual" } },
                },
            }));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();

            Assert.Equal(["star", "alpha", "manual"], snapshot.Tags(path));
            Assert.Equal(MetadataTagOrigins.ClipboardX, snapshot.TagOrigin(path, "star"));
            Assert.Equal(MetadataTagOrigins.Generated, snapshot.TagOrigin(path, "alpha"));
            Assert.Equal("", snapshot.TagOrigin(path, "manual"));
        });
    }

    [Fact]
    public void ApplyTransferResult_CopyCountsSourceWithoutCloningMetadata()
    {
        WithStore((store, stateFile) =>
        {
            Assert.True(store.ToggleFavorite(@"C:\source\item"));
            store.RecordUse(@"C:\source\item");

            store.ApplyTransferResult(
                ShellFileTransferOperation.Copy,
                CompletedTransfer(@"C:\source\item", @"D:\target\item", ShellFileTransferOperation.Copy));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Equal(2, snapshot.UseCount(@"C:\source\item"));
            Assert.True(snapshot.IsFavorite(@"C:\source\item"));
            Assert.Equal(0, snapshot.UseCount(@"D:\target\item"));
            Assert.False(snapshot.IsFavorite(@"D:\target\item"));
        });
    }

    [Fact]
    public void ApplyTransferResult_MoveMigratesUsageAndFavorite()
    {
        WithStore((store, stateFile) =>
        {
            Assert.True(store.ToggleFavorite(@"C:\source\item"));
            store.RecordUse(@"C:\source\item");
            store.RecordUse(@"C:\source\item");

            store.ApplyTransferResult(
                ShellFileTransferOperation.Move,
                CompletedTransfer(@"C:\source\item", @"D:\renamed-item", ShellFileTransferOperation.Move));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Equal(0, snapshot.UseCount(@"C:\source\item"));
            Assert.False(snapshot.IsFavorite(@"C:\source\item"));
            Assert.Equal(3, snapshot.UseCount(@"D:\renamed-item"));
            Assert.True(snapshot.IsFavorite(@"D:\renamed-item"));
        });
    }

    [Fact]
    public void ApplyTransferResult_MoveMigratesFileTags()
    {
        WithStore((store, stateFile) =>
        {
            store.SetTags(@"C:\source\item.txt", ["合同", "归档"]);

            store.ApplyTransferResult(
                ShellFileTransferOperation.Move,
                CompletedTransfer(@"C:\source\item.txt", @"D:\target\item.txt", ShellFileTransferOperation.Move));

            var snapshot = new ExplorerQuickFindDataStore(stateFile).Snapshot();
            Assert.Empty(snapshot.Tags(@"C:\source\item.txt"));
            Assert.Equal(["合同", "归档"], snapshot.Tags(@"D:\target\item.txt"));
        });
    }

    private static ShellFileTransferResult CompletedTransfer(
        string source,
        string destination,
        ShellFileTransferOperation operation) =>
        new(true, false, 0, 1, [new ShellFileTransferMapping(source, destination, operation)]);

    private static void WithStore(Action<ExplorerQuickFindDataStore, string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFindTransfer-" + Guid.NewGuid().ToString("N"));
        var stateFile = Path.Combine(root, "state.json");
        try
        {
            test(new ExplorerQuickFindDataStore(stateFile), stateFile);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
