using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

public partial class PopupWindow
{
    private void OpenContextMenuFromKeyboard()
    {
        OpenContextMenuForFocusedItem(activateNavigation: true);
    }

    private ClipboardEntry? GetContextMenuFocusEntry()
    {
        if (_hoverContextMenuEntry != null && _displayItems.Contains(_hoverContextMenuEntry))
            return _hoverContextMenuEntry;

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
        if (ContextMenuController.Count == 0) return;

        var realizedContainer = ItemsList.ItemContainerGenerator.ContainerFromItem(entry) as FrameworkElement;
        if (realizedContainer is not { IsVisible: true })
        {
            ItemsList.ScrollIntoView(entry);
            ItemsList.UpdateLayout();
        }

        _menuAltGesture.CancelCloseGesture();
        PositionEntryAuxiliaryPopups(entry, revealActionsPopup: true);
        if (activateNavigation)
            ContextMenuController.ActivateNavigation();
        else
            ContextMenuController.DeactivateNavigation();
    }

    private void FollowContextMenuToFocusedItem()
    {
        if (!_isPopupVisible || _isContextMenuNavigationActive || _isBatchMenuPopupOpen)
            return;

        OpenContextMenuForFocusedItem();
    }

    private void QueueContextMenuFollow()
    {
        if (_pendingContextMenuFollow?.Status == DispatcherOperationStatus.Pending)
            return;

        _pendingContextMenuFollow = Dispatcher.BeginInvoke(() =>
        {
            _pendingContextMenuFollow = null;
            FollowContextMenuToFocusedItem();
        });
    }

    private void PositionEntryAuxiliaryPopups(
        ClipboardEntry? entry = null,
        bool? detailsVisibleOverride = null,
        bool revealActionsPopup = false)
    {
        entry ??= GetContextMenuFocusEntry();
        if (entry == null)
        {
            ContextPopup.IsOpen = false;
            EntryPreviewPopup.IsOpen = false;
            return;
        }

        var anchor = ItemsList.ItemContainerGenerator.ContainerFromItem(entry) as FrameworkElement;
        if (anchor is null || !anchor.IsVisible)
        {
            ItemsList.UpdateLayout();
            anchor = ItemsList.ItemContainerGenerator.ContainerFromItem(entry) as FrameworkElement;
        }

        if (anchor is { IsVisible: true })
        {
            if (revealActionsPopup)
            {
                FloatingItemPopupPositioner.PositionAndShow(
                    anchor,
                    MainBorder,
                    ContextPopup,
                    EntryPreviewPopup,
                    detailsVisibleOverride ?? EntryPreviewPopup.IsOpen,
                    gap: 8);
            }
            else
            {
                FloatingItemPopupPositioner.Position(
                    anchor,
                    MainBorder,
                    ContextPopup,
                    EntryPreviewPopup,
                    detailsVisibleOverride ?? EntryPreviewPopup.IsOpen,
                    gap: 8);
            }
            return;
        }

        // 虚拟化容器未就绪时，禁止回退到 MainBorder（防止弹窗瞬移到主面板顶端），在 Render 优先级重试
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            if (GetContextMenuFocusEntry() == entry
                && ItemsList.ItemContainerGenerator.ContainerFromItem(entry) is FrameworkElement delayedAnchor
                && delayedAnchor.IsVisible)
            {
                if (revealActionsPopup)
                {
                    FloatingItemPopupPositioner.PositionAndShow(
                        delayedAnchor,
                        MainBorder,
                        ContextPopup,
                        EntryPreviewPopup,
                        detailsVisibleOverride ?? EntryPreviewPopup.IsOpen,
                        gap: 8);
                }
                else
                {
                    FloatingItemPopupPositioner.Position(
                        delayedAnchor,
                        MainBorder,
                        ContextPopup,
                        EntryPreviewPopup,
                        detailsVisibleOverride ?? EntryPreviewPopup.IsOpen,
                        gap: 8);
                }
            }
        });
    }

    private void ApplyContextMenuHighlight() => ContextMenuController.ApplyHighlight();

    private void ClearContextMenuHighlight() => ContextMenuController.ClearHighlight();

    private void MoveContextMenuHighlight(int delta) => ContextMenuController.MoveHighlight(delta);

    private void ActivateContextMenuHighlight() => ContextMenuController.ExecuteSelected();

    private void CloseContextMenuPopup()
    {
        ContextMenuView.DismissMenuTree();
        _menuAltGesture.CancelCloseGesture();
    }

    private void DeactivateContextMenuNavigation()
    {
        ContextMenuController.DeactivateNavigation();
        _menuAltGesture.CancelCloseGesture();
    }
}
