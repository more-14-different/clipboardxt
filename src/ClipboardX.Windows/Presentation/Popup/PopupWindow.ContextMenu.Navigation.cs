using System.Windows;
using System.Windows.Controls;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void OpenContextMenuFromKeyboard()
    {
        OpenContextMenuForFocusedItem(activateNavigation: true);
    }

    private ClipboardEntry? GetContextMenuFocusEntry()
    {
        if (_keyboardPointFocusEntry != null && _displayItems.Contains(_keyboardPointFocusEntry))
            return _keyboardPointFocusEntry;

        return ItemsList.SelectedItem as ClipboardEntry;
    }

    private void OpenContextMenuForFocusedItem(bool activateNavigation = false)
    {
        if (_displayItems.Count == 0 || GetContextMenuFocusEntry() is not { } entry)
        {
            CloseContextMenuPopup();
            return;
        }

        OpenContextMenuForEntry(entry, activateNavigation);
    }

    private void OpenContextMenuForEntry(ClipboardEntry entry, bool activateNavigation)
    {
        if (!_displayItems.Contains(entry)) return;

        // 常驻跟随态只展示焦点项所在位置，不能为定位而破坏 Ctrl/Shift 多选；
        // 显式右键或 Alt 进入菜单时则沿用原来的“上下文项成为操作项”语义。
        SyncContextMenuForEntry(entry, selectEntry: activateNavigation);
        RebuildContextMenuNav();
        if (_contextMenuNav.Count == 0) return;

        ItemsList.ScrollIntoView(entry);
        ItemsList.UpdateLayout();

        _isContextMenuNavigationActive = activateNavigation;
        _menuAltGesture.CancelCloseGesture();
        PositionEntryAuxiliaryPopups(entry);
        ContextPopup.IsOpen = true;
        PositionEntryAuxiliaryPopups(entry);
        if (activateNavigation)
            ApplyContextMenuHighlight();
        else
            ClearContextMenuHighlight();
    }

    private void FollowContextMenuToFocusedItem()
    {
        if (!_isPopupVisible || _isContextMenuNavigationActive || _isBatchMenuPopupOpen)
            return;

        OpenContextMenuForFocusedItem();
    }

    private void QueueContextMenuFollow()
    {
        Dispatcher.BeginInvoke(FollowContextMenuToFocusedItem);
    }

    private void PositionEntryAuxiliaryPopups(
        ClipboardEntry? entry = null,
        bool? detailsVisibleOverride = null)
    {
        entry ??= GetContextMenuFocusEntry();
        var anchor = entry != null
            ? ItemsList.ItemContainerGenerator.ContainerFromItem(entry) as FrameworkElement
            : null;
        FloatingItemPopupPositioner.Position(
            anchor is { IsVisible: true } ? anchor : MainBorder,
            MainBorder,
            ContextPopup,
            EntryPreviewPopup,
            detailsVisibleOverride ?? EntryPreviewPopup.IsOpen,
            gap: 8);
    }

    private void RebuildContextMenuNav()
    {
        _contextMenuNav.Clear();
        void Add(Border b, Action a)
        {
            if (b.Visibility == Visibility.Visible)
                _contextMenuNav.Add((b, a));
        }

        Add(CtxPasteBorder, ActivateCtxPaste);
        Add(CtxLinePasteBorder, ActivateCtxLinePaste);
        Add(CtxSoftLinePasteBorder, ActivateCtxSoftLinePaste);
        Add(CtxOpenUrlsBorder, ActivateCtxOpenUrls);
        Add(CtxPasteAsFileBorder, ActivateCtxPasteAsFile);
        Add(CtxExportToBorder, ActivateCtxExportTo);
        Add(CtxPasteJsonFileBorder, ActivateCtxPasteJsonFile);
        Add(CtxEditTextBorder, ActivateCtxEditText);
        Add(CtxStarBorder, ActivateCtxStar);
        Add(CtxShortcutBorder, ActivateCtxShortcut);
        Add(CtxDeleteBorder, ActivateCtxDelete);
    }

    private void ApplyContextMenuHighlight()
    {
        var hi = FindResource("SelectedBrush") as Brush ?? System.Windows.Media.Brushes.LightGray;
        for (int i = 0; i < _contextMenuNav.Count; i++)
        {
            var row = _contextMenuNav.Items[i].Row;
            if (_contextMenuNav.IsSelected(i))
                row.Background = hi;
            else
                row.ClearValue(Border.BackgroundProperty);
        }
    }

    private void ClearContextMenuHighlight()
    {
        foreach (var (row, _) in _contextMenuNav.Items)
            row.ClearValue(Border.BackgroundProperty);
    }

    private void MoveContextMenuHighlight(int delta)
    {
        if (!_contextMenuNav.Move(delta)) return;
        ApplyContextMenuHighlight();
    }

    private void ActivateContextMenuHighlight()
    {
        if (_contextMenuNav.TryGetSelected(out var selected))
            selected.Activate();
    }

    private void CloseContextMenuPopup()
    {
        _isContextMenuNavigationActive = false;
        ClearContextMenuHighlight();
        _contextMenuNav.Clear();
        ContextPopup.IsOpen = false;
        _menuAltGesture.CancelCloseGesture();
    }

    private void DeactivateContextMenuNavigation()
    {
        _isContextMenuNavigationActive = false;
        ClearContextMenuHighlight();
        _contextMenuNav.Clear();
        _menuAltGesture.CancelCloseGesture();
    }
}
