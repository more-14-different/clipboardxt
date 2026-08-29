using System.IO;
using ClipboardManager;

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
}
