using ClipboardManager;
using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class AppSettingsRecentFoldersTests
{
    [Fact]
    public void AddFolderFavorites_AddsKeywordAndSourceWithoutCreatingRecentUse()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX-QuickFavoriteFolder-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(path);
            var settings = new AppSettings();

            Assert.True(settings.AddFolderFavorites([path], ExplorerQuickFavoriteService.SourceTag, save: false));

            var favorite = Assert.Single(settings.FolderFavorites);
            Assert.Equal(Path.GetFileName(path), favorite.Phrase);
            Assert.Equal(Path.GetFullPath(path), favorite.Path);
            Assert.Equal(ExplorerQuickFavoriteService.SourceTag, settings.GetRecentFolderSource(path));
            Assert.Empty(settings.RecentFileDialogFolders);
            Assert.Equal(0, settings.GetRecentFolderUseCount(path));
        }
        finally
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void RecordRecentFolderUse_DoesNotRequireDirectoryToExist()
    {
        var missing = Path.Combine(
            Path.GetTempPath(),
            "ClipboardX-Missing-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings();

        settings.RecordRecentFolderUse(missing, source: null, save: false);

        Assert.Equal(Path.GetFullPath(missing), settings.LastFileDialogFolder);
        Assert.Equal([Path.GetFullPath(missing)], settings.RecentFileDialogFolders);
        Assert.Equal(1, settings.GetRecentFolderUseCount(missing));
    }

    [Fact]
    public void RecordRecentFolderUse_IncrementsCountAndKeepsExternalSourceWithoutFavoriting()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX-Recent-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings();

        settings.RecordRecentFolderUse(path, "ahk的win-c", save: false);
        settings.RecordRecentFolderUse(path, source: null, save: false);

        Assert.Equal(2, settings.GetRecentFolderUseCount(path));
        Assert.Equal("ahk的win-c", settings.GetRecentFolderSource(path));
        Assert.Empty(settings.FolderFavorites);
    }

    [Fact]
    public void RecordProjectFolderUse_MergesSourceTagsWithoutDuplicates()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX-Project-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings();

        settings.RecordProjectFolderUse(path, "cde", save: false);
        settings.RecordProjectFolderUse(path, "yazi", save: false);
        settings.RecordProjectFolderUse(path, "cde", save: false);

        Assert.Equal("yazi|cde", settings.GetRecentFolderSource(path));
        Assert.Single(settings.FolderFavorites);
    }

    [Fact]
    public void RecordProjectFolderUse_IncrementsCountAndFavoritesOnlyOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX-Project-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings();

        settings.RecordProjectFolderUse(path, source: null, save: false);
        settings.RecordProjectFolderUse(path + Path.DirectorySeparatorChar, source: null, save: false);

        Assert.Equal(2, settings.GetRecentFolderUseCount(path));
        var favorite = Assert.Single(settings.FolderFavorites);
        Assert.Equal(Path.GetFileName(path), favorite.Phrase);
        Assert.Equal(Path.GetFullPath(path), favorite.Path);
    }

    [Fact]
    public void RecordProjectFolderUse_PreservesExistingFavoritePhrase()
    {
        var path = Path.Combine(Path.GetTempPath(), "ClipboardX-Project-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings
        {
            FolderFavorites =
            [
                new FolderFavoriteEntry { Phrase = "my-project", Path = path + Path.DirectorySeparatorChar }
            ]
        };

        settings.RecordProjectFolderUse(path, source: null, save: false);

        var favorite = Assert.Single(settings.FolderFavorites);
        Assert.Equal("my-project", favorite.Phrase);
    }

    [Fact]
    public void ApplyFolderTransferResult_CopyCountsSourceAndDoesNotCloneMetadata()
    {
        var settings = new AppSettings
        {
            FolderFavorites = [new FolderFavoriteEntry { Phrase = "source-tag", Path = @"C:\source" }]
        };
        settings.RecordRecentFolderUse(@"C:\source", source: null, save: false);
        var result = CompletedTransfer(@"C:\source", @"D:\target\source", ShellFileTransferOperation.Copy);

        settings.ApplyFolderTransferResult(ShellFileTransferOperation.Copy, result, save: false);

        Assert.Equal(2, settings.GetRecentFolderUseCount(@"C:\source"));
        Assert.Equal(0, settings.GetRecentFolderUseCount(@"D:\target\source"));
        var favorite = Assert.Single(settings.FolderFavorites);
        Assert.Equal(@"C:\source", favorite.Path);
    }

    [Fact]
    public void ApplyFolderTransferResult_MoveMigratesUsageSourceAndFavoritePhrase()
    {
        var settings = new AppSettings
        {
            FolderFavorites = [new FolderFavoriteEntry { Phrase = "source-tag", Path = @"C:\source" }]
        };
        settings.RecordRecentFolderUse(@"C:\source", "quick-find", save: false);
        settings.RecordRecentFolderUse(@"C:\source", source: null, save: false);
        var result = CompletedTransfer(@"C:\source", @"D:\renamed-source", ShellFileTransferOperation.Move);

        settings.ApplyFolderTransferResult(ShellFileTransferOperation.Move, result, save: false);

        Assert.Equal(0, settings.GetRecentFolderUseCount(@"C:\source"));
        Assert.Equal(3, settings.GetRecentFolderUseCount(@"D:\renamed-source"));
        Assert.Equal("quick-find", settings.GetRecentFolderSource(@"D:\renamed-source"));
        var favorite = Assert.Single(settings.FolderFavorites);
        Assert.Equal("source-tag", favorite.Phrase);
        Assert.Equal(@"D:\renamed-source", favorite.Path);
    }

    [Fact]
    public void ApplyRecentFolderLimit_ClampsLimitAndDropsOldestEntries()
    {
        var settings = new AppSettings
        {
            RecentFolderMaxCount = 2,
            RecentFileDialogFolders = [@"D:\Newest", @"D:\Middle", @"D:\Oldest"]
        };

        settings.ApplyRecentFolderLimit();

        Assert.Equal([@"D:\Newest", @"D:\Middle"], settings.RecentFileDialogFolders);
        Assert.Equal(@"D:\Newest", settings.LastFileDialogFolder);
    }

    [Fact]
    public void ApplyRecentFolderLimit_PreservesSourceMetadataForFavoriteOutsideMru()
    {
        var settings = new AppSettings { RecentFolderMaxCount = 1 };
        settings.RecordProjectFolderUse(@"D:\Project", "cde", save: false);
        settings.RecordRecentFolderUse(@"D:\Other", source: null, save: false);

        settings.ApplyRecentFolderLimit();

        Assert.Equal([@"D:\Other"], settings.RecentFileDialogFolders);
        Assert.Equal("cde", settings.GetRecentFolderSource(@"D:\Project"));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(51, 50)]
    public void ApplyRecentFolderLimit_ClampsConfiguredRange(int configured, int expected)
    {
        var settings = new AppSettings { RecentFolderMaxCount = configured };

        settings.ApplyRecentFolderLimit();

        Assert.Equal(expected, settings.RecentFolderMaxCount);
    }

    private static ShellFileTransferResult CompletedTransfer(
        string source,
        string destination,
        ShellFileTransferOperation operation) =>
        new(true, false, 0, 1, [new ShellFileTransferMapping(source, destination, operation)]);
}
