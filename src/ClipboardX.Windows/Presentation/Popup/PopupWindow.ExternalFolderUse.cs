using System.IO;

namespace ClipboardManager;

public partial class PopupWindow
{
    private readonly Dictionary<string, PendingExternalFolderSource> _pendingExternalFolderSources =
        new(StringComparer.OrdinalIgnoreCase);

    private sealed record PendingExternalFolderSource(string Source, long ExpiresAtTick);

    internal void AnnotateExternalFolderUse(string path, string source)
    {
        var normalized = NormalizeExternalFolderPath(path);
        source = source?.Trim() ?? "";
        if (normalized.Length == 0 || source.Length == 0) return;

        PruneExpiredExternalFolderSources();
        var existing = _allItems.FirstOrDefault(entry =>
            entry.Type == EntryType.Text
            && !entry.IsQuickPaste
            && string.Equals(
                NormalizeExternalFolderPath(entry.TextContent),
                normalized,
                StringComparison.OrdinalIgnoreCase));
        if (existing == null)
        {
            _pendingExternalFolderSources[normalized] =
                new PendingExternalFolderSource(source, Environment.TickCount64 + 4_000);
            return;
        }

        ApplyExternalFolderSource(existing, source);
        RefreshFilter();
        if (ReferenceEquals(ItemsList.SelectedItem, existing))
            UpdateEntryPreviewBubbleContent(existing);
    }

    private void ApplyPendingExternalFolderSource(ClipboardEntry entry)
    {
        var normalized = NormalizeExternalFolderPath(entry.TextContent);
        if (normalized.Length == 0) return;

        PruneExpiredExternalFolderSources();
        if (!_pendingExternalFolderSources.Remove(normalized, out var pending)) return;
        ApplyExternalFolderSource(entry, pending.Source);
    }

    private void ApplyExternalFolderSource(ClipboardEntry entry, string source)
    {
        entry.SetSourceCaptureMethod(source);
        _historyStore.TryUpdateSourceCaptureMethod(entry);
    }

    private void PruneExpiredExternalFolderSources()
    {
        var now = Environment.TickCount64;
        foreach (var key in _pendingExternalFolderSources
                     .Where(entry => entry.Value.ExpiresAtTick < now)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            _pendingExternalFolderSources.Remove(key);
        }
    }

    private static string NormalizeExternalFolderPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            var root = Path.GetPathRoot(full);
            return !string.IsNullOrEmpty(root)
                   && string.Equals(
                       full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                       root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                       StringComparison.OrdinalIgnoreCase)
                ? root
                : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return "";
        }
    }
}
