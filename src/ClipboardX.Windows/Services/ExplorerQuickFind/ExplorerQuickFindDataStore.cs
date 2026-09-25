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
    List<string> Tags,
    Dictionary<string, string>? Origins = null);

internal sealed class ExplorerQuickFindDataSnapshot
{
    private readonly HashSet<string> _favorites;
    private readonly Dictionary<string, ExplorerQuickFindUsageEntry> _usage;
    private readonly Dictionary<string, string[]> _tags;
    private readonly Dictionary<string, Dictionary<string, string>> _tagOrigins;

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
        _tagOrigins = tags
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path) && entry.Origins is { Count: > 0 })
            .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group
                    .SelectMany(entry => entry.Origins ?? [])
                    .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        pairs => pairs.Key,
                        pairs => pairs.Last().Value,
                        StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
    }

    internal bool IsFavorite(string path) => _favorites.Contains(path);
    internal bool IsRecent(string path) => _usage.ContainsKey(path);
    internal int UseCount(string path) => _usage.TryGetValue(path, out var value) ? value.UseCount : 0;
    internal long LastUsedUtcTicks(string path) =>
        _usage.TryGetValue(path, out var value) ? value.LastUsedUtcTicks : 0;
    internal IReadOnlyList<string> Tags(string path) =>
        _tags.TryGetValue(path, out var value) ? value : [];
    internal string TagOrigin(string path, string tag) =>
        _tagOrigins.TryGetValue(path, out var origins)
        && origins.TryGetValue(tag, out var origin)
            ? origin
            : "";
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
        public int Version { get; set; } = 3;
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
        IEnumerable<string>? tags = null,
        string? origin = null)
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
                var updatedOrigins = new Dictionary<string, string>(
                    existing?.Origins ?? [],
                    StringComparer.OrdinalIgnoreCase);
                foreach (var tag in updatedOrigins.Keys
                             .Where(tag => !updated.Contains(tag, StringComparer.OrdinalIgnoreCase))
                             .ToArray())
                {
                    updatedOrigins.Remove(tag);
                }
                if (kind == TagMutationKind.Set)
                    updatedOrigins.Clear();
                if (!string.IsNullOrWhiteSpace(origin)
                    && kind is TagMutationKind.Set or TagMutationKind.Append)
                {
                    foreach (var tag in requested)
                        updatedOrigins[tag] = origin;
                }
                if (existing == null
                    ? updated.Count > 0
                    : !existing.Tags.SequenceEqual(updated, StringComparer.OrdinalIgnoreCase)
                      || !OriginsEqual(existing.Origins, updatedOrigins))
                {
                    _state.Tags.RemoveAll(entry => PathsEqual(entry.Path, path));
                    if (updated.Count > 0)
                        _state.Tags.Add(new ExplorerQuickFindTagEntry(
                            path,
                            updated,
                            updatedOrigins.Count > 0 ? updatedOrigins : null));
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
        var sourceTagEntry = _state.Tags.FirstOrDefault(entry => PathsEqual(entry.Path, source));
        var tags = sourceTagEntry?.Tags.ToList() ?? [];
        var tagOrigins = sourceTagEntry?.Origins is { Count: > 0 }
            ? new Dictionary<string, string>(sourceTagEntry.Origins, StringComparer.OrdinalIgnoreCase)
            : null;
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
            _state.Tags.Add(new ExplorerQuickFindTagEntry(destination, tags, tagOrigins));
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
            var migrateLegacyOrigins = _state.Version < 3;
            var normalizedTagEntries = (_state.Tags ?? [])
                .Where(entry => entry != null)
                .Select(entry => NormalizeTagEntry(entry, migrateLegacyOrigins))
                .Where(entry => entry.Path.Length > 0 && entry.Tags.Count > 0)
                .ToList();
            _state.Tags = normalizedTagEntries
                .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
                .Select(MergeTagEntries)
                .ToList();
            _state.Version = 3;
        }
    }

    private static ExplorerQuickFindTagEntry NormalizeTagEntry(
        ExplorerQuickFindTagEntry entry,
        bool migrateLegacyOrigins)
    {
        var path = NormalizePath(entry.Path);
        var rawTags = entry.Tags ?? [];
        var tags = NormalizeTags(rawTags.Select(NormalizeStoredTag));
        var origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawTag in rawTags)
        {
            var tag = NormalizeStoredTag(rawTag);
            if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) continue;

            var origin = entry.Origins?
                .FirstOrDefault(pair => string.Equals(
                    NormalizeStoredTag(pair.Key),
                    tag,
                    StringComparison.OrdinalIgnoreCase))
                .Value;
            if (string.IsNullOrWhiteSpace(origin)
                && string.Equals(rawTag?.Trim(), "cx-star", StringComparison.OrdinalIgnoreCase))
            {
                origin = MetadataTagOrigins.ClipboardX;
            }
            if (migrateLegacyOrigins
                && string.IsNullOrWhiteSpace(origin)
                && IsGeneratedParentTag(path, tag))
                origin = MetadataTagOrigins.Generated;
            if (!string.IsNullOrWhiteSpace(origin))
                origins[tag] = origin;
        }

        return new ExplorerQuickFindTagEntry(path, tags, origins.Count > 0 ? origins : null);
    }

    private static ExplorerQuickFindTagEntry MergeTagEntries(
        IGrouping<string, ExplorerQuickFindTagEntry> group)
    {
        var tags = NormalizeTags(group.SelectMany(entry => entry.Tags));
        var origins = group
            .SelectMany(entry => entry.Origins ?? [])
            .Where(pair => tags.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
            .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                pairs => pairs.Key,
                pairs => pairs.Last().Value,
                StringComparer.OrdinalIgnoreCase);
        return new ExplorerQuickFindTagEntry(
            group.Key,
            tags,
            origins.Count > 0 ? origins : null);
    }

    private static string NormalizeStoredTag(string? tag)
    {
        tag = (tag ?? "").Trim();
        return string.Equals(tag, "cx-star", StringComparison.OrdinalIgnoreCase) ? "star" : tag;
    }

    private static bool IsGeneratedParentTag(string path, string tag)
    {
        try
        {
            var parent = Path.GetDirectoryName(path);
            var parentName = string.IsNullOrWhiteSpace(parent)
                ? ""
                : Path.GetFileName(Path.TrimEndingDirectorySeparator(parent));
            return parentName.Length > 0
                   && string.Equals(parentName, tag, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static List<string> NormalizeTags(IEnumerable<string> tags) => tags
        .Select(tag => (tag ?? "").Trim())
        .Where(tag => tag.Length > 0)
        .Select(tag => tag.Length > 40 ? tag[..40] : tag)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(24)
        .ToList();

    private static bool OriginsEqual(
        IReadOnlyDictionary<string, string>? left,
        IReadOnlyDictionary<string, string>? right)
    {
        var leftCount = left?.Count ?? 0;
        var rightCount = right?.Count ?? 0;
        if (leftCount != rightCount) return false;
        if (leftCount == 0) return true;
        return left!.All(pair => right!.Any(other =>
            string.Equals(other.Key, pair.Key, StringComparison.OrdinalIgnoreCase)
            && string.Equals(other.Value, pair.Value, StringComparison.Ordinal)));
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
