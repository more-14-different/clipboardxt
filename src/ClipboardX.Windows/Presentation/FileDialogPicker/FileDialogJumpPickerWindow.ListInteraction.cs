using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ClipboardManager.Models;
using ClipboardManager.Services;
using Media = System.Windows.Media;
using Orientation = System.Windows.Controls.Orientation;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void ItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[e.AddedItems.Count - 1] is FileJumpPickerRow added)
        {
            SetSelectionOutlineFocus(added);
            SetHitFocus(added);
        }
        else if (_selectionOutlineFocusRow != null
                 && !ItemsList.SelectedItems.Contains(_selectionOutlineFocusRow))
        {
            var fallback = ItemsList.SelectedItem as FileJumpPickerRow
                           ?? ItemsList.SelectedItems.Cast<FileJumpPickerRow>().LastOrDefault();
            SetSelectionOutlineFocus(fallback);
            SetHitFocus(fallback);
        }
        SyncJumpPreviewWithSelection();
    }

    private void ItemsList_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || FindAncestorListBoxItem(e.OriginalSource as DependencyObject) is not { } lbi
            || lbi.DataContext is not FileJumpPickerRow row)
        {
            return;
        }

        var index = _displayRows.IndexOf(row);
        if (index < 0) return;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var command = FileJumpPickerClickCommandResolver.Resolve(ctrl, shift);
        if (command.Selection == FileJumpPickerClickCommandResolver.SelectionKind.ExtendRange
            && CanUseMultipleSelection)
        {
            var range = _selectionCursor.SelectMouseRange(
                _displayRows.Count,
                index,
                ItemsList.SelectedIndex,
                GetSelectedRowIndices());
            ReplaceSelectedIndices(range.Indices, range.FocusIndex);
        }
        else if (command.Selection == FileJumpPickerClickCommandResolver.SelectionKind.Toggle
                 && CanUseMultipleSelection)
        {
            if (ItemsList.SelectedItems.Contains(row))
                ItemsList.SelectedItems.Remove(row);
            else
                ItemsList.SelectedItems.Add(row);
            _selectionCursor.SetMouseAnchor(_displayRows.Count, index);
        }
        else
        {
            ItemsList.SelectedItems.Clear();
            ItemsList.SelectedItems.Add(row);
            _selectionCursor.SetMouseAnchor(_displayRows.Count, index);
        }
        SetHitFocus(row);
        ItemsList.ScrollIntoView(row);
        SyncJumpPreviewWithSelection();
        e.Handled = true;
    }

    private void ItemsListItem_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: FileJumpPickerRow row }
            || !_displayRows.Contains(row)
            || ReferenceEquals(_hoverFocusRow, row))
        {
            return;
        }

        _hoverFocusRow = row;
        SyncJumpPreviewWithSelection();
    }

    private void ItemsList_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        var ctrl = (modifiers & ModifierKeys.Control) != 0;
        var shift = (modifiers & ModifierKeys.Shift) != 0;
        var command = FileJumpPickerClickCommandResolver.Resolve(ctrl, shift);
        if (e.ChangedButton != MouseButton.Left
            || !command.Commit
            || ItemsList.SelectedItems.Count != 1)
        {
            return;
        }
        if (FindAncestorListBoxItem(e.OriginalSource as DependencyObject) is { } lbi
            && lbi.DataContext is FileJumpPickerRow row)
        {
            ItemsList.SelectedItem = row;
            CommitSelection(row.Path);
        }
    }

    private void ItemsList_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestorListBoxItem(e.OriginalSource as DependencyObject) is { } lbi
            && lbi.DataContext is FileJumpPickerRow row)
        {
            var index = _displayRows.IndexOf(row);
            if (!ItemsList.SelectedItems.Contains(row))
            {
                ItemsList.SelectedItems.Clear();
                ItemsList.SelectedItems.Add(row);
            }
            _selectionCursor.SetMouseAnchor(_displayRows.Count, index);
            SetSelectionOutlineFocus(row);
            SetHitFocus(row);
        }
        SyncJumpPreviewWithSelection();
        JumpActionMenuController.ActivateNavigation();
        e.Handled = true;
    }

    /// <summary>
    /// 沿可视/逻辑树向上找最近的 <see cref="ListBoxItem"/>。
    /// 注意：原 <c>OriginalSource</c> 可能是 <see cref="System.Windows.Documents.Run"/> 等
    /// <see cref="ContentElement"/>（来自高亮 TextBlock 的 Inlines），它不是 Visual，
    /// 直接调用 <see cref="VisualTreeHelper.GetParent"/> 会抛
    /// "System.Windows.Documents.Run 不是 Visual 或 Visual3D"。
    /// 因此需要先用 <see cref="LogicalTreeHelper"/> 走到 Visual 节点再切回视觉树。
    /// </summary>
    private static ListBoxItem? FindAncestorListBoxItem(DependencyObject? start)
    {
        var el = start;
        while (el != null && el is not ListBoxItem)
        {
            DependencyObject? parent = null;
            if (el is Visual or System.Windows.Media.Media3D.Visual3D)
            {
                try { parent = VisualTreeHelper.GetParent(el); }
                catch { parent = null; }
            }

            parent ??= LogicalTreeHelper.GetParent(el);
            if (parent == null) return null;
            el = parent;
        }

        return el as ListBoxItem;
    }

    private enum FileJumpPickerFilterMode
    {
        All,
        FavoritesOnly,
        RecentOnly
    }

    private void JumpByQuickIndex(int index1To9)
    {
        var row = _displayRows.FirstOrDefault(r => r.DisplayIndex == index1To9);
        if (row != null)
            CommitSelection(row.Path);
    }

    private void MoveSelection(int delta, bool extendSelection = false)
    {
        if (_displayRows.Count == 0) return;
        if (extendSelection && CanUseMultipleSelection)
        {
            var range = _selectionCursor.ExtendRange(
                _displayRows.Count,
                ItemsList.SelectedIndex,
                delta,
                GetSelectedRowIndices());
            ReplaceSelectedIndices(range.Indices, range.FocusIndex);
            if (range.FocusIndex >= 0 && range.FocusIndex < _displayRows.Count)
                ItemsList.ScrollIntoView(_displayRows[range.FocusIndex]);
            SyncJumpPreviewWithSelection();
            return;
        }

        var index = _selectionCursor.MoveSingle(
            _displayRows.Count,
            GetFocusedRowIndex() is var focusedIndex && focusedIndex >= 0
                ? focusedIndex
                : ItemsList.SelectedIndex < 0 ? 0 : ItemsList.SelectedIndex,
            delta);
        ItemsList.SelectedIndex = index;
        SetHitFocus(ItemsList.SelectedItem as FileJumpPickerRow);
        ItemsList.ScrollIntoView(ItemsList.SelectedItem);
        SyncJumpPreviewWithSelection();
    }

    private void MoveSelectionToBoundary(bool moveToEnd, bool extendSelection = false)
    {
        if (_displayRows.Count == 0) return;
        if (extendSelection && CanUseMultipleSelection)
        {
            var range = _selectionCursor.ExtendRange(
                _displayRows.Count,
                ItemsList.SelectedIndex,
                moveToEnd ? _displayRows.Count : -_displayRows.Count,
                GetSelectedRowIndices());
            ReplaceSelectedIndices(range.Indices, range.FocusIndex);
            if (range.FocusIndex >= 0 && range.FocusIndex < _displayRows.Count)
                ItemsList.ScrollIntoView(_displayRows[range.FocusIndex]);
            SyncJumpPreviewWithSelection();
            return;
        }
        ItemsList.SelectedIndex = _selectionCursor.MoveSingleTo(
            _displayRows.Count,
            moveToEnd ? _displayRows.Count - 1 : 0);
        SetHitFocus(ItemsList.SelectedItem as FileJumpPickerRow);
        ItemsList.ScrollIntoView(ItemsList.SelectedItem);
        SyncJumpPreviewWithSelection();
    }

    private void ScrollPage(int direction)
    {
        if (_displayRows.Count == 0) return;
        var sv = GetListScrollViewer();
        if (sv == null) return;

        double itemHeight = sv.ExtentHeight / _displayRows.Count;
        if (itemHeight <= 0) return;

        int oldFirstVisible = Math.Max(0, (int)(sv.VerticalOffset / itemHeight));
        int relSelection = Math.Max(0, ItemsList.SelectedIndex - oldFirstVisible);

        double newOffset = sv.VerticalOffset + direction * PageSize * itemHeight;
        newOffset = Math.Max(0, Math.Min(newOffset, sv.ScrollableHeight));
        sv.ScrollToVerticalOffset(newOffset);

        int newFirstVisible = Math.Max(0, (int)(newOffset / itemHeight));
        _firstVisibleIndex = newFirstVisible;
        int newSel = Math.Clamp(newFirstVisible + relSelection, 0, _displayRows.Count - 1);
        ItemsList.SelectedIndex = newSel;
        _selectionCursor.SetMouseAnchor(_displayRows.Count, newSel);

        AssignVisibleQuickIndices(newFirstVisible);
        SyncJumpPreviewWithSelection();
    }

    private ScrollViewer? GetListScrollViewer()
    {
        if (VisualTreeHelper.GetChildrenCount(ItemsList) == 0) return null;
        var border = VisualTreeHelper.GetChild(ItemsList, 0) as Decorator;
        return border?.Child as ScrollViewer;
    }

    private void ItemsList_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange == 0 || _displayRows.Count == 0) return;
        var sv = GetListScrollViewer();
        if (sv == null) return;

        double itemHeight = sv.ExtentHeight / _displayRows.Count;
        if (itemHeight <= 0) return;

        int newFirstVisible = Math.Max(0, (int)(sv.VerticalOffset / itemHeight));
        if (newFirstVisible == _firstVisibleIndex) return;

        // 仅同步当前首行与快速跳转序号显示。勿在此处改写 SelectedIndex：
        // 方向键 / Ctrl+J/K/L + ScrollIntoView 会先更新选中再滚动；若在此处按「旧首行 + 新选中」重新推算并写入 SelectedIndex，
        // 会把选中项错误推向更深处（导致掉出视口），并在持续按键时引发失控滚动。
        _firstVisibleIndex = newFirstVisible;

        AssignVisibleQuickIndices(newFirstVisible);
        SyncJumpPreviewWithSelection();
    }

    internal IReadOnlyList<string> GetSelectedPaths() =>
        PanelPathSelectionResolver.Resolve(
            _displayRows.Select(row => row.Path),
            ItemsList.SelectedItems.Cast<FileJumpPickerRow>().Select(row => row.Path),
            GetFocusedRow()?.Path);

    private FileJumpPickerRow? GetFocusedRow()
    {
        if (_hoverFocusRow != null && _displayRows.Contains(_hoverFocusRow))
            return _hoverFocusRow;

        var index = GetFocusedRowIndex();
        return index >= 0
            ? _displayRows[index]
            : ItemsList.SelectedItem as FileJumpPickerRow;
    }

    private int GetFocusedRowIndex()
    {
        var index = _selectionCursor.MouseAnchor;
        return index >= 0 && index < _displayRows.Count
            ? index
            : ItemsList.SelectedIndex;
    }

    internal void RequestFileTransfer(ShellFileTransferOperation operation)
    {
        if (!CanRequestFileTransfer) return;
        var paths = GetSelectedPaths();
        if (paths.Count > 0)
            FileTransferRequested?.Invoke(operation, paths);
    }

    internal void ApplyFileTransferResult(
        ShellFileTransferOperation operation,
        ShellFileTransferResult result)
    {
        _settings.ApplyFolderTransferResult(operation, result);
        var decisions = ShellFileTransferMetadataPlan.Build(operation, result);
        if (decisions.Count == 0) return;

        foreach (var decision in decisions.Where(item => item.MovedDestinationPath != null))
        {
            _collectorSnapshot.RemoveAll(candidate =>
                string.Equals(candidate.Path, decision.SourcePath, StringComparison.OrdinalIgnoreCase));
        }

        var preferredPath = decisions
            .Select(item => item.MovedDestinationPath ?? item.SourcePath)
            .FirstOrDefault();
        BuildMasterList();
        RefreshFilter(preferPath: preferredPath, scrollSelection: false);
        SyncJumpPreviewWithSelection();
    }

    internal void RequestExplorerQuickFind()
    {
        if (IsTargetFolderMode || ItemsList.SelectedItems.Count != 1
            || GetFocusedRow() is not { } row
            || !Directory.Exists(row.Path))
        {
            return;
        }

        RecordPickerFolderUse(row.Path, "l");
        ExplorerQuickFindRequested?.Invoke(row.Path, InteractionTargetHwnd);
    }

    internal string? GetSingleFolderForExplorerQuickFind()
    {
        if (IsTargetFolderMode || ItemsList.SelectedItems.Count != 1
            || GetFocusedRow() is not { } row
            || !Directory.Exists(row.Path))
        {
            return null;
        }
        return row.Path;
    }

    private void ReplaceSelectedIndices(IEnumerable<int> indices, int focusIndex)
    {
        ItemsList.SelectedItems.Clear();
        foreach (var index in indices)
        {
            if (index >= 0 && index < _displayRows.Count)
                ItemsList.SelectedItems.Add(_displayRows[index]);
        }
        if (focusIndex >= 0 && focusIndex < _displayRows.Count)
        {
            SetSelectionOutlineFocus(_displayRows[focusIndex]);
            SetHitFocus(_displayRows[focusIndex]);
        }
    }

    private HashSet<int> GetSelectedRowIndices() =>
        ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Select(_displayRows.IndexOf)
            .Where(index => index >= 0)
            .ToHashSet();

    private void SetSelectionOutlineFocus(FileJumpPickerRow? row)
    {
        if (ReferenceEquals(_selectionOutlineFocusRow, row)) return;
        if (_selectionOutlineFocusRow != null)
            _selectionOutlineFocusRow.IsSelectionOutlineFocus = false;
        _selectionOutlineFocusRow = row;
        if (_selectionOutlineFocusRow != null)
            _selectionOutlineFocusRow.IsSelectionOutlineFocus = true;
    }

    private void SetHitFocus(FileJumpPickerRow? row)
    {
        _hoverFocusRow = null;
        if (ReferenceEquals(_hitFocusRow, row)) return;
        if (_hitFocusRow != null)
            _hitFocusRow.IsKeyboardPointFocus = false;
        _hitFocusRow = row;
        if (_hitFocusRow != null)
            _hitFocusRow.IsKeyboardPointFocus = true;
    }
}

