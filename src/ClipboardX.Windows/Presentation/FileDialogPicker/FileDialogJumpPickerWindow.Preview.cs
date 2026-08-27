using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ClipboardManager.Models;
using Media = System.Windows.Media;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow : Window
{
    private void CloseJumpPreviewBubble() => JumpPreviewPopup.IsOpen = false;

    private void ToggleJumpPreviewBubble()
    {
        FileJumpShortcutHelpPopup.IsOpen = false;
        if (_displayRows.Count == 0) return;
        if (ItemsList.SelectedItem is not FileJumpPickerRow) return;

        if (JumpPreviewPopup.IsOpen)
        {
            CloseJumpPreviewBubble();
            return;
        }

        ShowJumpPreviewBubble();
    }

    private void ShowJumpPreviewBubble()
    {
        if (ItemsList.SelectedItem is not FileJumpPickerRow row) return;
        UpdateJumpPreviewContent(row);
        PositionJumpPreviewPopup();
        JumpPreviewPopup.IsOpen = true;
    }

    private void SyncJumpPreviewWithSelection()
    {
        if (!JumpPreviewPopup.IsOpen) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!JumpPreviewPopup.IsOpen) return;
            if (ItemsList.SelectedItem is FileJumpPickerRow row)
            {
                UpdateJumpPreviewContent(row);
                PositionJumpPreviewPopup();
            }
            else
            {
                CloseJumpPreviewBubble();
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

    private void PositionJumpPreviewPopup()
    {
        if (ItemsList.SelectedItem != null
            && ItemsList.ItemContainerGenerator.ContainerFromItem(ItemsList.SelectedItem) is ListBoxItem row
            && row.IsVisible)
        {
            JumpPreviewPopup.PlacementTarget = row;
            JumpPreviewPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
            JumpPreviewPopup.HorizontalOffset = 10;
            JumpPreviewPopup.VerticalOffset = -16;
            return;
        }

        JumpPreviewPopup.PlacementTarget = MainBorder;
        JumpPreviewPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Right;
        JumpPreviewPopup.HorizontalOffset = 10;
        JumpPreviewPopup.VerticalOffset = 0;
    }
}
