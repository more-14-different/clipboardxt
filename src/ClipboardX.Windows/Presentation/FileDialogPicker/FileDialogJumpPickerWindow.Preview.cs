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

    private void SyncJumpPreviewWithSelection()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (GetFocusedRow() is { } row)
            {
                SyncJumpActionPanel();
                if (JumpPreviewPopup.IsOpen)
                {
                    FloatingItemPopupPositioner.UpdateDetailsThenReveal(
                        JumpPreviewPopup,
                        () => UpdateJumpPreviewContent(row),
                        () => PositionJumpAuxiliaryPopups());
                }
                if (!JumpActionPopup.IsOpen)
                {
                    PositionJumpAuxiliaryPopups();
                    JumpActionPopup.IsOpen = true;
                }
                PositionJumpAuxiliaryPopups();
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

    private void PositionJumpAuxiliaryPopups(bool? detailsVisibleOverride = null)
    {
        if (GetFocusedRow() is { } focusedRow
            && ItemsList.ItemContainerGenerator.ContainerFromItem(focusedRow) is ListBoxItem row
            && row.IsVisible)
        {
            FloatingItemPopupPositioner.Position(
                row,
                MainBorder,
                JumpActionPopup,
                JumpPreviewPopup,
                detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
            return;
        }

        FloatingItemPopupPositioner.Position(
            MainBorder,
            MainBorder,
            JumpActionPopup,
            JumpPreviewPopup,
            detailsVisibleOverride ?? JumpPreviewPopup.IsOpen);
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
    }
}
