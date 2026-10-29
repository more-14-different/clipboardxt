using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClipboardManager.Models;
using ClipboardManager.Services;
using Media = System.Windows.Media;
using Orientation = System.Windows.Controls.Orientation;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void SyncJumpActionPanel()
    {
        var row = GetFocusedRow();
        var selectedPaths = GetSelectedPaths();
        var selectedCount = selectedPaths.Count;
        var isBatchPath = selectedCount > 1;

        // Building/rebuilding the action menu is presentation work. Avoid probing
        // network/removable paths here (especially once per item in a batch);
        // concrete actions validate their inputs when they execute.
        var selectedFolders = GetSelectedFolderPaths(requireExisting: false);
        var folderCount = selectedFolders.Count;
        var hasFolderSelection = folderCount > 0;
        var isBatchFolder = folderCount > 1;

        var selectedRows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (selectedRows.Count == 0 && row != null)
            selectedRows = [row];

        var unfavCount = selectedRows.Count(r => !r.IsFavorite);
        var favCount = selectedRows.Count(r => r.IsFavorite);
        var recentCount = selectedRows.Count(r => r.IsRecentFolder);

        var canQuickFind = !IsTargetFolderMode
            && ItemsList.SelectedItems.Count == 1
            && row != null;

        string commitText;
        bool isBatchCommit;
        if (IsTargetFolderMode)
        {
            var baseLabel = _purpose.ActionLabel();
            commitText = UiLanguage.FormatBatch(baseLabel, selectedCount);
            isBatchCommit = isBatchPath;
        }
        else if (_isStandaloneMode)
        {
            commitText = UiLanguage.FormatBatch("打开文件夹", folderCount);
            isBatchCommit = isBatchFolder;
        }
        else
        {
            commitText = UiLanguage.T(_autoForegroundStickyMode ? "切换目录" : "跳转到目录");
            isBatchCommit = false;
        }

        var transferBaseText = _isStandaloneMode ? "粘贴路径" : "复制路径";
        var transferText = UiLanguage.FormatBatch(transferBaseText, selectedCount);
        var hasTransferSelection = selectedCount > 0;
        var revealText = UiLanguage.FormatBatch("在资源管理器中定位", folderCount);

        var pathItemPresentation = SelectedPathItemPresentation.Create(PanelPathItemKind.Folder);
        var normalOpenFolderLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenNormally, folderCount);
        var adminOpenFolderLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenAsAdministrator, folderCount);
        var helixLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenWithHelix, folderCount);
        var zedLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenWithZed, folderCount);
        var ghosttyLabel = UiLanguage.FormatBatch("Ghostty 终端", folderCount);
        var ghosttyAdminLabel = UiLanguage.FormatBatch("Ghostty 终端 (管理员)", folderCount);
        var windowsTerminalLabel = UiLanguage.FormatBatch("Windows Terminal", folderCount);
        var windowsTerminalAdminLabel = UiLanguage.FormatBatch("Windows Terminal (管理员)", folderCount);
        var rioLabel = UiLanguage.FormatBatch("Rio 终端", folderCount);
        var rioAdminLabel = UiLanguage.FormatBatch("Rio 终端 (管理员)", folderCount);
        var codexLabel = UiLanguage.FormatBatch("codext resume", folderCount);
        var codexAdminLabel = UiLanguage.FormatBatch("codext resume (管理员)", folderCount);
        var agyLabel = UiLanguage.FormatBatch("agy --dangerously-skip-permissions", folderCount);
        var agyAdminLabel = UiLanguage.FormatBatch("agy --dangerously-skip-permissions (管理员)", folderCount);

        var copyLabel = UiLanguage.FormatBatch("ClipboardX 复制到…", selectedCount);
        var moveLabel = UiLanguage.FormatBatch("ClipboardX 移动到…", selectedCount);
        var copyItemsToClipboardLabel = UiLanguage.FormatBatch(
            SelectedItemActionLabels.Create(PanelPathItemKind.Folder).CopyToClipboard,
            selectedCount);
        var addFavLabel = UiLanguage.FormatBatch("加入收藏", unfavCount);
        var removeFavLabel = UiLanguage.FormatBatch("移除收藏", favCount);
        var removeRecentLabel = UiLanguage.FormatBatch("移除常用路径", recentCount);
        var keywordCount = selectedRows.Count;

        JumpActionMenuView.SetItems([
            // Group 0: 核心动作 / 路径流转
            new("transfer_group", transferText, null, CommandIconKind.Paste, group: 0,
                isVisible: !IsTargetFolderMode,
                isEnabled: row != null,
                isBatch: isBatchPath,
                subItems:
                [
                    new("transfer_quoted_full_path", UiLanguage.FormatBatch("粘贴带引号的完整路径", selectedCount), "Ctrl+Enter", CommandIconKind.Paste, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.QuotedFullPath),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("transfer_full_path", UiLanguage.FormatBatch("粘贴完整路径", selectedCount), "Alt+V", CommandIconKind.Paste, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.FullPath),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("transfer_parent_path", UiLanguage.FormatBatch("粘贴父路径", selectedCount), null, CommandIconKind.Paste, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.ParentPath),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("transfer_quoted_parent_path", UiLanguage.FormatBatch("粘贴带引号的父路径", selectedCount), null, CommandIconKind.Paste, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.QuotedParentPath),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("transfer_folder_name", UiLanguage.FormatBatch("粘贴文件夹名", selectedCount), null, CommandIconKind.Text, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.ItemName),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("transfer_parent_folder_name", UiLanguage.FormatBatch("粘贴父文件夹名", selectedCount), null, CommandIconKind.Text, group: 0,
                        () => ExecuteTransferPathFormat(PanelPathTextFormat.ParentFolderName),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath)
                ]),
            new("commit", commitText, "Enter", CommandIconKind.Folder, group: 0,
                () => CtxCommitSelection_Click(this, new RoutedEventArgs()),
                isVisible: IsTargetFolderMode,
                isEnabled: row != null,
                isBatch: isBatchCommit),
            new("open_folder_group", commitText, null, CommandIconKind.Folder, group: 0,
                isVisible: !IsTargetFolderMode,
                isEnabled: row != null,
                isBatch: isBatchCommit,
                subItems:
                [
                    new("commit", _isStandaloneMode ? normalOpenFolderLabel : commitText, "Enter", CommandIconKind.Folder, group: 0,
                        () => CtxCommitSelection_Click(this, new RoutedEventArgs()),
                        isEnabled: row != null,
                        isBatch: isBatchCommit),
                    new("open_folder_admin", adminOpenFolderLabel, "Alt+Shift+Enter", CommandIconKind.Folder, group: 0,
                        ExecuteOpenFoldersAsAdministrator,
                        isVisible: _isStandaloneMode,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("reveal_in_explorer", revealText, "Alt+Enter", CommandIconKind.Folder, group: 0,
                        ExecuteRevealInExplorer,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder)
                ]),
            new("open_editor_group", zedLabel, null, CommandIconKind.Edit, group: 0,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new("open_zed", zedLabel, "Alt+Z", CommandIconKind.Edit, group: 0,
                        ExecuteOpenZed,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_helix", helixLabel, "Alt+H", CommandIconKind.Text, group: 0,
                        ExecuteOpenHelix,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder)
                ]),
            new("open_terminal_group", ghosttyLabel, null, CommandIconKind.Terminal, group: 0,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new("open_ghostty", ghosttyLabel, null, CommandIconKind.Terminal, group: 0,
                        ExecuteOpenGhostty,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_ghostty_admin", ghosttyAdminLabel, null, CommandIconKind.Terminal, group: 0,
                        ExecuteOpenGhosttyAdmin,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_windows_terminal", windowsTerminalLabel, null, CommandIconKind.Terminal, group: 0,
                        ExecuteOpenWindowsTerminal,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_windows_terminal_admin", windowsTerminalAdminLabel, null, CommandIconKind.Terminal, group: 0,
                        ExecuteOpenWindowsTerminalAdmin,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_rio", rioLabel, "Alt+R", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenRio,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("open_rio_admin", rioAdminLabel, "Alt+Shift+R", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenRioAdmin,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder)
                ]),
            new("codex_resume_group", codexLabel, null, CommandIconKind.Terminal, group: 0,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new("codex_resume", codexLabel, "Alt+C", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenCodexResume,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("codex_resume_admin", codexAdminLabel, "Alt+Shift+C", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenCodexResumeAdmin,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder)
                ]),
            new("agy_skip_permissions_group", agyLabel, null, CommandIconKind.Terminal, group: 0,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new("agy_skip_permissions", agyLabel, "Alt+A", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenAgy,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder),
                    new("agy_skip_permissions_admin", agyAdminLabel, "Alt+Shift+A", CommandIconKind.Terminal, group: 0,
                        ExecuteOpenAgyAdmin,
                        isVisible: !IsTargetFolderMode && hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder)
                ]),

            // Group 1: 外部流转 / 筛选
            new("file_transfer_group", UiLanguage.FormatBatch("文件流转", selectedPaths.Count), null, pathItemPresentation.IconKind, group: 1,
                isVisible: CanRequestFileTransfer,
                isEnabled: hasTransferSelection,
                isBatch: isBatchPath,
                subItems:
                [
                    new("copy_items_to_clipboard", copyItemsToClipboardLabel, "Ctrl+Shift+C", CommandIconKind.Clipboard, group: 1,
                        () => _ = CopySelectedItemsToClipboardAsync(),
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("copy_to", copyLabel, _settings.ExplorerCopyToHotkeyDisplayName, pathItemPresentation.IconKind, group: 1,
                        () => CtxCopyTo_Click(this, new RoutedEventArgs()),
                        isVisible: CanRequestFileTransfer,
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath),
                    new("move_to", moveLabel, _settings.ExplorerMoveToHotkeyDisplayName, pathItemPresentation.IconKind, group: 1,
                        () => CtxMoveTo_Click(this, new RoutedEventArgs()),
                        isVisible: CanRequestFileTransfer,
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchPath)
                ]),
            new("quick_find", "在此文件夹中筛选…", _settings.ExplorerQuickFindHotkeyDisplayName, CommandIconKind.Search, group: 1,
                () => CtxExplorerQuickFind_Click(this, new RoutedEventArgs()),
                isVisible: !IsTargetFolderMode,
                isEnabled: canQuickFind),

            // Group 2: 收藏与短语
            new("add_favorite", addFavLabel, _settings.FileJumpFavoriteHotkeyDisplayName, CommandIconKind.Favorite, group: 2,
                () => CtxAddFavorite_Click(this, new RoutedEventArgs()),
                isVisible: unfavCount > 0,
                isBatch: unfavCount > 1),
            new("remove_favorite", removeFavLabel, _settings.FileJumpFavoriteHotkeyDisplayName, CommandIconKind.Favorite, group: 2,
                () => CtxRemoveFavorite_Click(this, new RoutedEventArgs()),
                isVisible: favCount > 0,
                isBatch: favCount > 1),
            new("folder_keywords_group", UiLanguage.FormatBatch("文件夹关键词", keywordCount), null, CommandIconKind.Edit, group: 2,
                isVisible: keywordCount > 0,
                isEnabled: keywordCount > 0,
                isBatch: keywordCount > 1,
                subItems:
                [
                    new("append_folder_keywords", UiLanguage.FormatBatch("追加关键词…", keywordCount), null, CommandIconKind.Edit,
                        action: () => EditKeywordsForCurrentSelection(TagMutationKind.Append), isBatch: keywordCount > 1),
                    new("set_folder_keywords", UiLanguage.FormatBatch("覆盖关键词…", keywordCount), _settings.FileJumpEditPhraseHotkeyDisplayName, CommandIconKind.Edit,
                        action: () => EditKeywordsForCurrentSelection(TagMutationKind.Set), isBatch: keywordCount > 1),
                    new("remove_folder_keywords", UiLanguage.FormatBatch("删除指定关键词…", keywordCount), null, CommandIconKind.Delete,
                        action: () => EditKeywordsForCurrentSelection(TagMutationKind.Remove), isEnabled: favCount > 0, isBatch: keywordCount > 1),
                    new("clear_folder_keywords", UiLanguage.FormatBatch("清空全部关键词", keywordCount), null, CommandIconKind.Delete,
                        action: () => ApplyFolderKeywordMutation(GetSelectedKeywordRows(), TagMutationKind.Clear, ""),
                        isEnabled: favCount > 0, isBatch: keywordCount > 1)
                ]),

            // Group 3: 常用记录
            new("remove_recent", removeRecentLabel, _settings.FileJumpRemoveRecentHotkeyDisplayName, CommandIconKind.Delete, group: 3,
                () => CtxRemoveRecentFolder_Click(this, new RoutedEventArgs()),
                isVisible: recentCount > 0,
                isBatch: recentCount > 1)
        ]);
    }

    private async Task CopySelectedItemsToClipboardAsync()
    {
        var sources = ShellFileTransferService.NormalizeSources(GetSelectedPaths());
        if (sources.Count == 0) return;

        if (!await FastClipboardFileDropWriter.TrySetAsync(NativeHandle, sources))
        {
            LocalizedMessageBox.Show(
                "未能将所选文件或文件夹复制到剪贴板。",
                "ClipboardX",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void CtxCommitSelection_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingSearchRefresh();
        if (IsTargetFolderMode)
        {
            if (GetFocusedRow() is { } row)
                CommitSelection(row.Path);
            return;
        }
        if (_isStandaloneMode)
        {
            var folderPaths = GetSelectedFolderPaths();
            if (folderPaths.Count > 1)
            {
                var validPaths = new List<string>();
                foreach (var path in folderPaths)
                {
                    if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
                    {
                        RecordPickerFolderUse(normalizedPath);
                        validPaths.Add(normalizedPath);
                    }
                }
                if (validPaths.Count == 0 && folderPaths.Count > 0)
                {
                    ShowUnavailableFolderWarning(folderPaths[0]);
                    return;
                }
                _dialogNavigationCoordinator.Invalidate();
                _suppressJumpHook = true;
                Close();
                _ = Task.Run(() =>
                    ShellItemLauncher.TryOpen(validPaths));
                return;
            }
        }
        if (GetFocusedRow() is { } singleRow)
            CommitSelection(singleRow.Path);
    }

    private void CtxTransferPath_Click(object sender, RoutedEventArgs e)
        => ExecuteTransferPathFormat(PanelPathTextFormat.FullPath);

    private void ExecuteTransferPathFormat(PanelPathTextFormat format)
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var selectedPaths = GetSelectedPaths();
        if (selectedPaths.Count == 0 && GetFocusedRow() is { } row)
            selectedPaths = [row.Path];
        if (selectedPaths.Count == 0) return;

        var text = PanelPathTextFormatter.Format(selectedPaths, format);
        if (text.Length == 0) return;
        foreach (var path in selectedPaths)
            RecordPickerFolderUse(path);
        ClearSearchText();
        CommitNavigateKeepOpen(text, pasteText: true, recordUse: false);
    }

    private void ExecuteRevealInExplorer()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;

        foreach (var path in paths)
        {
            if (ExplorerRevealLauncher.TryReveal(path))
                RecordPickerFolderUse(path);
        }
        Close();
    }

    private void ExecuteOpenFoldersAsAdministrator()
    {
        if (!_isStandaloneMode || IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;

        var validPaths = new List<string>();
        foreach (var path in paths)
        {
            if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                RecordPickerFolderUse(normalizedPath);
                validPaths.Add(normalizedPath);
            }
        }
        if (validPaths.Count == 0)
        {
            ShowUnavailableFolderWarning(paths[0]);
            return;
        }

        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Close();
        _ = Task.Run(() => ShellItemLauncher.TryOpen(validPaths, elevated: true));
    }

    private void ExecuteOpenHelix()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersWithExternalEditor(paths, isHelix: true);
    }

    private void ExecuteOpenZed()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersWithExternalEditor(paths, isHelix: false);
    }

    private void OpenFoldersWithExternalEditor(IReadOnlyList<string> paths, bool isHelix)
    {
        var validPaths = new List<string>();
        foreach (var path in paths)
        {
            if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                RecordPickerFolderUse(normalizedPath);
                validPaths.Add(normalizedPath);
            }
        }

        if (validPaths.Count == 0)
        {
            if (paths.Count > 0)
                ShowUnavailableFolderWarning(paths[0]);
            return;
        }

        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Close();

        _ = Task.Run(() =>
        {
            if (isHelix)
                ExternalEditorLauncher.OpenWithHelix(validPaths);
            else
                ExternalEditorLauncher.OpenWithZed(validPaths);
        });
    }

    private void OpenFolderWithExternalEditor(string path, bool isHelix) =>
        OpenFoldersWithExternalEditor([path], isHelix);

    internal IReadOnlyList<string> GetSelectedFolderPaths() =>
        GetSelectedFolderPaths(requireExisting: true);

    private IReadOnlyList<string> GetSelectedFolderPaths(bool requireExisting)
    {
        var selectedPaths = GetSelectedPaths();
        if (selectedPaths.Count == 0 && GetFocusedRow() is { } focused)
            selectedPaths = [focused.Path];

        return selectedPaths
            .Where(p => !string.IsNullOrWhiteSpace(p)
                && (!requireExisting || Directory.Exists(p)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void ExecuteOpenRio()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: false,
            terminalKind: ExternalEditorLauncher.TerminalKind.Rio);
    }

    private void ExecuteOpenGhostty()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: false,
            terminalKind: ExternalEditorLauncher.TerminalKind.Ghostty);
    }

    private void ExecuteOpenGhosttyAdmin()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: true,
            terminalKind: ExternalEditorLauncher.TerminalKind.Ghostty);
    }

    private void ExecuteOpenWindowsTerminal()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: false,
            terminalKind: ExternalEditorLauncher.TerminalKind.WindowsTerminal);
    }

    private void ExecuteOpenWindowsTerminalAdmin()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: true,
            terminalKind: ExternalEditorLauncher.TerminalKind.WindowsTerminal);
    }

    private void ExecuteOpenRioAdmin()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            null,
            elevated: true,
            terminalKind: ExternalEditorLauncher.TerminalKind.Rio);
    }

    private void ExecuteOpenCodexResume()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(paths, "codext resume", elevated: false);
    }

    private void ExecuteOpenCodexResumeAdmin()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(paths, "codext resume", elevated: true);
    }

    private void ExecuteOpenAgy()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            "agy --dangerously-skip-permissions",
            elevated: false);
    }

    private void ExecuteOpenAgyAdmin()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(
            paths,
            "agy --dangerously-skip-permissions",
            elevated: true);
    }

    private void OpenFoldersInTerminal(
        IReadOnlyList<string> paths,
        string? command,
        bool elevated,
        ExternalEditorLauncher.TerminalKind terminalKind = ExternalEditorLauncher.TerminalKind.Default)
    {
        var validPaths = new List<string>();
        foreach (var path in paths)
        {
            if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                RecordPickerFolderUse(normalizedPath);
                validPaths.Add(normalizedPath);
            }
        }

        if (validPaths.Count == 0)
        {
            if (paths.Count > 0)
                ShowUnavailableFolderWarning(paths[0]);
            return;
        }

        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Close();

        _ = Task.Run(() => ExternalEditorLauncher.OpenTerminalBatch(validPaths, command, elevated, terminalKind));
    }

    private void CtxCopyTo_Click(object sender, RoutedEventArgs e) =>
        RequestFileTransfer(ShellFileTransferOperation.Copy);

    private void CtxMoveTo_Click(object sender, RoutedEventArgs e) =>
        RequestFileTransfer(ShellFileTransferOperation.Move);

    private void CtxExplorerQuickFind_Click(object sender, RoutedEventArgs e) =>
        RequestExplorerQuickFind();

    private void CtxAddFavorite_Click(object sender, RoutedEventArgs e)
    {
        var selectedRows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (selectedRows.Count == 0 && GetFocusedRow() is { } focused)
            selectedRows = [focused];

        var toAdd = selectedRows.Where(r => !r.IsFavorite).ToList();
        if (toAdd.Count == 0) return;

        if (toAdd.Count == 1)
        {
            var row = toAdd[0];
            var def = GuessPhraseFromPath(row.Path);
            var phrase = PromptSimpleText("收藏关键词（用于 everything 筛选）", def);
            if (phrase == null) return;
            phrase = phrase.Trim();
            if (string.IsNullOrEmpty(phrase)) phrase = def;

            _settings.FolderFavorites.RemoveAll(f =>
                string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
            _settings.FolderFavorites.Add(new FolderFavoriteEntry { Phrase = phrase, Path = row.Path });
        }
        else
        {
            foreach (var row in toAdd)
            {
                _settings.FolderFavorites.RemoveAll(f =>
                    string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
                _settings.FolderFavorites.Add(new FolderFavoriteEntry { Phrase = GuessPhraseFromPath(row.Path), Path = row.Path });
            }
        }

        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r => string.Equals(r.Path, toAdd[0].Path, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxRemoveFavorite_Click(object sender, RoutedEventArgs e)
    {
        var selectedRows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (selectedRows.Count == 0 && GetFocusedRow() is { } focused)
            selectedRows = [focused];

        var toRemove = selectedRows.Where(r => r.IsFavorite).ToList();
        if (toRemove.Count == 0) return;

        foreach (var row in toRemove)
        {
            _settings.FolderFavorites.RemoveAll(f =>
                string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        }
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        SyncJumpPreviewWithSelection();
    }

    private void ToggleFavoriteForCurrentSelection()
    {
        var rows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (rows.Count == 0 && ItemsList.SelectedItem is FileJumpPickerRow selected)
            rows.Add(selected);
        ToggleFavoriteForRows(rows);
    }

    private void ToggleFavoriteForRows(IReadOnlyList<FileJumpPickerRow> rows)
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Path)) continue;
            if (!seen.Add(row.Path)) continue;
            paths.Add(row.Path);
        }
        if (paths.Count == 0) return;

        var shouldFavorite = paths.Any(path => !_settings.FolderFavorites.Any(f =>
            string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)));

        if (shouldFavorite)
        {
            foreach (var path in paths)
            {
                if (_settings.FolderFavorites.Any(f =>
                    string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _settings.FolderFavorites.Add(new FolderFavoriteEntry
                {
                    Phrase = GuessPhraseFromPath(path),
                    Path = path
                });
            }
        }
        else
        {
            _settings.FolderFavorites.RemoveAll(f => paths.Any(path =>
                string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)));
        }

        var keepPath = paths[0];
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r =>
            string.Equals(r.Path, keepPath, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxEditPhrase_Click(object sender, RoutedEventArgs e)
        => EditPhraseForCurrentSelection();

    private void EditPhraseForCurrentSelection() =>
        EditKeywordsForCurrentSelection(TagMutationKind.Set);

    private void EditKeywordsForCurrentSelection(TagMutationKind kind)
    {
        var rows = GetSelectedKeywordRows();
        if (rows.Count == 0) return;
        var title = kind switch
        {
            TagMutationKind.Append => "追加文件夹关键词",
            TagMutationKind.Remove => "删除指定文件夹关键词",
            _ => "覆盖文件夹关键词"
        };
        var initial = kind == TagMutationKind.Set && rows.Count == 1
            ? rows[0].Phrase ?? ""
            : "";
        var phrase = PromptSimpleText(title, initial);
        if (phrase == null) return;
        if (kind is TagMutationKind.Append or TagMutationKind.Remove
            && TagMutation.Parse(phrase).Count == 0)
            return;
        ApplyFolderKeywordMutation(rows, kind, phrase);
    }

    private List<FileJumpPickerRow> GetSelectedKeywordRows()
    {
        var rows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (rows.Count == 0 && GetFocusedRow() is { } focused)
            rows.Add(focused);
        return rows;
    }

    private void ApplyFolderKeywordMutation(
        IReadOnlyList<FileJumpPickerRow> rows,
        TagMutationKind kind,
        string requested)
    {
        var paths = rows.Select(row => row.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (paths.Length == 0) return;

        foreach (var path in paths)
        {
            var favorite = _settings.FolderFavorites.FirstOrDefault(item =>
                string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
            if (favorite == null)
            {
                favorite = new FolderFavoriteEntry { Path = path };
                _settings.FolderFavorites.Add(favorite);
            }
            favorite.Phrase = TagMutation.ApplyText(favorite.Phrase, kind, requested);
        }

        var keepPath = paths[0];
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r =>
            string.Equals(r.Path, keepPath, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxRemoveRecentFolder_Click(object sender, RoutedEventArgs e)
        => RemoveRecentForCurrentSelection();

    private void RemoveRecentForCurrentSelection()
    {
        var selectedRows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (selectedRows.Count == 0 && GetFocusedRow() is { } focused)
            selectedRows = [focused];

        var recentRows = selectedRows.Where(r => r.IsRecentFolder).ToList();
        if (recentRows.Count == 0) return;

        foreach (var row in recentRows)
        {
            _settings.RemoveRecentFileDialogFolder(row.Path);
            _collectorSnapshot.RemoveAll(c =>
                string.Equals(c.Path, row.Path, StringComparison.OrdinalIgnoreCase)
                && (c.Label.StartsWith("常用", StringComparison.OrdinalIgnoreCase)
                    || c.Label.StartsWith(UiLanguage.T("常用"), StringComparison.OrdinalIgnoreCase)
                    || c.Label.StartsWith("Recent", StringComparison.OrdinalIgnoreCase)));
        }
        BuildMasterList();
        RefreshFilter();
        SyncJumpPreviewWithSelection();
    }

    private static string GuessPhraseFromPath(string path)
    {
        try
        {
            var t = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.GetFileName(t);
        }
        catch { return "收藏"; }
    }

    private string? PromptSimpleText(string title, string initial)
    {
        var keywordCandidates = _settings.FolderFavorites
            .SelectMany(favorite => TagMutation.Parse(favorite.Phrase))
            .Where(phrase => !string.IsNullOrWhiteSpace(phrase))
            .Select(phrase => phrase.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var dlg = new Window
        {
            Title = title,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = TryFindResource("WindowBgBrush") as Media.Brush ?? System.Windows.SystemColors.WindowBrush,
        };
        var tb = new System.Windows.Controls.TextBox
        {
            Text = initial,
            Margin = new Thickness(14, 6, 14, 8),
            FontSize = 13,
            Padding = new Thickness(8, 6, 8, 6),
            Background = TryFindResource("SurfaceBrush") as Media.Brush,
            Foreground = TryFindResource("PrimaryText") as Media.Brush,
            BorderBrush = TryFindResource("ThemeBorder") as Media.Brush,
            CaretBrush = TryFindResource("PrimaryText") as Media.Brush,
        };
        var suggestions = new System.Windows.Controls.ListBox
        {
            MaxHeight = 150,
            Margin = new Thickness(14, 0, 14, 8),
            Padding = new Thickness(2),
            Background = TryFindResource("SurfaceBrush") as Media.Brush,
            Foreground = TryFindResource("PrimaryText") as Media.Brush,
            BorderBrush = TryFindResource("ThemeBorder") as Media.Brush,
            BorderThickness = new Thickness(1),
            Visibility = Visibility.Collapsed,
            Focusable = false
        };
        System.Windows.Controls.ScrollViewer.SetVerticalScrollBarVisibility(
            suggestions,
            System.Windows.Controls.ScrollBarVisibility.Auto);

        void RefreshSuggestions()
        {
            var matches = TagSuggestionMatcher.Match(
                keywordCandidates,
                tb.Text,
                tb.CaretIndex,
                TagSuggestionMatcher.TagSeparators);
            suggestions.ItemsSource = matches;
            suggestions.SelectedIndex = -1;
            suggestions.Visibility = matches.Count > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        void ApplySuggestion(string suggestion)
        {
            var replacement = TagSuggestionMatcher.Apply(
                tb.Text,
                tb.CaretIndex,
                suggestion,
                TagSuggestionMatcher.TagSeparators);
            tb.Text = replacement.Text;
            tb.CaretIndex = replacement.CaretIndex;
            tb.Focus();
            RefreshSuggestions();
        }

        void MoveSuggestion(int delta)
        {
            if (suggestions.Items.Count == 0) return;
            var count = suggestions.Items.Count;
            var current = suggestions.SelectedIndex;
            suggestions.SelectedIndex = current < 0
                ? (delta < 0 ? count - 1 : 0)
                : (current + delta + count) % count;
            suggestions.ScrollIntoView(suggestions.SelectedItem);
        }

        tb.TextChanged += (_, _) => RefreshSuggestions();
        tb.SelectionChanged += (_, _) => RefreshSuggestions();
        tb.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down)
            {
                MoveSuggestion(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                MoveSuggestion(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Tab && suggestions.Items.Count > 0)
            {
                ApplySuggestion((string)(suggestions.SelectedItem ?? suggestions.Items[0]));
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && suggestions.SelectedItem is string selected)
            {
                ApplySuggestion(selected);
                e.Handled = true;
            }
        };
        suggestions.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (suggestions.SelectedItem is not string selected) return;
            ApplySuggestion(selected);
            e.Handled = true;
        };
        string? result = null;
        var ok = new System.Windows.Controls.Button { Content = "确定", Width = 88, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new System.Windows.Controls.Button { Content = "取消", Width = 88, IsCancel = true };
        ok.Click += (_, _) => { result = tb.Text; dlg.DialogResult = true; };
        cancel.Click += (_, _) => { dlg.DialogResult = false; };
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(14, 4, 14, 14)
        };
        btnRow.Children.Add(ok);
        btnRow.Children.Add(cancel);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = title,
            Margin = new Thickness(14, 14, 14, 4),
            FontSize = 13,
            Foreground = TryFindResource("PrimaryText") as Media.Brush,
        });
        sp.Children.Add(tb);
        sp.Children.Add(suggestions);
        sp.Children.Add(btnRow);
        dlg.Content = sp;
        dlg.Loaded += (_, _) =>
        {
            tb.Focus();
            tb.CaretIndex = tb.Text.Length;
            RefreshSuggestions();
        };
        _suppressJumpHook = true;
        _suppressDismissForSubDialog = true;
        try
        {
            return dlg.ShowDialog() == true ? result?.Trim() : null;
        }
        finally
        {
            _suppressDismissForSubDialog = false;
            _suppressJumpHook = false;
        }
    }
}
