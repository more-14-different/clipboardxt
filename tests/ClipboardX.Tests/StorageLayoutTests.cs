using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ClipboardManager.Tests;

public sealed class StorageLayoutTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ClipboardX.Tests", Guid.NewGuid().ToString("N"));

    public StorageLayoutTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void AtomicFile_ReplacesDestinationAndKeepsBackup()
    {
        var path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, "old");

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(path + ".bak"));
        Assert.Empty(Directory.EnumerateFiles(_root, "*.tmp"));
    }

    [Fact]
    public void ConfigurationSerialization_LeavesPanelOwnedStateOut()
    {
        var settings = new AppSettings
        {
            FolderFavorites = [new FolderFavoriteEntry { Phrase = "repo", Path = @"D:\repo" }],
            RecentFileDialogFolders = [@"D:\repo"],
            LastFileDialogFolder = @"D:\repo",
            FolderConfirmCounts = new Dictionary<string, int> { [@"D:\repo"] = 3 },
            RecentFolderSources = new Dictionary<string, string> { [@"D:\repo"] = "ahk的win-c" },
        };

        using var json = JsonDocument.Parse(AppSettings.SerializeConfiguration(settings));

        Assert.False(json.RootElement.TryGetProperty(nameof(AppSettings.FolderFavorites), out _));
        Assert.False(json.RootElement.TryGetProperty(nameof(AppSettings.RecentFileDialogFolders), out _));
        Assert.False(json.RootElement.TryGetProperty(nameof(AppSettings.LastFileDialogFolder), out _));
        Assert.False(json.RootElement.TryGetProperty(nameof(AppSettings.FolderConfirmCounts), out _));
        Assert.False(json.RootElement.TryGetProperty(nameof(AppSettings.RecentFolderSources), out _));
        Assert.True(json.RootElement.TryGetProperty(nameof(AppSettings.HotkeyKey), out _));
    }

    [Fact]
    public void PanelDataStore_RoundTripsFileJumpStateInCategorizedDataPath()
    {
        var config = Path.Combine(_root, "config");
        var data = Path.Combine(_root, "data");
        using var paths = OverridePaths(config, data);
        var source = new AppSettings
        {
            FolderFavorites = [new FolderFavoriteEntry { Phrase = "repo", Path = @"D:\repo" }],
            RecentFileDialogFolders = [@"D:\recent"],
            LastFileDialogFolder = @"D:\recent",
            FolderConfirmCounts = new Dictionary<string, int> { [@"D:\recent"] = 2 },
            RecentFolderSources = new Dictionary<string, string> { [@"D:\recent"] = "ahk的win-c" },
        };

        PanelDataStore.Save(source);
        var loaded = new AppSettings();
        PanelDataStore.LoadOrMigrateInto(loaded);

        Assert.Equal(Path.Combine(data, "panels", "file-jump", "state.json"), AppPaths.FileJumpPanelStateFile);
        Assert.Equal("repo", Assert.Single(loaded.FolderFavorites).Phrase);
        Assert.Equal(@"D:\recent", Assert.Single(loaded.RecentFileDialogFolders));
        Assert.Equal(2, loaded.FolderConfirmCounts[@"D:\recent"]);
        Assert.Equal("ahk的win-c", loaded.RecentFolderSources[@"D:\recent"]);
    }

    [Fact]
    public void LegacySettingsPanelFields_AreMigratedToPanelDataWithoutDeletingSourceValuesFirst()
    {
        var config = Path.Combine(_root, "config");
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(config, "settings.json"), """
        {
          "FolderFavorites": [{ "Phrase": "repo", "Path": "D:\\repo" }],
          "RecentFileDialogFolders": ["D:\\recent"],
          "LastFileDialogFolder": "D:\\recent",
          "FolderConfirmCounts": { "D:\\recent": 4 }
        }
        """);
        using var paths = OverridePaths(config, data);

        var loaded = AppSettings.Load();

        Assert.Equal("repo", Assert.Single(loaded.FolderFavorites).Phrase);
        Assert.True(File.Exists(Path.Combine(data, "panels", "file-jump", "state.json")));
        loaded.SaveSyncOrThrow();
        using var rewritten = JsonDocument.Parse(File.ReadAllText(Path.Combine(config, "settings.json")));
        Assert.False(rewritten.RootElement.TryGetProperty(nameof(AppSettings.FolderFavorites), out _));
        Assert.Equal("repo", Assert.Single(AppSettings.Load().FolderFavorites).Phrase);
    }

    [Fact]
    public void SettingsLoad_RestoresAtomicBackupInsteadOfUsingEmptyDefaults()
    {
        var config = Path.Combine(_root, "config");
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(config);
        var settingsFile = Path.Combine(config, "settings.json");
        File.WriteAllText(settingsFile, "{ broken");
        File.WriteAllText(settingsFile + ".bak", "{\"Theme\":\"Light\",\"MaxItems\":321}");
        using var paths = OverridePaths(config, data);

        var loaded = AppSettings.Load();

        Assert.Equal("Light", loaded.Theme);
        Assert.Equal(321, loaded.MaxItems);
        using var restored = JsonDocument.Parse(File.ReadAllText(settingsFile));
        Assert.Equal(321, restored.RootElement.GetProperty("MaxItems").GetInt32());
        Assert.Single(Directory.EnumerateFiles(config, "settings.json.corrupt-*"));
    }

    [Fact]
    public void SettingsLoad_WhenPrimaryAndBackupAreInvalid_ThrowsInsteadOfReturningDefaults()
    {
        var config = Path.Combine(_root, "config");
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(config);
        File.WriteAllText(Path.Combine(config, "settings.json"), "bad");
        File.WriteAllText(Path.Combine(config, "settings.json.bak"), "also bad");
        using var paths = OverridePaths(config, data);

        var error = Assert.Throws<InvalidDataException>(AppSettings.Load);

        Assert.Contains("均无法读取", error.Message);
    }

    [Fact]
    public void Migration_CopiesAndValidatesData_CommitsBootstrap_AndRetainsSource()
    {
        var sourceConfig = Path.Combine(_root, "source-config");
        var sourceData = Path.Combine(_root, "source-data");
        var targetConfig = Path.Combine(_root, "target-config");
        var targetData = Path.Combine(_root, "target-data");
        Directory.CreateDirectory(sourceConfig);
        Directory.CreateDirectory(Path.Combine(sourceData, "panels", "clipboard"));
        File.WriteAllText(Path.Combine(sourceConfig, "settings.json"), "{\"Theme\":\"Dark\"}");
        var sourceDatabase = Path.Combine(sourceData, "panels", "clipboard", "history.db");
        CreateDatabase(sourceDatabase);

        using var paths = OverridePaths(sourceConfig, sourceData);
        var result = StorageMigrationService.MigrateAndCommit(targetConfig, targetData);

        Assert.True(result.ConfigChanged);
        Assert.True(result.DataChanged);
        Assert.Equal(targetConfig, AppPaths.ConfigRoot);
        Assert.Equal(targetData, AppPaths.DataRoot);
        Assert.True(File.Exists(Path.Combine(targetConfig, "settings.json")));
        Assert.Equal(1L, ReadRowCount(Path.Combine(targetData, "panels", "clipboard", "history.db")));
        Assert.True(File.Exists(Path.Combine(sourceConfig, "settings.json")));
        Assert.True(File.Exists(sourceDatabase));
        using var bootstrap = JsonDocument.Parse(File.ReadAllText(Path.Combine(_root, "control", "bootstrap.json")));
        Assert.Equal(targetConfig, bootstrap.RootElement.GetProperty("ConfigRoot").GetString(), ignoreCase: true);
        Assert.Equal(targetData, bootstrap.RootElement.GetProperty("DataRoot").GetString(), ignoreCase: true);
    }

    [Fact]
    public void Migration_OnConflict_DoesNotSwitchAwayFromSource()
    {
        var sourceConfig = Path.Combine(_root, "source-config");
        var sourceData = Path.Combine(_root, "source-data");
        var targetConfig = Path.Combine(_root, "target-config");
        var targetData = Path.Combine(_root, "target-data");
        Directory.CreateDirectory(sourceConfig);
        Directory.CreateDirectory(sourceData);
        Directory.CreateDirectory(targetConfig);
        File.WriteAllText(Path.Combine(sourceConfig, "settings.json"), "source");
        File.WriteAllText(Path.Combine(targetConfig, "settings.json"), "different");

        using var paths = OverridePaths(sourceConfig, sourceData);

        var error = Assert.Throws<IOException>(() =>
            StorageMigrationService.MigrateAndCommit(targetConfig, targetData));
        Assert.Contains("已有不同内容", error.Message);
        Assert.Equal(sourceConfig, AppPaths.ConfigRoot);
        Assert.Equal(sourceData, AppPaths.DataRoot);
        Assert.Equal("source", File.ReadAllText(Path.Combine(sourceConfig, "settings.json")));
    }

    [Fact]
    public void Migration_RejectsTargetNestedInsideCurrentRoot()
    {
        var sourceConfig = Path.Combine(_root, "source-config");
        var sourceData = Path.Combine(_root, "source-data");
        Directory.CreateDirectory(sourceConfig);
        Directory.CreateDirectory(sourceData);
        using var paths = OverridePaths(sourceConfig, sourceData);

        var error = Assert.Throws<IOException>(() => StorageMigrationService.MigrateAndCommit(
            Path.Combine(sourceConfig, "nested-target"),
            Path.Combine(_root, "target-data")));

        Assert.Contains("不能互相包含", error.Message);
        Assert.Equal(sourceConfig, AppPaths.ConfigRoot);
    }

    [Theory]
    [InlineData("same", "same")]
    [InlineData("parent", "parent\\child")]
    public void StorageRoots_MustBeDistinctAndNotNested(string configSuffix, string dataSuffix)
    {
        var config = Path.Combine(_root, configSuffix);
        var data = Path.Combine(_root, dataSuffix);
        Assert.Throws<ArgumentException>(() => AppPaths.NormalizeAndValidate(config, data));
    }

    private IDisposable OverridePaths(string config, string data) =>
        AppPaths.OverrideForTests(
            Path.Combine(_root, "control", "bootstrap.json"),
            new AppPaths.StorageLocations(Path.GetFullPath(config), Path.GetFullPath(data)));

    private static void CreateDatabase(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE sample (id INTEGER PRIMARY KEY); INSERT INTO sample DEFAULT VALUES;";
        command.ExecuteNonQuery();
    }

    private static long ReadRowCount(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sample;";
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
