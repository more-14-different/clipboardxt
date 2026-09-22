namespace ClipboardManager;

public partial class AppSettings
{
    public AppSettings ShallowCopy() => new()
    {
        UiLanguage = UiLanguage,
        RememberClipboardPanelOperationState = RememberClipboardPanelOperationState,
        RememberFileJumpPanelOperationState = RememberFileJumpPanelOperationState,
        RememberExplorerQuickFindPanelOperationState = RememberExplorerQuickFindPanelOperationState,
        RememberClipboardHotkeyPanelOperationStateOverride = RememberClipboardHotkeyPanelOperationStateOverride,
        RememberManualFileJumpPanelOperationStateOverride = RememberManualFileJumpPanelOperationStateOverride,
        RememberAutomaticFileJumpPanelOperationStateOverride = RememberAutomaticFileJumpPanelOperationStateOverride,
        RememberTargetFolderPanelOperationStateOverride = RememberTargetFolderPanelOperationStateOverride,
        RememberExplorerTypingQuickFindPanelOperationStateOverride = RememberExplorerTypingQuickFindPanelOperationStateOverride,
        RememberExplorerHotkeyQuickFindPanelOperationStateOverride = RememberExplorerHotkeyQuickFindPanelOperationStateOverride,
        MaxItems = MaxItems,
        MaxImageItems = MaxImageItems,
        MaxImageSizeBytes = MaxImageSizeBytes,
        SearchColdArchives = SearchColdArchives,
        HotkeyModifiers = HotkeyModifiers,
        HotkeyKey = HotkeyKey,
        FileJumpHotkeyModifiers = FileJumpHotkeyModifiers,
        FileJumpHotkeyKey = FileJumpHotkeyKey,
        FileJumpPickerShowDelayMs = FileJumpPickerShowDelayMs,
        FileJumpPickerFollowMode = FileJumpPickerFollowModes.Normalize(FileJumpPickerFollowMode),
        FileJumpPickerAutoPopup = FileJumpPickerAutoPopup,
        FileJumpPickerOpenWhenDialogForeground = FileJumpPickerOpenWhenDialogForeground,
        FileJumpAutoSyncOnReturn = FileJumpAutoSyncOnReturn,
        EnableShellNavigateInject = EnableShellNavigateInject,
        FileJumpAutoOnFirstClick = FileJumpAutoOnFirstClick,
        Theme = Theme,
        PopupPosition = PopupPosition,
        PopupOpacity = PopupOpacity,
        HideOnSameAppClick = HideOnSameAppClick,
        PasteRequiresDoubleClick = PasteRequiresDoubleClick,
        RunAtStartup = RunAtStartup,
        RunAsAdministrator = RunAsAdministrator,
        PasteSimulationMode = PasteSimulationMode,
        CheckUpdatesOnStartup = CheckUpdatesOnStartup,
        ReplaceSystemWinV = ReplaceSystemWinV,
        ClearHistoryOnExit = ClearHistoryOnExit,
        ImageOcrEnabled = ImageOcrEnabled,
        PinyinFilterMode = PinyinFilterModes.Normalize(PinyinFilterMode),
        PinyinFilterIndexVersion = PinyinFilterIndexVersion,
        LastStartupUpdateNotifiedTag = LastStartupUpdateNotifiedTag,
        PreviewMaxLines = PreviewMaxLines,
        PopupPanelWidth = PopupPanelWidth,
        PopupPanelMaxHeight = PopupPanelMaxHeight,
        PopupPanelHeight = PopupPanelHeight,
        FileJumpPickerWidth = FileJumpPickerWidth,
        FileJumpPickerMaxHeight = FileJumpPickerMaxHeight,
        FileJumpPickerHeight = FileJumpPickerHeight,
        ExplorerQuickFindWidth = ExplorerQuickFindWidth,
        ExplorerQuickFindMaxHeight = ExplorerQuickFindMaxHeight,
        ExplorerQuickFindHeight = ExplorerQuickFindHeight,
        PopupPageItems = PopupPageItems,
        PanelPageScrollUpModifiers = PanelPageScrollUpModifiers,
        PanelPageScrollUpKey = PanelPageScrollUpKey,
        PanelPageScrollDownModifiers = PanelPageScrollDownModifiers,
        PanelPageScrollDownKey = PanelPageScrollDownKey,
        StarToggleHotkeyModifiers = StarToggleHotkeyModifiers,
        StarToggleHotkeyKey = StarToggleHotkeyKey,
        ClipboardPasteHotkeyModifiers = ClipboardPasteHotkeyModifiers,
        ClipboardPasteHotkeyKey = ClipboardPasteHotkeyKey,
        ClipboardPasteAsFileHotkeyModifiers = ClipboardPasteAsFileHotkeyModifiers,
        ClipboardPasteAsFileHotkeyKey = ClipboardPasteAsFileHotkeyKey,
        ClipboardExportToHotkeyModifiers = ClipboardExportToHotkeyModifiers,
        ClipboardExportToHotkeyKey = ClipboardExportToHotkeyKey,
        ClipboardPasteJsonHotkeyModifiers = ClipboardPasteJsonHotkeyModifiers,
        ClipboardPasteJsonHotkeyKey = ClipboardPasteJsonHotkeyKey,
        ClipboardEditTextHotkeyModifiers = ClipboardEditTextHotkeyModifiers,
        ClipboardEditTextHotkeyKey = ClipboardEditTextHotkeyKey,
        ClipboardShortcutPhraseHotkeyModifiers = ClipboardShortcutPhraseHotkeyModifiers,
        ClipboardShortcutPhraseHotkeyKey = ClipboardShortcutPhraseHotkeyKey,
        ClipboardDeleteHotkeyModifiers = ClipboardDeleteHotkeyModifiers,
        ClipboardDeleteHotkeyKey = ClipboardDeleteHotkeyKey,
        FileJumpFavoriteHotkeyModifiers = FileJumpFavoriteHotkeyModifiers,
        FileJumpFavoriteHotkeyKey = FileJumpFavoriteHotkeyKey,
        FileJumpEditPhraseHotkeyModifiers = FileJumpEditPhraseHotkeyModifiers,
        FileJumpEditPhraseHotkeyKey = FileJumpEditPhraseHotkeyKey,
        FileJumpRemoveRecentHotkeyModifiers = FileJumpRemoveRecentHotkeyModifiers,
        FileJumpRemoveRecentHotkeyKey = FileJumpRemoveRecentHotkeyKey,
        ExplorerCopyToHotkeyModifiers = ExplorerCopyToHotkeyModifiers,
        ExplorerCopyToHotkeyKey = ExplorerCopyToHotkeyKey,
        ExplorerMoveToHotkeyModifiers = ExplorerMoveToHotkeyModifiers,
        ExplorerMoveToHotkeyKey = ExplorerMoveToHotkeyKey,
        ExplorerQuickFavoriteHotkeyModifiers = ExplorerQuickFavoriteHotkeyModifiers,
        ExplorerQuickFavoriteHotkeyKey = ExplorerQuickFavoriteHotkeyKey,
        ExplorerTransferHotkeyDefaultsVersion = ExplorerTransferHotkeyDefaultsVersion,
        PanelModifierKey = PanelModifierKey,
        BatchPasteMode = BatchPasteMode,
        BatchModeCycleHotkeyModifiers = BatchModeCycleHotkeyModifiers,
        BatchModeCycleHotkeyKey = BatchModeCycleHotkeyKey,
        BatchPasteMergeText = BatchPasteMergeText,
        BatchQueueAutoSwitchToNormalAfterQueueDone = BatchQueueAutoSwitchToNormalAfterQueueDone,
        CopyStartedSoundPath = CopyStartedSoundPath ?? "",
        CopySucceededSoundPath = CopySucceededSoundPath ?? "",
        PasteStartedSoundPath = PasteStartedSoundPath ?? "",
        PasteSucceededSoundPath = PasteSucceededSoundPath ?? "",
        NormalModeSoundPath = NormalModeSoundPath ?? "",
        FifoModeSoundPath = FifoModeSoundPath ?? "",
        LifoModeSoundPath = LifoModeSoundPath ?? "",
        QuickPastes = QuickPastes.Select(q => new QuickPasteEntry { Phrase = q.Phrase, Content = q.Content }).ToList(),
        FolderFavorites = FolderFavorites.Select(f => new FolderFavoriteEntry { Phrase = f.Phrase, Path = f.Path }).ToList(),
        LastFileDialogFolder = LastFileDialogFolder,
        RecentFileDialogFolders = RecentFileDialogFolders.ToList(),
        RecentFolderMaxCount = RecentFolderMaxCount,
        RecentFolderAutoAddMinCount = RecentFolderAutoAddMinCount,
        FolderConfirmCounts = FolderConfirmCounts != null
            ? new Dictionary<string, int>(FolderConfirmCounts, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
        RecentFolderSources = RecentFolderSources != null
            ? new Dictionary<string, string>(RecentFolderSources, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        ExplorerEverythingQuickFindEnabled = ExplorerEverythingQuickFindEnabled,
        ExplorerQuickFindHotkeyModifiers = ExplorerQuickFindHotkeyModifiers,
        ExplorerQuickFindHotkeyKey = ExplorerQuickFindHotkeyKey,
        ExplorerQuickFindHotkeyDefaultsVersion = ExplorerQuickFindHotkeyDefaultsVersion,
        ExplorerEverythingQuickFindMaxResults = ExplorerEverythingQuickFindMaxResults,
        FileJumpPickerEverythingFolderSearch = FileJumpPickerEverythingFolderSearch,
        UseFindXSearch = UseFindXSearch,
        ExplorerQuickFindOpenMode = ExplorerQuickFindOpenMode,
        ExclusionApps = ExclusionApps.ToList(),
        KeyPassthroughEnabled = KeyPassthroughEnabled,
        KeyPassthroughModifierMask = KeyPassthroughModifierMask,
        KeyPassthroughKeepPanelKeys = KeyPassthroughKeepPanelKeys,
        KeyPassthroughRules = KeyPassthroughRules
            .Select(r => new KeyPassthroughRule { Modifiers = r.Modifiers, Key = r.Key })
            .ToList()
    };

    internal void ApplyEditableSettingsFrom(AppSettings source)
    {
        UiLanguage = ClipboardManager.UiLanguage.Normalize(source.UiLanguage);
        RememberClipboardPanelOperationState = source.RememberClipboardPanelOperationState;
        RememberFileJumpPanelOperationState = source.RememberFileJumpPanelOperationState;
        RememberExplorerQuickFindPanelOperationState = source.RememberExplorerQuickFindPanelOperationState;
        RememberClipboardHotkeyPanelOperationStateOverride =
            source.RememberClipboardHotkeyPanelOperationStateOverride;
        RememberManualFileJumpPanelOperationStateOverride =
            source.RememberManualFileJumpPanelOperationStateOverride;
        RememberAutomaticFileJumpPanelOperationStateOverride =
            source.RememberAutomaticFileJumpPanelOperationStateOverride;
        RememberTargetFolderPanelOperationStateOverride =
            source.RememberTargetFolderPanelOperationStateOverride;
        RememberExplorerTypingQuickFindPanelOperationStateOverride =
            source.RememberExplorerTypingQuickFindPanelOperationStateOverride;
        RememberExplorerHotkeyQuickFindPanelOperationStateOverride =
            source.RememberExplorerHotkeyQuickFindPanelOperationStateOverride;
        foreach (var kind in Enum.GetValues<FileJumpPanelOperationKind>())
        {
            if (!ShouldRememberFileJumpPanelOperationState(kind))
                PanelOperationStates.ClearFileJump(kind);
        }
        foreach (var kind in Enum.GetValues<ExplorerQuickFindPanelOperationKind>())
        {
            if (!ShouldRememberExplorerQuickFindPanelOperationState(kind))
                PanelOperationStates.ClearExplorerQuickFind(kind);
        }
        MaxItems = source.MaxItems;
        MaxImageItems = source.MaxImageItems;
        MaxImageSizeBytes = source.MaxImageSizeBytes;
        SearchColdArchives = source.SearchColdArchives;
        HotkeyModifiers = source.HotkeyModifiers;
        HotkeyKey = source.HotkeyKey;
        FileJumpHotkeyModifiers = source.FileJumpHotkeyModifiers;
        FileJumpHotkeyKey = source.FileJumpHotkeyKey;
        FileJumpPickerShowDelayMs = source.FileJumpPickerShowDelayMs;
        FileJumpPickerFollowMode = FileJumpPickerFollowModes.Normalize(source.FileJumpPickerFollowMode);
        FileJumpPickerAutoPopup = source.FileJumpPickerAutoPopup;
        FileJumpPickerOpenWhenDialogForeground = source.FileJumpPickerOpenWhenDialogForeground;
        FileJumpAutoSyncOnReturn = source.FileJumpAutoSyncOnReturn;
        EnableShellNavigateInject = source.EnableShellNavigateInject;
        FileJumpAutoOnFirstClick = source.FileJumpAutoOnFirstClick;
        Theme = source.Theme;
        PopupPosition = source.PopupPosition;
        PopupOpacity = source.PopupOpacity;
        HideOnSameAppClick = source.HideOnSameAppClick;
        PasteRequiresDoubleClick = source.PasteRequiresDoubleClick;
        RunAtStartup = source.RunAtStartup;
        RunAsAdministrator = source.RunAsAdministrator;
        PasteSimulationMode = PasteSimulationModes.Normalize(source.PasteSimulationMode);
        CheckUpdatesOnStartup = source.CheckUpdatesOnStartup;
        ReplaceSystemWinV = source.ReplaceSystemWinV;
        ClearHistoryOnExit = source.ClearHistoryOnExit;
        ImageOcrEnabled = source.ImageOcrEnabled;
        PreviewMaxLines = source.PreviewMaxLines;
        PopupPanelWidth = source.PopupPanelWidth;
        PopupPanelMaxHeight = source.PopupPanelMaxHeight;
        FileJumpPickerMaxHeight = source.FileJumpPickerMaxHeight;
        ExplorerQuickFindMaxHeight = source.ExplorerQuickFindMaxHeight;
        PopupPageItems = source.PopupPageItems;
        PanelPageScrollUpModifiers = source.PanelPageScrollUpModifiers;
        PanelPageScrollUpKey = source.PanelPageScrollUpKey;
        PanelPageScrollDownModifiers = source.PanelPageScrollDownModifiers;
        PanelPageScrollDownKey = source.PanelPageScrollDownKey;
        StarToggleHotkeyModifiers = source.StarToggleHotkeyModifiers;
        StarToggleHotkeyKey = source.StarToggleHotkeyKey;
        ClipboardPasteHotkeyModifiers = source.ClipboardPasteHotkeyModifiers;
        ClipboardPasteHotkeyKey = source.ClipboardPasteHotkeyKey;
        ClipboardPasteAsFileHotkeyModifiers = source.ClipboardPasteAsFileHotkeyModifiers;
        ClipboardPasteAsFileHotkeyKey = source.ClipboardPasteAsFileHotkeyKey;
        ClipboardExportToHotkeyModifiers = source.ClipboardExportToHotkeyModifiers;
        ClipboardExportToHotkeyKey = source.ClipboardExportToHotkeyKey;
        ClipboardPasteJsonHotkeyModifiers = source.ClipboardPasteJsonHotkeyModifiers;
        ClipboardPasteJsonHotkeyKey = source.ClipboardPasteJsonHotkeyKey;
        ClipboardEditTextHotkeyModifiers = source.ClipboardEditTextHotkeyModifiers;
        ClipboardEditTextHotkeyKey = source.ClipboardEditTextHotkeyKey;
        ClipboardShortcutPhraseHotkeyModifiers = source.ClipboardShortcutPhraseHotkeyModifiers;
        ClipboardShortcutPhraseHotkeyKey = source.ClipboardShortcutPhraseHotkeyKey;
        ClipboardDeleteHotkeyModifiers = source.ClipboardDeleteHotkeyModifiers;
        ClipboardDeleteHotkeyKey = source.ClipboardDeleteHotkeyKey;
        FileJumpFavoriteHotkeyModifiers = source.FileJumpFavoriteHotkeyModifiers;
        FileJumpFavoriteHotkeyKey = source.FileJumpFavoriteHotkeyKey;
        FileJumpEditPhraseHotkeyModifiers = source.FileJumpEditPhraseHotkeyModifiers;
        FileJumpEditPhraseHotkeyKey = source.FileJumpEditPhraseHotkeyKey;
        FileJumpRemoveRecentHotkeyModifiers = source.FileJumpRemoveRecentHotkeyModifiers;
        FileJumpRemoveRecentHotkeyKey = source.FileJumpRemoveRecentHotkeyKey;
        ExplorerCopyToHotkeyModifiers = source.ExplorerCopyToHotkeyModifiers;
        ExplorerCopyToHotkeyKey = source.ExplorerCopyToHotkeyKey;
        ExplorerMoveToHotkeyModifiers = source.ExplorerMoveToHotkeyModifiers;
        ExplorerMoveToHotkeyKey = source.ExplorerMoveToHotkeyKey;
        ExplorerQuickFavoriteHotkeyModifiers = source.ExplorerQuickFavoriteHotkeyModifiers;
        ExplorerQuickFavoriteHotkeyKey = source.ExplorerQuickFavoriteHotkeyKey;
        PanelModifierKey = source.PanelModifierKey;
        BatchModeCycleHotkeyModifiers = source.BatchModeCycleHotkeyModifiers;
        BatchModeCycleHotkeyKey = source.BatchModeCycleHotkeyKey;
        BatchPasteMergeText = source.BatchPasteMergeText;
        BatchQueueAutoSwitchToNormalAfterQueueDone = source.BatchQueueAutoSwitchToNormalAfterQueueDone;
        CopyStartedSoundPath = source.CopyStartedSoundPath ?? "";
        CopySucceededSoundPath = source.CopySucceededSoundPath ?? "";
        PasteStartedSoundPath = source.PasteStartedSoundPath ?? "";
        PasteSucceededSoundPath = source.PasteSucceededSoundPath ?? "";
        NormalModeSoundPath = source.NormalModeSoundPath ?? "";
        FifoModeSoundPath = source.FifoModeSoundPath ?? "";
        LifoModeSoundPath = source.LifoModeSoundPath ?? "";
        RecentFolderMaxCount = source.RecentFolderMaxCount;
        RecentFolderAutoAddMinCount = source.RecentFolderAutoAddMinCount;
        ExplorerEverythingQuickFindEnabled = source.ExplorerEverythingQuickFindEnabled;
        ExplorerQuickFindHotkeyModifiers = source.ExplorerQuickFindHotkeyModifiers;
        ExplorerQuickFindHotkeyKey = source.ExplorerQuickFindHotkeyKey;
        ExplorerEverythingQuickFindMaxResults = source.ExplorerEverythingQuickFindMaxResults;
        FileJumpPickerEverythingFolderSearch = source.FileJumpPickerEverythingFolderSearch;
        UseFindXSearch = source.UseFindXSearch;
        ExplorerQuickFindOpenMode = source.ExplorerQuickFindOpenMode;
        ExclusionApps = source.ExclusionApps.ToList();
        KeyPassthroughEnabled = source.KeyPassthroughEnabled;
        KeyPassthroughModifierMask = source.KeyPassthroughModifierMask;
        KeyPassthroughKeepPanelKeys = source.KeyPassthroughKeepPanelKeys;
        KeyPassthroughRules = source.KeyPassthroughRules
            .Select(r => new KeyPassthroughRule { Modifiers = r.Modifiers, Key = r.Key })
            .ToList();
    }
}

