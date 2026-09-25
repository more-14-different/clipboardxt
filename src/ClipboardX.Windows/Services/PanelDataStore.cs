using System.IO;
using System.Text.Json;
using ClipboardManager.Services;

namespace ClipboardManager;

/// <summary>Persists panel-owned state outside the user configuration document.</summary>
internal static class PanelDataStore
{
    private sealed class FileJumpState
    {
        public int Version { get; set; } = 3;
        public List<FolderFavoriteEntry> Favorites { get; set; } = new();
        public List<string> RecentFolders { get; set; } = new();
        public string LastFolder { get; set; } = "";
        public Dictionary<string, int> ConfirmationCounts { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> RecentSources { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void LoadOrMigrateInto(AppSettings settings)
    {
        var path = AppPaths.FileJumpPanelStateFile;
        if (!File.Exists(path))
        {
            SaveFileJumpState(settings, path);
            return;
        }

        var state = TryRead(path) ?? TryRead(path + ".bak");
        if (state == null)
            throw new InvalidDataException($"文件夹跳转面板数据损坏，且备份不可用：{path}");

        settings.FolderFavorites = state.Favorites ?? new List<FolderFavoriteEntry>();
        settings.RecentFileDialogFolders = state.RecentFolders ?? new List<string>();
        settings.LastFileDialogFolder = state.LastFolder ?? "";
        settings.FolderConfirmCounts = state.ConfirmationCounts != null
            ? new Dictionary<string, int>(state.ConfirmationCounts, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        settings.RecentFolderSources = state.RecentSources != null
            ? state.RecentSources.ToDictionary(
                pair => pair.Key,
                pair => SourceTagList.Normalize(pair.Value),
                StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public static void Save(AppSettings settings) =>
        SaveFileJumpState(settings, AppPaths.FileJumpPanelStateFile);

    internal static void SaveTo(AppSettings settings, string fileJumpStateFile) =>
        SaveFileJumpState(settings, fileJumpStateFile);

    private static FileJumpState? TryRead(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<FileJumpState>(File.ReadAllText(path), Options)
                : null;
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static void SaveFileJumpState(AppSettings settings, string path)
    {
        var state = new FileJumpState
        {
            Favorites = settings.FolderFavorites
                .Select(f => new FolderFavoriteEntry { Phrase = f.Phrase, Path = f.Path })
                .ToList(),
            RecentFolders = settings.RecentFileDialogFolders.ToList(),
            LastFolder = settings.LastFileDialogFolder,
            ConfirmationCounts = new Dictionary<string, int>(
                settings.FolderConfirmCounts,
                StringComparer.OrdinalIgnoreCase),
            RecentSources = new Dictionary<string, string>(
                settings.RecentFolderSources,
                StringComparer.OrdinalIgnoreCase),
        };
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(state, Options));
    }
}
