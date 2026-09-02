using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClipboardManager;

public partial class AppSettings
{
    private static readonly object s_saveLock = new();
    private static CancellationTokenSource? s_pendingSaveCts;
    private static AppSettings? s_pendingSaveSnapshot;
    private static string? s_pendingSettingsFile;
    private static string? s_pendingPanelStateFile;

    public void Save()
    {
        try
        {
            var snapshot = ShallowCopy();
            lock (s_saveLock)
            {
                s_pendingSaveSnapshot = snapshot;
                s_pendingSettingsFile = SettingsFile;
                s_pendingPanelStateFile = AppPaths.FileJumpPanelStateFile;
                s_pendingSaveCts?.Cancel();
                s_pendingSaveCts = new CancellationTokenSource();
                var token = s_pendingSaveCts.Token;
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(80, token).ConfigureAwait(false);
                        lock (s_saveLock)
                        {
                            if (token.IsCancellationRequested) return;
                            var toWrite = s_pendingSaveSnapshot;
                            var settingsFile = s_pendingSettingsFile;
                            var panelStateFile = s_pendingPanelStateFile;
                            ClearPendingUnlocked();
                            if (toWrite != null && settingsFile != null && panelStateFile != null)
                                WriteSnapshot(toWrite, settingsFile, panelStateFile);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch { /* persistence failure must not crash clipboard handling */ }
                });
            }
        }
        catch { }
    }

    public void SaveSync()
    {
        try { SaveSyncOrThrow(); } catch { }
    }

    internal void SaveSyncOrThrow()
    {
        lock (s_saveLock)
        {
            s_pendingSaveCts?.Cancel();
            ClearPendingUnlocked();
            WriteSnapshot(this, SettingsFile, AppPaths.FileJumpPanelStateFile);
        }
    }

    public static void FlushPendingSave()
    {
        try
        {
            lock (s_saveLock)
            {
                s_pendingSaveCts?.Cancel();
                var toWrite = s_pendingSaveSnapshot;
                var settingsFile = s_pendingSettingsFile;
                var panelStateFile = s_pendingPanelStateFile;
                ClearPendingUnlocked();
                if (toWrite != null && settingsFile != null && panelStateFile != null)
                    WriteSnapshot(toWrite, settingsFile, panelStateFile);
            }
        }
        catch { }
    }

    private static void WriteSnapshot(AppSettings settings, string settingsFile, string panelStateFile)
    {
        // Panel state is committed first. If that fails, the old config remains authoritative.
        PanelDataStore.SaveTo(settings, panelStateFile);
        AtomicFile.WriteAllText(settingsFile, SerializeConfiguration(settings));
    }

    internal static string SerializeConfiguration(AppSettings settings)
    {
        var node = JsonSerializer.SerializeToNode(settings, new JsonSerializerOptions { WriteIndented = true })
                   as JsonObject ?? new JsonObject();
        node.Remove(nameof(FolderFavorites));
        node.Remove(nameof(LastFileDialogFolder));
        node.Remove(nameof(RecentFileDialogFolders));
        node.Remove(nameof(FolderConfirmCounts));
        node.Remove(nameof(RecentFolderSources));
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void ClearPendingUnlocked()
    {
        s_pendingSaveSnapshot = null;
        s_pendingSettingsFile = null;
        s_pendingPanelStateFile = null;
    }
}
