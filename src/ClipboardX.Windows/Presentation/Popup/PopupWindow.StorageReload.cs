namespace ClipboardManager;

public partial class PopupWindow
{
    public void PrepareForStorageMigration(bool suspendDataWriters)
    {
        CancelPendingSearchRefresh();
        if (_activeTargetFolderPicker != null)
            _activeTargetFolderPicker.Close();
        if (_activeFileJumpPicker != null)
            CloseOrAbandonFileJumpPicker(_activeFileJumpPicker);
#if CLIPX_CLIPBOARD
        if (suspendDataWriters)
        {
            _imageOcrQueue?.Stop();
            _imageOcrQueue = null;
        }
#endif
    }

    /// <summary>Rebinds panel state and the history database after an in-process storage cutover.</summary>
    public void ReloadStorage(AppSettings settings)
    {
        CancelPendingSearchRefresh();
#if CLIPX_CLIPBOARD
        _imageOcrQueue?.Stop();
        _imageOcrQueue = null;
#endif
        _historyStore = new ClipboardHistoryStore();
        _allItems.Clear();
        _displayItems.Clear();
        _quickPastes = settings.QuickPastes;
        _appSettings = settings;
        _maxItems = settings.MaxItems;

#if CLIPX_CLIPBOARD
        LoadHistoryFromStore();
        LoadQuickPastes();
        InitializeFilterFromLoadedItems();
        _imageOcrQueue = new ImageOcrQueue(_historyStore, Dispatcher);
        _imageOcrQueue.EnqueueBackfill(_allItems, settings, OnImageOcrEntryUpdated);
#else
        LoadQuickPastes();
#endif
        UpdateEmptyState();
    }
}
