using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ClipboardManager.Models;
using Media = System.Windows.Media;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void CloseJumpPreviewBubble()
    {
        JumpPreviewPopup.IsOpen = false;
        SyncJumpPreviewWithSelection();
    }

    private void ToggleJumpPreviewBubble()
    {
        FileJumpShortcutHelpPopup.IsOpen = false;
        if (_displayRows.Count == 0) return;
        if (GetFocusedRow() is null) return;

        if (JumpPreviewPopup.IsOpen)
        {
            CloseJumpPreviewBubble();
            return;
        }

        ShowJumpPreviewBubble();
    }

    private void ShowJumpPreviewBubble()
    {
        if (GetFocusedRow() is not { } row) return;
        FloatingItemPopupPositioner.UpdateDetailsThenReveal(
            JumpPreviewPopup,
            () => UpdateJumpPreviewContent(row),
            () => PositionJumpAuxiliaryPopups(detailsVisibleOverride: true));
    }

    private DispatcherOperation? _pendingSyncPreviewOp;

    private void SyncJumpPreviewWithSelection()
    {
        if (_deferInitialActionPanel)
            return;

        if (_pendingSyncPreviewOp?.Status == DispatcherOperationStatus.Pending)
            return;
        // The full action tree includes stable-width measurement for several
        // nested, batch-aware menus. Let the picker paint its first frame before
        // doing that work. Repeated selection/hover/scroll signals coalesce into
        // this one operation, which reads the latest focused row when it runs.
        _pendingSyncPreviewOp = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _pendingSyncPreviewOp = null;
            if (GetFocusedRow() is { } row)
            {
                SyncJumpActionPanel();
                _presentationTrace?.MarkActionReady($"items={JumpActionMenuController.Count}");
                if (JumpPreviewPopup.IsOpen)
                {
                    FloatingItemPopupPositioner.UpdateDetailsThenReveal(
                        JumpPreviewPopup,
                        () => UpdateJumpPreviewContent(row),
                        () => PositionJumpAuxiliaryPopups());
                }
                if (!JumpActionPopup.IsOpen)
                {
                    PositionJumpAuxiliaryPopups(revealActionsPopup: true);
                }
                else
                {
                    PositionJumpAuxiliaryPopups();
                }
            }
            else
            {
                JumpActionMenuController.DeactivateNavigation();
                JumpActionPopup.IsOpen = false;
                JumpPreviewPopup.IsOpen = false;
            }
        });
    }

    private void UpdateJumpPreviewContent(FileJumpPickerRow row)
    {
        var primary = TryFindResource("PrimaryText") as Media.Brush ?? Media.Brushes.White;
        var accent = TryFindResource("AccentBg") as Media.Brush ?? Media.Brushes.Teal;
        var query = _searchText.Trim();

        var tags = row.BuildMetadataChips(SearchQuerySpec.Parse(query)).ToList();
        if (row.IsFavorite)
            tags.Insert(0, new SearchMetadataChip("收藏", false, true));
        JumpPreviewTags.ItemsSource = tags;
        JumpPreviewPath.Inlines.Clear();
        SearchHighlightInlines.Append(
            JumpPreviewPath.Inlines,
            row.Path,
            query,
            primary,
            accent,
            13,
            FontWeights.Normal);
    }

    private void PositionJumpAuxiliaryPopups(
        bool? detailsVisibleOverride = null,
        bool revealActionsPopup = false)
    {
        if (GetFocusedRow() is not { } focusedRow)
        {
            JumpActionPopup.IsOpen = false;
            JumpPreviewPopup.IsOpen = false;
            return;
        }

        var row = ItemsList.ItemContainerGenerator.ContainerFromItem(focusedRow) as ListBoxItem;
        if (row is null || !row.IsVisible)
        {
            ItemsList.UpdateLayout();
            row = ItemsList.ItemContainerGenerator.ContainerFromItem(focusedRow) as ListBoxItem;
        }

        if (row is { IsVisible: true })
        {
            if (revealActionsPopup)
            {
                FloatingItemPopupPositioner.PositionAndShow(
                    row,
                    MainBorder,
                    JumpActionPopup,
                    JumpPreviewPopup,
                    detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
            }
            else
            {
                FloatingItemPopupPositioner.Position(
                    row,
                    MainBorder,
                    JumpActionPopup,
                    JumpPreviewPopup,
                    detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
            }
            return;
        }

        // 容器尚未生成或正在测量布局时，严禁回退对齐到 MainBorder（否则会导致弹窗瞬移到窗口顶端后再跳回）。
        // 调度到 Render 优先级待 WPF 完成虚拟化容器生成后重试。
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            if (GetFocusedRow() == focusedRow
                && ItemsList.ItemContainerGenerator.ContainerFromItem(focusedRow) is ListBoxItem delayedRow
                && delayedRow.IsVisible)
            {
                if (revealActionsPopup)
                {
                    FloatingItemPopupPositioner.PositionAndShow(
                        delayedRow,
                        MainBorder,
                        JumpActionPopup,
                        JumpPreviewPopup,
                        detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
                }
                else
                {
                    FloatingItemPopupPositioner.Position(
                        delayedRow,
                        MainBorder,
                        JumpActionPopup,
                        JumpPreviewPopup,
                        detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
                }
            }
        });
    }

    private void JumpAuxiliaryPopup_Opened(object? sender, EventArgs e)
    {
        _auxiliaryPopupBoundary.Register(sender as System.Windows.Controls.Primitives.Popup);
        SyncJumpPreviewWithSelection();
    }

    private void JumpAuxiliaryPopup_Closed(object? sender, EventArgs e) =>
        _auxiliaryPopupBoundary.Unregister(sender as System.Windows.Controls.Primitives.Popup);

    private void JumpAuxiliaryPopup_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _clickReceivedByJumpPicker = true;
        JumpActionMenuController.ActivateNavigation();
    }
}
