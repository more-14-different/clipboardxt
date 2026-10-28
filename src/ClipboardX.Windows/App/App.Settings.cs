using System.IO;
using System.Windows;

namespace ClipboardManager;

public partial class App
{
    private void OpenSettings()
    {
        var copy = _settings.ShallowCopy();
        var prevRunAsAdministrator = _settings.RunAsAdministrator;
        var window = new SettingsWindow(copy);
        window.ClearHistoryRequested += () => _popup?.ClearHistory();
        if (_popup != null)
        {
            window.Owner = _popup;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        window.ShowDialog();

        if (window.DialogResult != true) return;

        var dataRootWillChange = !string.Equals(
            Path.GetFullPath(window.RequestedDataRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(AppPaths.DataRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
        _popup?.PrepareForStorageMigration(dataRootWillChange);
        _settings.ApplyEditableSettingsFrom(copy);
        try
        {
            _settings.SaveSyncOrThrow();
        }
        catch (Exception ex)
        {
            if (dataRootWillChange)
                _popup?.ReloadStorage(_settings);
            LocalizedMessageBox.Show(
                "当前设置无法安全写入，未执行存储迁移。\n\n" + ex.Message,
                "保存失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        StorageMigrationService.MigrationResult? migration = null;
        try
        {
            migration = StorageMigrationService.MigrateAndCommit(
                window.RequestedConfigRoot,
                window.RequestedDataRoot);
            if (migration.ConfigChanged || migration.DataChanged)
            {
                CustomFileDialogStore.ReloadFromCurrentPath();
                _settings = AppSettings.Load();
#if CLIPX_FILEJUMP
                _explorerQuickFind?.Dispose();
                _explorerQuickFind = null;
#endif
                if (migration.DataChanged)
                    _popup?.ReloadStorage(_settings);
            }
        }
        catch (Exception ex)
        {
            if (migration != null)
            {
                try
                {
                    StorageMigrationService.RollBackLocations(migration.Previous);
                    CustomFileDialogStore.ReloadFromCurrentPath();
                    _settings = AppSettings.Load();
#if CLIPX_FILEJUMP
                    _explorerQuickFind?.Dispose();
                    _explorerQuickFind = null;
#endif
                    if (migration.DataChanged)
                        _popup?.ReloadStorage(_settings);
                }
                catch { /* keep the last successfully loaded in-memory state */ }
            }
            else if (dataRootWillChange)
            {
                // Migration failed before the bootstrap cutover. Resume the old database and OCR queue.
                _popup?.ReloadStorage(_settings);
            }
            LocalizedMessageBox.Show(
                "存储位置未切换，旧位置和当前数据均已保留。\n\n" + ex.Message,
                "存储迁移失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        UiLanguage.Set(_settings.UiLanguage);
        _settings.ApplyRecentFolderLimit();
        SystemClipboardHelper.SetSystemClipboardHistoryEnabled(!_settings.ReplaceSystemWinV);
#if CLIPX_FILEJUMP
        SyncExplorerQuickFindHook();
#endif
        StartupRegistration.Apply(_settings.RunAtStartup, _settings.RunAsAdministrator);
        _settings.Save();
        _popup?.ApplySettings(_settings);
#if CLIPX_CLIPBOARD
        ApplyBatchModeHotkeyAfterSettingsSaved();
#endif
        UpdateTrayTooltip();
        RefreshTrayIcon();
        UiLanguage.ApplyTo(_trayIcon?.ContextMenuStrip);

        if (prevRunAsAdministrator != copy.RunAsAdministrator)
            RestartAfterRunAsAdministratorChange(copy.RunAsAdministrator);
    }

    private void RestartAfterRunAsAdministratorChange(bool wantElevated)
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var elevated = ProcessElevation.IsCurrentProcessElevated();
        var restarted = wantElevated
            ? elevated
                ? ProcessElevation.TryStartSameExeCopy(args)
                : ProcessElevation.TryStartElevatedCopyAndExit(args)
            : elevated
                ? ProcessElevation.TryStartUnelevatedCopyAndExit(args)
                : ProcessElevation.TryStartSameExeCopy(args);
        if (restarted)
            Shutdown();
    }

#if CLIPX_CLIPBOARD
    private void SetPinyinFilterMode(string mode)
    {
        mode = PinyinFilterModes.Normalize(mode);
        if (_settings.PinyinFilterMode == mode) return;

        _settings.PinyinFilterMode = mode;
        _settings.PinyinFilterIndexVersion = PinyinFilterModes.CurrentIndexVersion;
        _popup?.ApplySettings(_settings);
        _popup?.RebuildPinyinSearchIndex(mode);
        _settings.Save();
    }

    private void EnsureBatchModeHotkeyHost()
    {
        if (_batchModeHotkeyHost != null) return;
        _batchModeHotkeyHost = new BatchModeCycleHotkeyHost();
        _batchModeHotkeyHost.IsForegroundAppExcluded = () => PopupWindow.IsForegroundAppExcluded(_settings);
        _batchModeHotkeyHost.CycleRequested += () =>
            Dispatcher.BeginInvoke(new Action(() => _popup?.CycleBatchPasteMode()));
    }

    /// <summary>设置已写入 _settings；若热键注册失败则回退并再次保存。</summary>
    private void ApplyBatchModeHotkeyAfterSettingsSaved()
    {
        EnsureBatchModeHotkeyHost();
        if (_batchModeHotkeyHost!.TryRegister(_settings.BatchModeCycleHotkeyModifiers, _settings.BatchModeCycleHotkeyKey))
            return;
        LocalizedMessageBox.Show(
            $"批量模式切换快捷键 {_settings.BatchModeCycleHotkeyDisplayName} 注册失败，已恢复原快捷键",
            "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        _settings.BatchModeCycleHotkeyModifiers = _batchModeHotkeyHost.CurrentModifiers;
        _settings.BatchModeCycleHotkeyKey = _batchModeHotkeyHost.CurrentKey;
        _settings.Save();
    }
#endif

#if CLIPX_FILEJUMP
    /// <summary>按设置安装或卸载资源管理器内 Everything 筛选钩子。</summary>
    private void SyncExplorerQuickFindHook()
    {
        if (!_settings.ExplorerEverythingQuickFindEnabled)
        {
            _explorerQuickFind?.Dispose();
            _explorerQuickFind = null;
            return;
        }

        _explorerQuickFind ??= new ExplorerQuickFindController(
            Dispatcher,
            _settings,
            () => _popup?.HasActivePanelForExplorerQuickFind == true,
            (operation, paths) =>
            {
                var sourceController = _explorerQuickFind;
                _popup?.BeginExplorerQuickFindTransfer(
                    operation,
                    paths,
                    result => sourceController?.ApplyFileTransferResult(operation, result));
            },
            (text, targetWindow) => _popup?.FileJumpStandalonePasteAsync(text, targetWindow)
                ?? Task.CompletedTask,
            chord =>
            {
                if (chord == ExplorerQuickFindPasteChord.ShiftInsert)
                    PopupWindow.SendShiftInsertPaste();
                else
                    PopupWindow.SendCtrlVPaste();
            });
        _popup?.ConfigureExplorerQuickFindInterop(
            () => _explorerQuickFind?.HasVisibleSession == true,
            text => _explorerQuickFind?.TryInsertClipboardText(text) == true,
            active => _explorerQuickFind?.SetClipboardOverlayActive(active),
            active => _explorerQuickFind?.SetTargetFolderOverlayActive(active),
            (folder, interactionTarget, parentLease, sequentialParentWindow) =>
            {
                if (_explorerQuickFind == null)
                {
                    parentLease?.Dispose();
                    return;
                }

                _explorerQuickFind.OpenScopedFolder(
                    folder,
                    interactionTarget,
                    parentLease,
                    sequentialParentWindow);
            },
            interactionTarget =>
                _explorerQuickFind?.OpenResolvingScopedFolder(interactionTarget) ?? 0,
            (token, folder, interactionTarget) =>
                _explorerQuickFind?.CompleteResolvingScopedFolder(
                    token,
                    folder,
                    interactionTarget),
            (text, interactionTarget) =>
                _explorerQuickFind?.TryQueueTextPasteSession(text, interactionTarget) == true);
        _popup?.ConfigureExplorerQuickFindExternalSinkInterop(
            () => _explorerQuickFind?.HasVisibleSession == true,
            text => _explorerQuickFind?.TryInsertExternalLauncherText(text) == true,
            active => _explorerQuickFind?.SetExternalLauncherOverlayActive(active));
        _explorerQuickFind.Start();
    }
#endif
}
