using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

public sealed class QuickFindResultItem : INotifyPropertyChanged
{
    private bool _isKeyboardPointFocus;
    private bool _isSelectionOutlineFocus;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>当前命中条目的持续内背景，可独立于多选集合。</summary>
    public bool IsKeyboardPointFocus
    {
        get => _isKeyboardPointFocus;
        set
        {
            if (_isKeyboardPointFocus == value) return;
            _isKeyboardPointFocus = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsKeyboardPointFocus)));
        }
    }

    /// <summary>多选集合中最后一次选中的条目；仅该条目绘制实线框。</summary>
    public bool IsSelectionOutlineFocus
    {
        get => _isSelectionOutlineFocus;
        set
        {
            if (_isSelectionOutlineFocus == value) return;
            _isSelectionOutlineFocus = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelectionOutlineFocus)));
        }
    }

    public string FullPath { get; init; } = "";
    public string FileName { get; init; } = "";
    public string RelativePath { get; init; } = "";
    public bool IsDirectory { get; init; }
    public bool IsDirectChild { get; init; }
    private string _quickIndexLabel = "";

    public string QuickIndexLabel
    {
        get => _quickIndexLabel;
        set
        {
            if (_quickIndexLabel == value) return;
            _quickIndexLabel = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(QuickIndexLabel)));
        }
    }
    public bool IsFavorite { get; private set; }
    public bool IsRecent { get; private set; }
    public string[] FileTags { get; private set; } = [];
    private IReadOnlyDictionary<string, string> FileTagOrigins { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public bool HasFileTags => FileTags.Length > 0;
    public int UseCount { get; private set; }
    public long LastUsedUtcTicks { get; private set; }
    public bool PathMatchesQuery { get; private set; } = true;
    public bool UseMutedPathText => !PathMatchesQuery;
    public bool FileNameMatchesQuery { get; private set; } = true;
    public bool LocationMatchesQuery { get; private set; }
    public bool UseMutedFileNameText => !FileNameMatchesQuery;
    public bool UseMutedLocationText => !LocationMatchesQuery;
    public string? FileNameHighlightQuery { get; private set; }
    public string? LocationHighlightQuery { get; private set; }

    /// <summary>文件名下方只显示位置；范围、收藏和常用状态由 metadata chips 表达。</summary>
    public string LocationLabel
    {
        get
        {
            if (IsGlobalMatch)
                return Path.GetDirectoryName(FullPath) ?? "";
            if (IsDirectChild) return "";
            return Path.GetDirectoryName(RelativePath) ?? "";
        }
    }

    public bool HasLocationLabel => !string.IsNullOrWhiteSpace(LocationLabel);

    public SearchMetadataChip[] MetadataChips
    {
        get
        {
            var chips = new List<SearchMetadataChip>();
            foreach (var tag in FileTags)
            {
                var isMatch = TagMatchesQuery(tag);
                var origin = FileTagOrigins.TryGetValue(tag, out var value) ? value : "";
                chips.Add(origin switch
                {
                    MetadataTagOrigins.ClipboardX =>
                        SearchMetadataChip.CreateSourceTag(tag, isMatch),
                    MetadataTagOrigins.Generated =>
                        SearchMetadataChip.CreateGeneratedTag(tag, isMatch),
                    _ => new SearchMetadataChip(tag, isMatch),
                });
            }
            if (IsRecent)
                chips.Add(SearchMetadataChip.CreateRecent(UseCount));
            if (IsDirectChild && !IsGlobalMatch)
                chips.Add(new SearchMetadataChip(
                    UiLanguage.T("当前文件夹"),
                    false,
                    Tone: "CurrentFolder"));
            if (IsGlobalMatch)
                chips.Add(new SearchMetadataChip("全盘", false, Tone: "Global"));
            return chips.ToArray();
        }
    }

    /// <summary>来自第二次「全盘」关键词检索的补充项（与 <see cref="FromScopedAndGlobalLists"/> 配套）。</summary>
    public bool IsGlobalMatch { get; init; }
    private SearchQuerySpec _searchSpec = SearchQuerySpec.Parse("");

    internal void ApplyMetadata(ExplorerQuickFindDataSnapshot snapshot)
    {
        IsFavorite = snapshot.IsFavorite(FullPath);
        IsRecent = snapshot.IsRecent(FullPath);
        FileTags = snapshot.Tags(FullPath).ToArray();
        FileTagOrigins = FileTags
            .Select(tag => (Tag: tag, Origin: snapshot.TagOrigin(FullPath, tag)))
            .Where(pair => pair.Origin.Length > 0)
            .ToDictionary(
                pair => pair.Tag,
                pair => pair.Origin,
                StringComparer.OrdinalIgnoreCase);
        UseCount = snapshot.UseCount(FullPath);
        LastUsedUtcTicks = snapshot.LastUsedUtcTicks(FullPath);
    }

    internal void ApplyPathMatch(SearchQuerySpec spec, string searchablePath)
    {
        _searchSpec = spec;
        PathMatchesQuery = spec.IsEmpty
            || spec.MatchesText(searchablePath)
            || spec.MatchesText(FullPath);
        FileNameMatchesQuery = spec.IsEmpty || spec.MatchesText(FileName);
        FileNameHighlightQuery = !spec.IsEmpty && FileNameMatchesQuery ? spec.Raw.Trim() : null;
        LocationMatchesQuery = !spec.IsEmpty
            && HasLocationLabel
            && spec.MatchesText(LocationLabel);
        LocationHighlightQuery = LocationMatchesQuery ? spec.Raw.Trim() : null;
    }

    private bool TagMatchesQuery(string tag)
    {
        if (_searchSpec.IsEmpty) return false;
        if (_searchSpec.MatchesTextOrPinyin(
            tag,
            (_, token) => tag.Contains(token, StringComparison.OrdinalIgnoreCase)
                || PinyinSearchIndex.MatchesToken(tag, token, ClipboardEntry.PinyinFilterMode)))
            return true;

        return _searchSpec.BroadTokens.Any(token =>
            tag.Contains(token, StringComparison.OrdinalIgnoreCase)
            || PinyinSearchIndex.MatchesToken(tag, token, ClipboardEntry.PinyinFilterMode));
    }

    /// <summary>
    /// 先「当前路径」父目录限定，再「全盘」关键词；去重后前者在前，全盘补充项标 <see cref="IsGlobalMatch"/>。
    /// </summary>
    public static List<QuickFindResultItem> FromScopedAndGlobalLists(
        IReadOnlyList<string> scopedPaths,
        IReadOnlyList<string>? globalPaths,
        string baseFolder,
        int maxTotal)
    {
        var scopedSet = new HashSet<string>(scopedPaths, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var merged = new List<string>();
        foreach (var p in scopedPaths)
        {
            if (seen.Add(p)) merged.Add(p);
            if (merged.Count >= maxTotal) goto build;
        }

        if (globalPaths != null)
        {
            foreach (var p in globalPaths)
            {
                if (seen.Add(p)) merged.Add(p);
                if (merged.Count >= maxTotal) break;
            }
        }

    build:
        var split = 0;
        for (; split < merged.Count; split++)
        {
            if (!scopedSet.Contains(merged[split])) break;
        }

        var onlyScoped = merged.Take(split).ToList();
        var onlyGlobal = merged.Skip(split).ToList();

        var scopedItems = FromFullPaths(onlyScoped, baseFolder);
        var globalItems = new List<QuickFindResultItem>();
        foreach (var p in onlyGlobal.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            globalItems.Add(FromPath(p, baseFolder, isGlobalMatch: true));

        return scopedItems.Concat(globalItems).ToList();
    }

    public static List<QuickFindResultItem> FromFullPaths(IReadOnlyList<string> paths, string baseFolder)
    {
        var list = new List<QuickFindResultItem>(paths.Count);
        foreach (var p in paths)
            list.Add(FromPath(p, baseFolder, isGlobalMatch: false));

        // 当前目录直属文件排最前，子目录文件按路径深度排后
        list.Sort((a, b) =>
        {
            int depthA = a.RelativePath.Count(c => c is '\\' or '/');
            int depthB = b.RelativePath.Count(c => c is '\\' or '/');
            if (depthA != depthB) return depthA.CompareTo(depthB);
            return string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase);
        });

        return list;
    }

    internal static QuickFindResultItem FromPath(
        string path,
        string baseFolder,
        bool isGlobalMatch)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var baseTrimmed = baseFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        if (string.IsNullOrEmpty(name)) name = trimmed;

        var insideBase = trimmed.StartsWith(baseTrimmed + "\\", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(baseTrimmed + "/", StringComparison.OrdinalIgnoreCase);
        var rel = insideBase ? trimmed[(baseTrimmed.Length + 1)..] : name;
        var direct = !isGlobalMatch
            && insideBase
            && rel.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) < 0;

        return new QuickFindResultItem
        {
            FullPath = path,
            FileName = name,
            RelativePath = rel,
            IsDirectory = Directory.Exists(path),
            IsDirectChild = direct,
            IsGlobalMatch = isGlobalMatch,
        };
    }
}
