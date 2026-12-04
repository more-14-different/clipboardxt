using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    internal void ToggleDetailsPopup()
    {
        if (ResultDetailsPopup.IsOpen)
        {
            ResultDetailsPopup.IsOpen = false;
            QueueAuxiliaryPopupSync();
            return;
        }

        if (GetFocusedResultItem() is not { } item) return;
        var row = ResultsList.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
        if (row is not { IsVisible: true })
        {
            ResultsList.ScrollIntoView(item);
            ResultsList.UpdateLayout();
            row = ResultsList.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
        }
        if (row is not { IsVisible: true })
            return;

        FloatingItemPopupPositioner.UpdateDetailsThenReveal(
            ResultDetailsPopup,
            () => UpdateResultDetails(item),
            () => FloatingItemPopupPositioner.Position(
                row,
                MainBorder,
                ResultActionPopup,
                ResultDetailsPopup,
                detailsVisible: true));
    }

    internal bool CloseDetailsPopupIfOpen()
    {
        if (!ResultDetailsPopup.IsOpen) return false;
        ResultDetailsPopup.IsOpen = false;
        QueueAuxiliaryPopupSync();
        return true;
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[e.AddedItems.Count - 1] is QuickFindResultItem added)
        {
            SetSelectionOutlineFocus(added);
            SetHitFocus(added);
        }
        else if (_selectionOutlineFocusItem != null
                 && !ResultsList.SelectedItems.Contains(_selectionOutlineFocusItem))
        {
            var fallback = ResultsList.SelectedItem as QuickFindResultItem
                           ?? ResultsList.SelectedItems.Cast<QuickFindResultItem>().LastOrDefault();
            SetSelectionOutlineFocus(fallback);
            SetHitFocus(fallback);
        }
        QueueAuxiliaryPopupSync();
    }

    private void ResultAuxiliaryPopup_Opened(object? sender, EventArgs e) =>
        QueueAuxiliaryPopupSync();

    private void QueueAuxiliaryPopupSync()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (_pendingAuxiliaryPopupSync?.Status == DispatcherOperationStatus.Pending)
            return;

        _pendingAuxiliaryPopupSync = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _pendingAuxiliaryPopupSync = null;
            SyncAuxiliaryPopups();
        });
    }

    private void SyncAuxiliaryPopups()
    {
        if (QuickFindShortcutHelpPopup.IsOpen || FileTagEditPopup.IsOpen)
        {
            ResultActionPopup.IsOpen = false;
            ResultDetailsPopup.IsOpen = false;
            return;
        }

        if (!IsVisible
            || GetFocusedResultItem() is not { } item)
        {
            ResultActionPopup.IsOpen = false;
            ResultDetailsPopup.IsOpen = false;
            return;
        }

        var row = ResultsList.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
        if (row is not { IsVisible: true })
        {
            ResultsList.ScrollIntoView(item);
            ResultsList.UpdateLayout();
            row = ResultsList.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
        }
        if (row is not { IsVisible: true })
        {
            ResultActionPopup.IsOpen = false;
            return;
        }

        SyncResultActionPanel();
        _presentationTrace?.MarkActionReady($"items={ActionMenuController.Count}");
        if (ResultDetailsPopup.IsOpen)
        {
            FloatingItemPopupPositioner.UpdateDetailsThenReveal(
                ResultDetailsPopup,
                () => UpdateResultDetails(item),
                () => FloatingItemPopupPositioner.Position(
                    row,
                    MainBorder,
                    ResultActionPopup,
                    ResultDetailsPopup,
                    detailsVisible: true));
        }
        else
        {
            UpdateResultDetails(item);
        }
        FloatingItemPopupPositioner.PositionAndShow(
            row,
            MainBorder,
            ResultActionPopup,
            ResultDetailsPopup,
            ResultDetailsPopup.IsOpen);
    }

    private void UpdateResultDetails(QuickFindResultItem item)
    {
        var tags = item.MetadataChips.ToList();
        if (item.IsFavorite)
            tags.Insert(0, new SearchMetadataChip("收藏", false, true));
        ResultDetailsTags.ItemsSource = tags;
        ResultDetailsName.Text = item.FileName;
        ResultDetailsType.Text = item.IsDirectory ? "文件夹" : "文件";
        ResultDetailsPath.Text = item.FullPath;
    }
}
