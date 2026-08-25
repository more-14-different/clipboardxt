using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void OpenContextMenuFromKeyboard()
    {
        if (_displayItems.Count == 0) return;
        if (ItemsList.SelectedItem is not ClipboardEntry entry) return;

        SyncContextMenuForEntry(entry);
        RebuildContextMenuNav();
        if (_contextMenuNav.Count == 0) return;

        if (ItemsList.ItemContainerGenerator.ContainerFromItem(entry) is ListBoxItem li)
        {
            ContextPopup.PlacementTarget = li;
            ContextPopup.Placement = PlacementMode.Right;
            ContextPopup.HorizontalOffset = 8;
            ContextPopup.VerticalOffset = 0;
        }
        else
        {
            ContextPopup.PlacementTarget = MainBorder;
            ContextPopup.Placement = PlacementMode.Center;
            ContextPopup.HorizontalOffset = 0;
            ContextPopup.VerticalOffset = 0;
        }

        _menuAltGesture.CancelCloseGesture();
        ContextPopup.IsOpen = true;
        ApplyContextMenuHighlight();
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
        foreach (var (row, _) in _contextMenuNav.Items)
            row.ClearValue(Border.BackgroundProperty);
        _contextMenuNav.Clear();
        ContextPopup.IsOpen = false;
        _menuAltGesture.CancelCloseGesture();
    }
}
