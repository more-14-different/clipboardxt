using System.IO;
using System.Text.Json;

namespace ClipboardManager;

internal sealed record ExplorerQuickFindUsageEntry(
    string Path,
    int UseCount,
    long LastUsedUtcTicks);

internal sealed class ExplorerQuickFindDataSnapshot
{
    private readonly HashSet<string> _favorites;
    private readonly Dictionary<string, ExplorerQuickFindUsageEntry> _usage;

    internal ExplorerQuickFindDataSnapshot(
        IEnumerable<string> favorites,
        IEnumerable<ExplorerQuickFindUsageEntry> usage)
    {
        _favorites = new HashSet<string>(favorites, StringComparer.OrdinalIgnoreCase);
        _usage = usage
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path))
            .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
    }

    internal bool IsFavorite(string path) => _favorites.Contains(path);
    internal bool IsRecent(string path) => _usage.ContainsKey(path);
    internal int UseCount(string path) => _usage.TryGetValue(path, out var value) ? value.UseCount : 0;
    internal long LastUsedUtcTicks(string path) =>
        _usage.TryGetValue(path, out var value) ? value.LastUsedUtcTicks : 0;

    internal IReadOnlyList<string> CandidatePaths => _favorites
        .Concat(_usage.Values
            .OrderByDescending(entry => entry.LastUsedUtcTicks)
            .Select(entry => entry.Path))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}

/// <summary>
/// Explorer 快速筛选面板自己的收藏与常用项。数据量很小，使用原子 JSON 与 Ctrl+G 的
/// state.json 保持一致；无需为路径元数据引入 SQLite。
/// </summary>
internal sealed class ExplorerQuickFindDataStore
{
    private const int MaxUsageEntries = 200;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly object _gate = new();
    private readonly string _path;
    private State _state;

    private sealed class State
    {
        public int Version { get; set; } = 1;
        public List<string> Favorites { get; set; } = [];
        public List<ExplorerQuickFindUsageEntry> Usage { get; set; } = [];
    }

    internal ExplorerQuickFindDataStore(string? path = null)
    {
        _path = path ?? AppPaths.ExplorerQuickFindPanelStateFile;
        _state = TryRead(_path) ?? TryRead(_path + ".bak") ?? new State();
        Normalize();
    }

    internal ExplorerQuickFindDataSnapshot Snapshot()
    {
        lock (_gate)
            return new ExplorerQuickFindDataSnapshot(_state.Favorites, _state.Usage);
    }

    internal bool ToggleFavorite(string path)
    {
        path = NormalizePath(path);
        if (path.Length == 0) return false;
        lock (_gate)
        {
            var index = _state.Favorites.FindIndex(value => PathsEqual(value, path));
            var favorite = index < 0;
            if (favorite) _state.Favorites.Add(path);
            else _state.Favorites.RemoveAt(index);
            SaveLocked();
            return favorite;
        }
    }

    internal void RecordUse(string path)
    {
        RecordUseCore(path, ensureFavorite: false);
    }

    internal void RecordProjectUse(string path)
    {
        RecordUseCore(path, ensureFavorite: true);
    }

    private void RecordUseCore(string path, bool ensureFavorite)
    {
        path = NormalizePath(path);
        if (path.Length == 0) return;
        lock (_gate)
        {
            if (ensureFavorite
                && !_state.Favorites.Any(value => PathsEqual(value, path)))
            {
                _state.Favorites.Add(path);
            }
            var previous = _state.Usage.FirstOrDefault(entry => PathsEqual(entry.Path, path));
            _state.Usage.RemoveAll(entry => PathsEqual(entry.Path, path));
            _state.Usage.Add(new ExplorerQuickFindUsageEntry(
                path,
                Math.Max(1, (previous?.UseCount ?? 0) + 1),
                DateTime.UtcNow.Ticks));
            _state.Usage = _state.Usage
                .OrderByDescending(entry => entry.LastUsedUtcTicks)
                .Take(MaxUsageEntries)
                .ToList();
            SaveLocked();
        }
    }

    internal bool RemoveRecent(string path)
    {
        lock (_gate)
        {
            var removed = _state.Usage.RemoveAll(entry => PathsEqual(entry.Path, path)) > 0;
            if (removed) SaveLocked();
            return removed;
        }
    }

    private void Normalize()
    {
        lock (_gate)
        {
            _state.Favorites = (_state.Favorites ?? [])
                .Select(NormalizePath)
                .Where(path => path.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _state.Usage = (_state.Usage ?? [])
                .Where(entry => entry != null)
                .Select(entry => entry with { Path = NormalizePath(entry.Path), UseCount = Math.Max(1, entry.UseCount) })
                .Where(entry => entry.Path.Length > 0)
                .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderByDescending(entry => entry.LastUsedUtcTicks).First())
                .OrderByDescending(entry => entry.LastUsedUtcTicks)
                .Take(MaxUsageEntries)
                .ToList();
        }
    }

    private void SaveLocked() =>
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(_state, Options));

    private static State? TryRead(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<State>(File.ReadAllText(path), Options)
                : null;
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            var full = Path.GetFullPath(path.Trim());
            var root = Path.GetPathRoot(full);
            return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                ? full
                : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch { return path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
    }

    private static bool PathsEqual(string? left, string? right) =>
        string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);
}
