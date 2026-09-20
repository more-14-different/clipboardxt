using System.IO;
using System.Text.Json;
using ClipboardManager.Services;

namespace ClipboardManager;

internal sealed record ExplorerQuickFindUsageEntry(
    string Path,
    int UseCount,
    long LastUsedUtcTicks);

internal sealed record ExplorerQuickFindTagEntry(
    string Path,
    List<string> Tags);

internal sealed class ExplorerQuickFindDataSnapshot
{
    private readonly HashSet<string> _favorites;
    private readonly Dictionary<string, ExplorerQuickFindUsageEntry> _usage;
    private readonly Dictionary<string, string[]> _tags;

    internal ExplorerQuickFindDataSnapshot(
        IEnumerable<string> favorites,
        IEnumerable<ExplorerQuickFindUsageEntry> usage,
        IEnumerable<ExplorerQuickFindTagEntry> tags)
    {
        _favorites = new HashSet<string>(favorites, StringComparer.OrdinalIgnoreCase);
        _usage = usage
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path))
            .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        _tags = tags
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path) && entry.Tags.Count > 0)
            .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.SelectMany(entry => entry.Tags)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                StringComparer.OrdinalIgnoreCase);
    }

    internal bool IsFavorite(string path) => _favorites.Contains(path);
    internal bool IsRecent(string path) => _usage.ContainsKey(path);
    internal int UseCount(string path) => _usage.TryGetValue(path, out var value) ? value.UseCount : 0;
    internal long LastUsedUtcTicks(string path) =>
        _usage.TryGetValue(path, out var value) ? value.LastUsedUtcTicks : 0;
    internal IReadOnlyList<string> Tags(string path) =>
        _tags.TryGetValue(path, out var value) ? value : [];
    internal bool HasTags(string path) => _tags.ContainsKey(path);
    internal IReadOnlyList<string> AllTags => _tags.Values
        .SelectMany(tags => tags)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(tag => tag, StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    internal IReadOnlyList<string> CandidatePaths => _favorites
        .Concat(_usage.Values
            .OrderByDescending(entry => entry.LastUsedUtcTicks)
            .Select(entry => entry.Path))
        .Concat(_tags.Keys)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}

/// <summary>
/// Explorer 快速筛选面板自己的收藏、常用项与路径标签。数据量很小，使用原子 JSON 与 Ctrl+G 的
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
        public int Version { get; set; } = 2;
        public List<string> Favorites { get; set; } = [];
        public List<ExplorerQuickFindUsageEntry> Usage { get; set; } = [];
        public List<ExplorerQuickFindTagEntry> Tags { get; set; } = [];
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
            return new ExplorerQuickFindDataSnapshot(_state.Favorites, _state.Usage, _state.Tags);
    }

    internal bool SetTags(string path, IEnumerable<string> tags) =>
        MutateTags([path], TagMutationKind.Set, tags);

    internal bool MutateTags(
        IEnumerable<string> paths,
        TagMutationKind kind,
        IEnumerable<string>? tags = null)
    {
        var normalizedPaths = paths.Select(NormalizePath)
            .Where(path => path.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalizedPaths.Length == 0) return false;

        var requested = NormalizeTags(tags ?? []);
        lock (_gate)
        {
            var changed = false;
            foreach (var path in normalizedPaths)
            {
                var existing = _state.Tags.FirstOrDefault(entry => PathsEqual(entry.Path, path));
                var updated = TagMutation.Apply(existing?.Tags ?? [], kind, requested).ToList();
                if (existing == null
                    ? updated.Count > 0
                    : !existing.Tags.SequenceEqual(updated, StringComparer.OrdinalIgnoreCase))
                {
                    _state.Tags.RemoveAll(entry => PathsEqual(entry.Path, path));
                    if (updated.Count > 0)
                        _state.Tags.Add(new ExplorerQuickFindTagEntry(path, updated));
                    changed = true;
                }

                // Tagging is a curation action. Keep the item even when this
                // particular operation clears its last tag.
                if (!_state.Favorites.Any(value => PathsEqual(value, path)))
                {
                    _state.Favorites.Add(path);
                    changed = true;
                }
            }

            if (changed) SaveLocked();
            return changed;
        }
    }

    internal bool RemoveTags(IEnumerable<string> paths) =>
        MutateTags(paths, TagMutationKind.Clear);

    internal static List<string> ParseTags(string? text) => TagMutation.Parse(text).ToList();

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
            RecordUseLocked(path);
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

    internal void ApplyTransferResult(
        ShellFileTransferOperation operation,
        ShellFileTransferResult result)
    {
        var decisions = ShellFileTransferMetadataPlan.Build(operation, result);
        if (decisions.Count == 0) return;

        lock (_gate)
        {
            foreach (var decision in decisions)
            {
                var source = NormalizePath(decision.SourcePath);
                if (source.Length == 0) continue;
                var movedDestination = NormalizePath(decision.MovedDestinationPath);
                if (movedDestination.Length == 0)
                {
                    RecordUseLocked(source);
                    continue;
                }

                MoveMetadataLocked(source, movedDestination);
            }
            SaveLocked();
        }
    }

    private void RecordUseLocked(string path)
    {
        var previous = _state.Usage.FirstOrDefault(entry => PathsEqual(entry.Path, path));
        _state.Usage.RemoveAll(entry => PathsEqual(entry.Path, path));
        _state.Usage.Add(new ExplorerQuickFindUsageEntry(
            path,
            previous?.UseCount == int.MaxValue ? int.MaxValue : Math.Max(1, (previous?.UseCount ?? 0) + 1),
            DateTime.UtcNow.Ticks));
        TrimUsageLocked();
    }

    private void MoveMetadataLocked(string source, string destination)
    {
        var previous = _state.Usage.FirstOrDefault(entry => PathsEqual(entry.Path, source));
        var wasFavorite = _state.Favorites.Any(path => PathsEqual(path, source));
        var tags = _state.Tags.FirstOrDefault(entry => PathsEqual(entry.Path, source))?.Tags.ToList() ?? [];
        _state.Usage.RemoveAll(entry => PathsEqual(entry.Path, source));
        _state.Usage.RemoveAll(entry => PathsEqual(entry.Path, destination));
        _state.Favorites.RemoveAll(path => PathsEqual(path, source));
        _state.Tags.RemoveAll(entry => PathsEqual(entry.Path, source) || PathsEqual(entry.Path, destination));

        _state.Usage.Add(new ExplorerQuickFindUsageEntry(
            destination,
            previous?.UseCount == int.MaxValue ? int.MaxValue : Math.Max(1, (previous?.UseCount ?? 0) + 1),
            DateTime.UtcNow.Ticks));
        if (wasFavorite && !_state.Favorites.Any(path => PathsEqual(path, destination)))
            _state.Favorites.Add(destination);
        if (tags.Count > 0)
            _state.Tags.Add(new ExplorerQuickFindTagEntry(destination, tags));
        TrimUsageLocked();
    }

    private void TrimUsageLocked()
    {
        _state.Usage = _state.Usage
            .OrderByDescending(entry => entry.LastUsedUtcTicks)
            .Take(MaxUsageEntries)
            .ToList();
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
            _state.Tags = (_state.Tags ?? [])
                .Where(entry => entry != null)
                .Select(entry => new ExplorerQuickFindTagEntry(
                    NormalizePath(entry.Path),
                    NormalizeTags(entry.Tags ?? [])))
                .Where(entry => entry.Path.Length > 0 && entry.Tags.Count > 0)
                .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => new ExplorerQuickFindTagEntry(
                    group.Key,
                    NormalizeTags(group.SelectMany(entry => entry.Tags))))
                .ToList();
            _state.Version = 2;
        }
    }

    private static List<string> NormalizeTags(IEnumerable<string> tags) => tags
        .Select(tag => (tag ?? "").Trim())
        .Where(tag => tag.Length > 0)
        .Select(tag => tag.Length > 40 ? tag[..40] : tag)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(24)
        .ToList();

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
