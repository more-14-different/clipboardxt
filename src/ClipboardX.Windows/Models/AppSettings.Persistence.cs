using System.IO;
using System.Text.Json;

namespace ClipboardManager;

public partial class AppSettings
{
    private static readonly string LegacySettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ClipboardManager");

    private static string SettingsDir => Path.GetDirectoryName(AppPaths.SettingsFile)!;
    private static string SettingsFile => AppPaths.SettingsFile;
    private static readonly string LegacySettingsFile = Path.Combine(LegacySettingsDir, "settings.json");

    public static AppSettings Load()
    {
        if (File.Exists(SettingsFile))
        {
            try
            {
                return LoadFromFile(SettingsFile);
            }
            catch (Exception primaryError)
            {
                var backup = SettingsFile + ".bak";
                if (File.Exists(backup))
                {
                    try
                    {
                        var restored = LoadFromFile(backup);
                        PreserveCorruptPrimary(SettingsFile);
                        AtomicFile.WriteAllText(SettingsFile, File.ReadAllText(backup), keepBackup: false);
                        return restored;
                    }
                    catch (Exception backupError)
                    {
                        throw new InvalidDataException(
                            $"配置文件及其备份均无法读取：{SettingsFile}\n" +
                            $"主文件：{primaryError.Message}\n备份：{backupError.Message}",
                            new AggregateException(primaryError, backupError));
                    }
                }

                throw new InvalidDataException(
                    $"配置文件无法读取，且没有可用备份：{SettingsFile}\n{primaryError.Message}",
                    primaryError);
            }
        }

        if (File.Exists(LegacySettingsFile))
        {
            var legacy = LoadFromFile(LegacySettingsFile);
            legacy.SaveSyncOrThrow();
            return legacy;
        }

        var defaults = new AppSettings();
        LoadPanelStateSafely(defaults);
        MigrateRecentFileDialogFolders(defaults);
        return defaults;
    }

    private static AppSettings LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var settings = JsonSerializer.Deserialize<AppSettings>(json)
                       ?? throw new InvalidDataException($"配置文件内容为空：{path}");
        ApplyCompatibilityDefaults(settings, doc.RootElement);
        LoadPanelStateSafely(settings);
        MigrateRecentFileDialogFolders(settings);
        return settings;
    }

    internal static void ApplyCompatibilityDefaults(AppSettings settings, JsonElement root)
    {
        MigrateExplorerTransferHotkeyDefaults(settings, root);
        MigrateExplorerQuickFindHotkeyDefaults(settings, root);
        settings.UiLanguage = ClipboardManager.UiLanguage.Normalize(settings.UiLanguage);
        var rememberAllPanels = root.TryGetProperty(nameof(RememberPanelOperationState), out var rememberAllElement)
                               && rememberAllElement.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? rememberAllElement.GetBoolean()
            : true;
        settings.RememberClipboardPanelOperationState = ReadBooleanOrDefault(
            root,
            nameof(RememberClipboardPanelOperationState),
            rememberAllPanels);
        settings.RememberFileJumpPanelOperationState = ReadBooleanOrDefault(
            root,
            nameof(RememberFileJumpPanelOperationState),
            rememberAllPanels);
        settings.RememberExplorerQuickFindPanelOperationState = ReadBooleanOrDefault(
            root,
            nameof(RememberExplorerQuickFindPanelOperationState),
            rememberAllPanels);
        settings.RememberClipboardHotkeyPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberClipboardHotkeyPanelOperationStateOverride));
        settings.RememberManualFileJumpPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberManualFileJumpPanelOperationStateOverride));
        settings.RememberAutomaticFileJumpPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberAutomaticFileJumpPanelOperationStateOverride));
        settings.RememberTargetFolderPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberTargetFolderPanelOperationStateOverride));
        settings.RememberExplorerTypingQuickFindPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberExplorerTypingQuickFindPanelOperationStateOverride));
        settings.RememberExplorerHotkeyQuickFindPanelOperationStateOverride = ReadNullableBoolean(
            root,
            nameof(RememberExplorerHotkeyQuickFindPanelOperationStateOverride));
        if (!root.TryGetProperty(nameof(RunAtStartup), out _))
            settings.RunAtStartup = true;
        if (!root.TryGetProperty(nameof(RunAsAdministrator), out _))
            settings.RunAsAdministrator = true;
        if (!root.TryGetProperty(nameof(EnableShellNavigateInject), out _))
            settings.EnableShellNavigateInject = true;
        if (!root.TryGetProperty(nameof(FileJumpAutoOnFirstClick), out _))
            settings.FileJumpAutoOnFirstClick = false;
        if (!root.TryGetProperty(nameof(FileJumpPickerFollowMode), out _))
        {
            settings.FileJumpPickerFollowMode = root.TryGetProperty("FileJumpPickerDockBesideDialog", out var dock)
                                                  && dock.ValueKind == JsonValueKind.False
                ? FileJumpPickerFollowModes.Mouse
                : FileJumpPickerFollowModes.Dialog;
        }
        settings.FileJumpPickerFollowMode = FileJumpPickerFollowModes.Normalize(settings.FileJumpPickerFollowMode);
        if (!root.TryGetProperty(nameof(FileJumpPickerAutoPopup), out _))
            settings.FileJumpPickerAutoPopup = true;
        if (!root.TryGetProperty(nameof(FileJumpPickerOpenWhenDialogForeground), out _))
            settings.FileJumpPickerOpenWhenDialogForeground = true;
        NormalizeFileJumpDialogAutoOpen(settings);
        if (!root.TryGetProperty(nameof(FileJumpAutoSyncOnReturn), out _))
            settings.FileJumpAutoSyncOnReturn = true;
        if (!root.TryGetProperty(nameof(CheckUpdatesOnStartup), out _))
            settings.CheckUpdatesOnStartup = true;
        if (!root.TryGetProperty(nameof(BatchPasteMergeText), out _))
            settings.BatchPasteMergeText = true;
        if (!root.TryGetProperty(nameof(BatchQueueAutoSwitchToNormalAfterQueueDone), out _))
        {
            settings.BatchQueueAutoSwitchToNormalAfterQueueDone =
                root.TryGetProperty("FifoAutoSwitchToNormalAfterQueueDone", out var legacyFifo)
                && legacyFifo.ValueKind == JsonValueKind.True;
            if (!root.TryGetProperty("FifoAutoSwitchToNormalAfterQueueDone", out _))
                settings.BatchQueueAutoSwitchToNormalAfterQueueDone = true;
        }
        if (!root.TryGetProperty(nameof(ExplorerEverythingQuickFindMaxResults), out _))
            settings.ExplorerEverythingQuickFindMaxResults = 150;
        if (!root.TryGetProperty(nameof(ExplorerEverythingQuickFindEnabled), out _))
            settings.ExplorerEverythingQuickFindEnabled = true;
        if (!root.TryGetProperty(nameof(FileJumpPickerEverythingFolderSearch), out _))
            settings.FileJumpPickerEverythingFolderSearch = true;
        if (!root.TryGetProperty(nameof(RecentFolderMaxCount), out _))
            settings.RecentFolderMaxCount = 50;
        if (!root.TryGetProperty(nameof(RecentFolderAutoAddMinCount), out _))
            settings.RecentFolderAutoAddMinCount = 1;
        settings.FolderFavorites ??= new List<FolderFavoriteEntry>();
        settings.FolderConfirmCounts ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        settings.RecentFolderSources ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        MigrateRecentFileDialogFolders(settings);
        settings.PasteSimulationMode = PasteSimulationModes.Normalize(settings.PasteSimulationMode);
        settings.PinyinFilterMode = PinyinFilterModes.Normalize(settings.PinyinFilterMode);
        if (!root.TryGetProperty(nameof(PinyinFilterIndexVersion), out _))
            settings.PinyinFilterIndexVersion = 0;
        NormalizePopupPanelSettings(settings);
    }

    private static bool ReadBooleanOrDefault(JsonElement root, string propertyName, bool defaultValue) =>
        root.TryGetProperty(propertyName, out var element)
        && element.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? element.GetBoolean()
            : defaultValue;

    private static bool? ReadNullableBoolean(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var element)
        && element.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? element.GetBoolean()
            : null;

    private static void PreserveCorruptPrimary(string path)
    {
        try
        {
            var copy = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(path, copy, overwrite: false);
        }
        catch { /* recovery must not fail merely because the corrupt copy cannot be retained */ }
    }

    private static void LoadPanelStateSafely(AppSettings settings)
    {
        try
        {
            PanelDataStore.LoadOrMigrateInto(settings);
        }
        catch (Exception ex)
        {
            // Keep configuration values already loaded from settings.json. In particular, never
            // replace the whole configuration with defaults because one panel file is unavailable.
            ClipboardDiagnosticsLog.Write("panel state load failed: " + ex.Message);
        }
    }

    private static void NormalizeFileJumpDialogAutoOpen(AppSettings settings)
    {
        var openList = settings.FileJumpPickerOpenWhenDialogForeground || settings.FileJumpPickerAutoPopup;
        settings.FileJumpPickerOpenWhenDialogForeground = openList;
        settings.FileJumpPickerAutoPopup = openList;
    }

    private static void MigrateRecentFileDialogFolders(AppSettings settings)
    {
        settings.RecentFileDialogFolders ??= new List<string>();
        settings.ExclusionApps ??= new List<string>();
        settings.RecentFileDialogFolders.RemoveAll(string.IsNullOrWhiteSpace);
        if (settings.RecentFileDialogFolders.Count == 0 && !string.IsNullOrWhiteSpace(settings.LastFileDialogFolder))
        {
            try
            {
                var normalized = Path.GetFullPath(settings.LastFileDialogFolder.Trim());
                if (Directory.Exists(normalized))
                    settings.RecentFileDialogFolders.Add(normalized);
            }
            catch { /* ignore invalid legacy path */ }
        }

        if (settings.RecentFileDialogFolders.Count > 0)
            settings.LastFileDialogFolder = settings.RecentFileDialogFolders[0].Trim();
        settings.ApplyRecentFolderLimit();
    }

    internal static void MigrateExplorerTransferHotkeyDefaults(AppSettings settings, JsonElement root)
    {
        var hasCurrentVersion = root.TryGetProperty(
                                    nameof(ExplorerTransferHotkeyDefaultsVersion),
                                    out var versionElement)
                                && versionElement.TryGetInt32(out var version)
                                && version >= 2;
        if (hasCurrentVersion) return;

        var controlAlt = Win32.MOD_CONTROL | Win32.MOD_ALT;
        if (settings.ExplorerCopyToHotkeyModifiers == controlAlt
            && settings.ExplorerCopyToHotkeyKey == 0x43
            && settings.ExplorerMoveToHotkeyModifiers == controlAlt
            && settings.ExplorerMoveToHotkeyKey == 0x4D)
        {
            settings.ExplorerCopyToHotkeyKey = 0x44;
        }
        settings.ExplorerTransferHotkeyDefaultsVersion = 2;
    }

    internal static void MigrateExplorerQuickFindHotkeyDefaults(AppSettings settings, JsonElement root)
    {
        var hasCurrentVersion = root.TryGetProperty(
                                    nameof(ExplorerQuickFindHotkeyDefaultsVersion),
                                    out var versionElement)
                                && versionElement.TryGetInt32(out var version)
                                && version >= 2;
        if (hasCurrentVersion) return;

        var controlAlt = Win32.MOD_CONTROL | Win32.MOD_ALT;
        if (settings.ExplorerQuickFindHotkeyModifiers == controlAlt
            && settings.ExplorerQuickFindHotkeyKey == 0x46)
        {
            settings.ExplorerQuickFindHotkeyKey = 0x4C;
        }
        settings.ExplorerQuickFindHotkeyDefaultsVersion = 2;
    }
}
