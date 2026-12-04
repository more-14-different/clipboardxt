using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClipboardManager.Services;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    public void MoveSelection(int delta, bool extendSelection = false)
    {
        if (ResultsList.Items.Count == 0) return;
        if (extendSelection)
        {
            var range = _selectionCursor.ExtendRange(
                ResultsList.Items.Count,
                ResultsList.SelectedIndex,
                delta,
                GetSelectedResultIndices());
            ReplaceSelectedIndices(range.Indices, range.FocusIndex);
            if (range.FocusIndex >= 0 && range.FocusIndex < ResultsList.Items.Count)
                ResultsList.ScrollIntoView(ResultsList.Items[range.FocusIndex]);
            QueueAuxiliaryPopupSync();
            return;
        }

        var index = _selectionCursor.MoveSingle(
            ResultsList.Items.Count,
            GetFocusedResultIndex() is var focusedIndex && focusedIndex >= 0
                ? focusedIndex
                : ResultsList.SelectedIndex < 0 ? 0 : ResultsList.SelectedIndex,
            delta);
        ResultsList.SelectedIndex = index;
        SetHitFocus(ResultsList.SelectedItem as QuickFindResultItem);
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
        QueueAuxiliaryPopupSync();
    }

    public void MoveSelectionPage(int direction)
    {
        if (ResultsList.Items.Count == 0) return;
        const int pageSize = 8;
        MoveSelection(direction * pageSize);
    }

    public void MoveSelectionToEnd(bool last)
    {
        if (ResultsList.Items.Count == 0) return;
        ResultsList.SelectedIndex = _selectionCursor.MoveSingleTo(
            ResultsList.Items.Count,
            last ? ResultsList.Items.Count - 1 : 0);
        SetHitFocus(ResultsList.SelectedItem as QuickFindResultItem);
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
        QueueAuxiliaryPopupSync();
    }

    public string? GetSelectedFullPath()
    {
        if (GetFocusedResultItem() is { FullPath: { Length: > 0 } path })
            return path;
        return null;
    }

    private QuickFindResultItem? GetFocusedResultItem()
    {
        if (_hoverFocusItem != null && ResultsList.Items.Contains(_hoverFocusItem))
            return _hoverFocusItem;

        var index = GetFocusedResultIndex();
        return index >= 0
            ? ResultsList.Items[index] as QuickFindResultItem
            : ResultsList.SelectedItem as QuickFindResultItem;
    }

    private int GetFocusedResultIndex()
    {
        var index = _selectionCursor.MouseAnchor;
        return index >= 0 && index < ResultsList.Items.Count
            ? index
            : ResultsList.SelectedIndex;
    }

    public IReadOnlyList<string> GetSelectedFullPaths() =>
        PanelPathSelectionResolver.Resolve(
            ResultsList.Items.Cast<QuickFindResultItem>().Select(item => item.FullPath),
            ResultsList.SelectedItems.Cast<QuickFindResultItem>().Select(item => item.FullPath),
            GetSelectedFullPath());

    public IReadOnlyList<string> GetSelectedFolderPaths()
    {
        var selectedItems = ResultsList.SelectedItems.Cast<QuickFindResultItem>().ToList();
        if (selectedItems.Count == 0 && GetFocusedResultItem() is { } focused)
            selectedItems.Add(focused);

        return selectedItems
            .Where(i => i.IsDirectory || Directory.Exists(i.FullPath))
            .Select(i => i.FullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string? GetFullPathByIndex(int index)
    {
        var targetLabel = (index + 1).ToString();
        var items = ResultsList.ItemsSource as IReadOnlyList<QuickFindResultItem>
            ?? ResultsList.Items.Cast<QuickFindResultItem>().ToList();

        var match = items.FirstOrDefault(i => i.QuickIndexLabel == targetLabel);
        if (match != null && !string.IsNullOrEmpty(match.FullPath))
            return match.FullPath;

        int targetIdx = _firstVisibleIndex + index;
        if (targetIdx >= 0 && targetIdx < items.Count && !string.IsNullOrEmpty(items[targetIdx].FullPath))
            return items[targetIdx].FullPath;

        if (index >= 0 && index < items.Count && !string.IsNullOrEmpty(items[index].FullPath))
            return items[index].FullPath;

        return null;
    }

    private void ResultsList_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || FindResultListBoxItem(e.OriginalSource as DependencyObject) is not { } item
            || item.DataContext is not QuickFindResultItem result)
        {
            return;
        }

        var index = ResultsList.Items.IndexOf(result);
        if (index < 0) return;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (shift)
        {
            var range = _selectionCursor.SelectMouseRange(
                ResultsList.Items.Count,
                index,
                ResultsList.SelectedIndex,
                GetSelectedResultIndices());
            ReplaceSelectedIndices(range.Indices, range.FocusIndex);
        }
        else if (ctrl)
        {
            if (ResultsList.SelectedItems.Contains(result))
                ResultsList.SelectedItems.Remove(result);
            else
                ResultsList.SelectedItems.Add(result);
            _selectionCursor.SetMouseAnchor(ResultsList.Items.Count, index);
        }
        else
        {
            ResultsList.SelectedItems.Clear();
            ResultsList.SelectedItems.Add(result);
            _selectionCursor.SetMouseAnchor(ResultsList.Items.Count, index);
        }
        SetHitFocus(result);
        ResultsList.ScrollIntoView(result);
        QueueAuxiliaryPopupSync();
        e.Handled = true;
    }

    private void ResultsListItem_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: QuickFindResultItem item }
            || !ResultsList.Items.Contains(item)
            || ReferenceEquals(_hoverFocusItem, item))
        {
            return;
        }

        _hoverFocusItem = item;
        QueueAuxiliaryPopupSync();
    }

    private void ResultsList_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0
            || ResultsList.SelectedItems.Count != 1)
        {
            return;
        }
        ExecuteOpenResult();
    }

    private void ResultsList_OnPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (FindResultListBoxItem(e.OriginalSource as DependencyObject) is { } item)
        {
            var index = ResultsList.Items.IndexOf(item.DataContext);
            if (!ResultsList.SelectedItems.Contains(item.DataContext))
            {
                ResultsList.SelectedItems.Clear();
                ResultsList.SelectedItems.Add(item.DataContext);
            }
            _selectionCursor.SetMouseAnchor(ResultsList.Items.Count, index);
            if (item.DataContext is QuickFindResultItem result)
            {
                SetSelectionOutlineFocus(result);
                SetHitFocus(result);
            }
            e.Handled = true;
            QueueAuxiliaryPopupSync();
        }
    }

    private static ListBoxItem? FindResultListBoxItem(DependencyObject? start)
    {
        var element = start;
        while (element != null && element is not ListBoxItem)
        {
            DependencyObject? parent = null;
            if (element is Visual or System.Windows.Media.Media3D.Visual3D)
            {
                try { parent = VisualTreeHelper.GetParent(element); }
                catch { parent = null; }
            }

            parent ??= LogicalTreeHelper.GetParent(element);
            element = parent;
        }

        return element as ListBoxItem;
    }

    private void SyncResultActionPanel()
    {
        var selected = GetFocusedResultItem();
        var selectedFullPaths = GetSelectedFullPaths();
        var selectedCount = selectedFullPaths.Count;
        var hasSelection = selected != null || selectedCount > 0;
        var hasTransferSelection = selectedCount > 0;
        var isBatchSelection = selectedCount > 1;

        var selectedItems = ResultsList.SelectedItems.Cast<QuickFindResultItem>().ToList();
        if (selectedItems.Count == 0 && selected != null)
            selectedItems.Add(selected);
        var allSelectedItemsAreFiles = selectedItems.Count > 0
            && selectedItems.All(item => !item.IsDirectory);
        var allSelectedItemsAreFolders = selectedItems.Count > 0
            && selectedItems.All(item => item.IsDirectory);
        var pathItemKind = allSelectedItemsAreFiles
            ? PanelPathItemKind.File
            : allSelectedItemsAreFolders
                ? PanelPathItemKind.Folder
                : PanelPathItemKind.Mixed;
        var pasteTextLabels = PanelPathTextMenuLabels.Create(isPaste: true, pathItemKind);
        var copyTextLabels = PanelPathTextMenuLabels.Create(isPaste: false, pathItemKind);
        var pathItemPresentation = SelectedPathItemPresentation.Create(pathItemKind);
        var itemActionLabels = SelectedItemActionLabels.Create(pathItemKind);
        var canTransferToCurrentFolder = hasTransferSelection
            && !string.IsNullOrWhiteSpace(_currentFolderPath);

        var copyGesture = _settings?.ExplorerCopyToHotkeyDisplayName ?? "Ctrl+Alt+D";
        var moveGesture = _settings?.ExplorerMoveToHotkeyDisplayName ?? "Ctrl+Alt+M";
        var favGesture = _settings?.FileJumpFavoriteHotkeyDisplayName ?? "Ctrl+D";
        var removeRecentGesture = _settings?.FileJumpRemoveRecentHotkeyDisplayName ?? "Delete";
        var shouldFavorite = selectedItems.Any(i => !i.IsFavorite);
        var favBaseText = shouldFavorite ? "加入收藏" : "移除收藏";
        var favCount = shouldFavorite
            ? selectedItems.Count(i => !i.IsFavorite)
            : selectedItems.Count(i => i.IsFavorite);
        var favLabel = UiLanguage.FormatBatch(favBaseText, favCount);
        var isBatchFav = favCount > 1;

        var recentItems = selectedItems.Where(i => i.IsRecent).ToList();
        var recentCount = recentItems.Count;
        var removeRecentLabel = UiLanguage.FormatBatch("移除常用记录", recentCount);
        var isBatchRecent = recentCount > 1;
        var selectedTagItems = selectedItems.ToList();
        var taggedItemCount = selectedTagItems.Count(item => item.HasFileTags);
        var tagItemCount = selectedTagItems.Count;

        var helixLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenWithHelix, selectedCount);
        var zedLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenWithZed, selectedCount);

        var selectedFolders = GetSelectedFolderPaths();
        var folderCount = selectedFolders.Count;
        var hasFolderSelection = folderCount > 0;
        var isBatchFolder = folderCount > 1;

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

        var pastePathLabel = UiLanguage.FormatBatch(pasteTextLabels.Group, selectedCount);
        var copyPathLabel = UiLanguage.FormatBatch(copyTextLabels.Group, selectedCount);
        var openResultLabel = UiLanguage.FormatBatch(pathItemPresentation.DirectOpen, selectedCount);
        var normalOpenResultLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenNormally, selectedCount);
        var adminOpenResultLabel = UiLanguage.FormatBatch(pathItemPresentation.OpenAsAdministrator, selectedCount);
        var revealResultLabel = UiLanguage.FormatBatch("在资源管理器中定位", selectedCount);
        var copyLabel = UiLanguage.FormatBatch("ClipboardX 复制到…", selectedCount);
        var moveLabel = UiLanguage.FormatBatch("ClipboardX 移动到…", selectedCount);

        var items = new List<FloatingActionItem>
        {
            // Group 0: Primary path/open actions
            new(
                id: "paste_path_group",
                text: pastePathLabel,
                group: 0,
                iconKind: CommandIconKind.Paste,
                isVisible: _isExplicitPathPickerMode,
                isEnabled: hasSelection,
                isBatch: isBatchSelection,
                subItems: BuildPathTextItems(
                    "paste",
                    pasteTextLabels,
                    selectedCount,
                    isBatchSelection,
                    allSelectedItemsAreFiles,
                    ExecutePastePathFormat,
                    fullPathGesture: "Alt+V",
                    quotedFullPathGesture: "Ctrl+Enter")),
            new(
                id: "copy_text_group",
                text: copyPathLabel,
                group: 0,
                iconKind: CommandIconKind.Text,
                isVisible: !_isExplicitPathPickerMode,
                isEnabled: hasSelection,
                isBatch: isBatchSelection,
                subItems: BuildPathTextItems(
                    "copy",
                    copyTextLabels,
                    selectedCount,
                    isBatchSelection,
                    allSelectedItemsAreFiles,
                    ExecuteCopyPathFormat,
                    fullPathGesture: "Alt+C",
                    quotedFullPathGesture: "Ctrl+Enter")),
            new(
                id: "open_result_group",
                text: openResultLabel,
                group: 0,
                iconKind: pathItemPresentation.IconKind,
                isEnabled: hasSelection,
                isBatch: isBatchSelection,
                subItems:
                [
                    new(
                        id: "open_result",
                        text: normalOpenResultLabel,
                        group: 0,
                        iconKind: pathItemPresentation.IconKind,
                        gesture: "Enter",
                        isEnabled: hasSelection,
                        isBatch: isBatchSelection,
                        action: ExecuteOpenResult),
                    new(
                        id: "open_result_admin",
                        text: adminOpenResultLabel,
                        group: 0,
                        iconKind: pathItemPresentation.IconKind,
                        gesture: "Alt+Shift+Enter",
                        isEnabled: hasSelection,
                        isBatch: isBatchSelection,
                        action: ExecuteOpenResultAsAdministrator),
                    new(
                        id: "reveal_result",
                        text: revealResultLabel,
                        group: 0,
                        iconKind: CommandIconKind.Folder,
                        gesture: "Alt+Enter",
                        isEnabled: hasSelection,
                        isBatch: isBatchSelection,
                        action: ExecuteActivateResult)
                ]),
            new(
                id: "open_editor_group",
                text: zedLabel,
                group: 0,
                iconKind: CommandIconKind.Edit,
                isEnabled: hasSelection,
                isBatch: isBatchSelection,
                subItems:
                [
                    new(
                        id: "open_zed",
                        text: zedLabel,
                        group: 0,
                        iconKind: CommandIconKind.Edit,
                        gesture: "Alt+Z",
                        isEnabled: hasSelection,
                        isBatch: isBatchSelection,
                        action: ExecuteOpenZed),
                    new(
                        id: "open_helix",
                        text: helixLabel,
                        group: 0,
                        iconKind: CommandIconKind.Text,
                        gesture: "Alt+H",
                        isEnabled: hasSelection,
                        isBatch: isBatchSelection,
                        action: ExecuteOpenHelix)
                ]),
            new(
                id: "open_terminal_group",
                text: ghosttyLabel,
                group: 0,
                iconKind: CommandIconKind.Terminal,
                isVisible: hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new(
                        id: "open_ghostty",
                        text: ghosttyLabel,
                        iconKind: CommandIconKind.Terminal,
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenGhostty),
                    new(
                        id: "open_ghostty_admin",
                        text: ghosttyAdminLabel,
                        iconKind: CommandIconKind.Terminal,
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenGhosttyAdmin),
                    new(
                        id: "open_windows_terminal",
                        text: windowsTerminalLabel,
                        iconKind: CommandIconKind.Terminal,
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenWindowsTerminal),
                    new(
                        id: "open_windows_terminal_admin",
                        text: windowsTerminalAdminLabel,
                        iconKind: CommandIconKind.Terminal,
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenWindowsTerminalAdmin),
                    new(
                        id: "open_rio",
                        text: rioLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: "Alt+R",
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenRio),
                    new(
                        id: "open_rio_admin",
                        text: rioAdminLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: "Alt+Shift+R",
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenRioAdmin)
                ]),
            new(
                id: "codex_resume_group",
                text: codexLabel,
                group: 0,
                iconKind: CommandIconKind.Terminal,
                isVisible: hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new(
                        id: "codex_resume",
                        text: codexLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: _isExplicitPathPickerMode ? "Alt+C" : null,
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenCodexResume),
                    new(
                        id: "codex_resume_admin",
                        text: codexAdminLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: "Alt+Shift+C",
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenCodexResumeAdmin)
                ]),
            new(
                id: "agy_skip_permissions_group",
                text: agyLabel,
                group: 0,
                iconKind: CommandIconKind.Terminal,
                isVisible: hasFolderSelection,
                isEnabled: hasFolderSelection,
                isBatch: isBatchFolder,
                subItems:
                [
                    new(
                        id: "agy_skip_permissions",
                        text: agyLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: "Alt+A",
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenAgy),
                    new(
                        id: "agy_skip_permissions_admin",
                        text: agyAdminLabel,
                        iconKind: CommandIconKind.Terminal,
                        gesture: "Alt+Shift+A",
                        isVisible: hasFolderSelection,
                        isEnabled: hasFolderSelection,
                        isBatch: isBatchFolder,
                        action: ExecuteOpenAgyAdmin)
                ]),

            // Group 1: Transfers
            new(
                id: "selected_item_action_group",
                text: UiLanguage.FormatBatch(itemActionLabels.Group, selectedCount),
                group: 1,
                iconKind: CommandIconKind.Clipboard,
                isEnabled: hasTransferSelection,
                isBatch: isBatchSelection,
                subItems:
                [
                    new(
                        id: "copy_items_to_clipboard",
                        text: UiLanguage.FormatBatch(itemActionLabels.CopyToClipboard, selectedCount),
                        gesture: "Ctrl+Shift+C",
                        iconKind: CommandIconKind.Clipboard,
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchSelection,
                        action: () => RequestItemAction(ExplorerQuickFindItemAction.CopyToClipboard)),
                    new(
                        id: "copy_items_to_current_folder",
                        text: UiLanguage.FormatBatch(itemActionLabels.CopyToCurrentFolder, selectedCount),
                        iconKind: CommandIconKind.Folder,
                        isEnabled: canTransferToCurrentFolder,
                        isBatch: isBatchSelection,
                        action: () => RequestItemAction(ExplorerQuickFindItemAction.CopyToCurrentFolder)),
                    new(
                        id: "move_items_to_current_folder",
                        text: UiLanguage.FormatBatch(itemActionLabels.MoveToCurrentFolder, selectedCount),
                        iconKind: CommandIconKind.Folder,
                        isEnabled: canTransferToCurrentFolder,
                        isBatch: isBatchSelection,
                        action: () => RequestItemAction(ExplorerQuickFindItemAction.MoveToCurrentFolder))
                ]),
            new(
                id: "file_transfer_group",
                text: UiLanguage.FormatBatch("文件流转", selectedCount),
                group: 1,
                iconKind: pathItemPresentation.IconKind,
                isEnabled: hasTransferSelection,
                isBatch: isBatchSelection,
                subItems:
                [
                    new(
                        id: "copy_to",
                        text: copyLabel,
                        gesture: copyGesture,
                        iconKind: pathItemPresentation.IconKind,
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchSelection,
                        action: () => RequestFileTransfer(ShellFileTransferOperation.Copy)),
                    new(
                        id: "move_to",
                        text: moveLabel,
                        gesture: moveGesture,
                        iconKind: pathItemPresentation.IconKind,
                        isEnabled: hasTransferSelection,
                        isBatch: isBatchSelection,
                        action: () => RequestFileTransfer(ShellFileTransferOperation.Move))
                ]),

            // Group 2: Favorites & Recents
            new(
                id: "toggle_fav",
                text: favLabel,
                gesture: favGesture,
                group: 2,
                iconKind: CommandIconKind.Favorite,
                isEnabled: hasSelection,
                isBatch: isBatchFav,
                action: ExecuteToggleFavorite),
            new(
                id: "file_tags_group",
                text: UiLanguage.FormatBatch("项目标签", tagItemCount),
                group: 2,
                iconKind: CommandIconKind.Edit,
                isVisible: tagItemCount > 0,
                isEnabled: tagItemCount > 0,
                isBatch: tagItemCount > 1,
                subItems:
                [
                    new("append_file_tags", UiLanguage.FormatBatch("追加标签…", tagItemCount), null, CommandIconKind.Edit,
                        action: () => OpenFileTagEditor(TagMutationKind.Append), isBatch: tagItemCount > 1),
                    new("set_file_tags", UiLanguage.FormatBatch("覆盖标签…", tagItemCount), "F2", CommandIconKind.Edit,
                        action: () => OpenFileTagEditor(TagMutationKind.Set), isBatch: tagItemCount > 1),
                    new("remove_selected_file_tags", UiLanguage.FormatBatch("删除指定标签…", tagItemCount), null, CommandIconKind.Delete,
                        action: () => OpenFileTagEditor(TagMutationKind.Remove), isEnabled: taggedItemCount > 0, isBatch: tagItemCount > 1),
                    new("clear_file_tags", UiLanguage.FormatBatch("清空全部标签", tagItemCount), null, CommandIconKind.Delete,
                        action: ExecuteClearAllFileTags, isEnabled: taggedItemCount > 0, isBatch: tagItemCount > 1)
                ]),
            new(
                id: "remove_recent",
                text: removeRecentLabel,
                gesture: removeRecentGesture,
                group: 2,
                iconKind: CommandIconKind.Delete,
                isEnabled: recentCount > 0,
                isBatch: isBatchRecent,
                action: ExecuteRemoveRecent),
        };

        ResultActionMenuView.SetItems(items);
    }

    internal void ExecuteToggleFavorite()
    {
        var selectedItems = ResultsList.SelectedItems.Cast<QuickFindResultItem>().ToList();
        if (selectedItems.Count == 0 && GetFocusedResultItem() is { } focused)
            selectedItems.Add(focused);

        if (selectedItems.Count == 0) return;

        var shouldFavorite = selectedItems.Any(i => !i.IsFavorite);
        var parentTagMutations = ExplorerQuickFindFavoriteTagPlanner.Build(
            selectedItems.Select(item => new ExplorerQuickFindFavoriteSelection(
                item.FullPath,
                item.IsDirectory)),
            shouldFavorite);
        var targetPaths = selectedItems
            .Where(i => shouldFavorite ? !i.IsFavorite : i.IsFavorite)
            .Select(i => i.FullPath)
            .Where(p => !string.IsNullOrEmpty(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (targetPaths.Count > 0)
            FavoriteToggleRequested?.Invoke(targetPaths);

        foreach (var mutation in parentTagMutations)
            FileTagsChangedRequested?.Invoke(
                mutation.Paths,
                TagMutationKind.Append,
                mutation.Tag,
                MetadataTagOrigins.Generated);
    }

    internal void ExecuteRemoveRecent()
    {
        var selectedItems = ResultsList.SelectedItems.Cast<QuickFindResultItem>().ToList();
        if (selectedItems.Count == 0 && GetFocusedResultItem() is { } focused)
            selectedItems.Add(focused);

        var paths = selectedItems
            .Where(i => i.IsRecent)
            .Select(i => i.FullPath)
            .Where(p => !string.IsNullOrEmpty(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (paths.Count > 0)
            RecentRemoveRequested?.Invoke(paths);
    }

    private void ExecuteActivateResult()
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            ItemRevealRequested?.Invoke(paths);
    }

    private void ExecuteOpenHelix()
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            OpenHelixRequested?.Invoke(paths);
    }

    private void ExecuteOpenZed()
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            OpenZedRequested?.Invoke(paths);
    }

    private void ExecuteOpenRio()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenRioRequested?.Invoke(paths);
    }

    private void ExecuteOpenGhostty()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenGhosttyRequested?.Invoke(paths);
    }

    private void ExecuteOpenGhosttyAdmin()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenGhosttyAdminRequested?.Invoke(paths);
    }

    private void ExecuteOpenWindowsTerminal()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenWindowsTerminalRequested?.Invoke(paths);
    }

    private void ExecuteOpenWindowsTerminalAdmin()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenWindowsTerminalAdminRequested?.Invoke(paths);
    }

    private void ExecuteOpenRioAdmin()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenRioAdminRequested?.Invoke(paths);
    }

    private void ExecuteOpenCodexResume()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenCodexResumeRequested?.Invoke(paths);
    }

    private void ExecuteOpenCodexResumeAdmin()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenCodexResumeAdminRequested?.Invoke(paths);
    }

    private void ExecuteOpenAgy()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenAgyRequested?.Invoke(paths);
    }

    private void ExecuteOpenAgyAdmin()
    {
        var paths = GetSelectedFolderPaths();
        if (paths.Count > 0)
            OpenAgyAdminRequested?.Invoke(paths);
    }

    private void ExecuteOpenResult()
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            ItemDefaultOpenRequested?.Invoke(paths);
    }

    private void ExecuteOpenResultAsAdministrator()
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            ItemAdministratorOpenRequested?.Invoke(paths);
    }

    private IReadOnlyList<FloatingActionItem> BuildPathTextItems(
        string idPrefix,
        PanelPathTextMenuLabels labels,
        int selectedCount,
        bool isBatchSelection,
        bool allSelectedItemsAreFiles,
        Action<PanelPathTextFormat> execute,
        string fullPathGesture,
        string quotedFullPathGesture)
    {
        return
        [
            new($"{idPrefix}_quoted_full_path", UiLanguage.FormatBatch(labels.QuotedFullPath, selectedCount), quotedFullPathGesture, CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.QuotedFullPath), isBatch: isBatchSelection),
            new($"{idPrefix}_full_path", UiLanguage.FormatBatch(labels.FullPath, selectedCount), fullPathGesture, CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.FullPath), isBatch: isBatchSelection),
            new($"{idPrefix}_parent_path", UiLanguage.FormatBatch(labels.ParentPath, selectedCount), iconKind: CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.ParentPath), isBatch: isBatchSelection),
            new($"{idPrefix}_quoted_parent_path", UiLanguage.FormatBatch(labels.QuotedParentPath, selectedCount), iconKind: CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.QuotedParentPath), isBatch: isBatchSelection),
            new($"{idPrefix}_item_name", UiLanguage.FormatBatch(labels.ItemName, selectedCount), iconKind: CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.ItemName), isBatch: isBatchSelection),
            new($"{idPrefix}_file_name_without_extension", UiLanguage.FormatBatch(labels.FileNameWithoutExtension, selectedCount), iconKind: CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.FileNameWithoutExtension),
                isVisible: allSelectedItemsAreFiles, isBatch: isBatchSelection),
            new($"{idPrefix}_parent_folder_name", UiLanguage.FormatBatch(labels.ParentFolderName, selectedCount), iconKind: CommandIconKind.Text,
                action: () => execute(PanelPathTextFormat.ParentFolderName), isBatch: isBatchSelection),
        ];
    }

    private void ExecutePastePathFormat(PanelPathTextFormat format)
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            PathPasteRequested?.Invoke(paths, format);
    }

    internal void ExecuteCopyPathFormat(PanelPathTextFormat format)
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            PathCopyRequested?.Invoke(paths, format);
    }

    internal void RequestFileTransfer(ShellFileTransferOperation operation)
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            FileTransferRequested?.Invoke(operation, paths);
    }

    private void RequestItemAction(ExplorerQuickFindItemAction action)
    {
        var paths = GetSelectedFullPaths();
        if (paths.Count > 0)
            ItemActionRequested?.Invoke(action, paths);
    }

    private void ReplaceSelectedIndices(IEnumerable<int> indices, int focusIndex)
    {
        ResultsList.SelectedItems.Clear();
        foreach (var index in indices)
        {
            if (index >= 0 && index < ResultsList.Items.Count)
                ResultsList.SelectedItems.Add(ResultsList.Items[index]);
        }
        if (focusIndex >= 0 && focusIndex < ResultsList.Items.Count
            && ResultsList.Items[focusIndex] is QuickFindResultItem focus)
        {
            SetSelectionOutlineFocus(focus);
            SetHitFocus(focus);
        }
    }

    private HashSet<int> GetSelectedResultIndices() =>
        ResultsList.SelectedItems.Cast<QuickFindResultItem>()
            .Select(ResultsList.Items.IndexOf)
            .Where(index => index >= 0)
            .ToHashSet();

    private void SetSelectionOutlineFocus(QuickFindResultItem? item)
    {
        if (ReferenceEquals(_selectionOutlineFocusItem, item)) return;
        if (_selectionOutlineFocusItem != null)
            _selectionOutlineFocusItem.IsSelectionOutlineFocus = false;
        _selectionOutlineFocusItem = item;
        if (_selectionOutlineFocusItem != null)
            _selectionOutlineFocusItem.IsSelectionOutlineFocus = true;
    }

    private void SetHitFocus(QuickFindResultItem? item)
    {
        _hoverFocusItem = null;
        if (ReferenceEquals(_hitFocusItem, item)) return;
        if (_hitFocusItem != null)
            _hitFocusItem.IsKeyboardPointFocus = false;
        _hitFocusItem = item;
        if (_hitFocusItem != null)
            _hitFocusItem.IsKeyboardPointFocus = true;
    }
}
