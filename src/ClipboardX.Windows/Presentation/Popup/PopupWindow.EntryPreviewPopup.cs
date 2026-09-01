using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using ClipboardManager.Models;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void CloseEntryPreviewBubble()
    {
        EntryPreviewPopup.IsOpen = false;
        _entryPreviewImageNavigator.Clear();
        PositionEntryAuxiliaryPopups();
    }

    private void ToggleEntryPreviewBubble()
    {
        if (_displayItems.Count == 0) return;
        if (ItemsList.SelectedItem is not ClipboardEntry) return;

        if (EntryPreviewPopup.IsOpen)
        {
            CloseEntryPreviewBubble();
            return;
        }

        ShowEntryPreviewBubble();
    }

    /// <summary>打开预览气泡（不关闭已打开的预览；用于中键切换条目时更新内容）。</summary>
    private void ShowEntryPreviewBubble()
    {
        if (_displayItems.Count == 0) return;
        if (ItemsList.SelectedItem is not ClipboardEntry entry) return;

        FloatingItemPopupPositioner.UpdateDetailsThenReveal(
            EntryPreviewPopup,
            () => UpdateEntryPreviewBubbleContent(entry),
            () => PositionEntryAuxiliaryPopups(entry, detailsVisibleOverride: true));
    }

    private void SyncEntryPreviewWithSelection()
    {
        if (!EntryPreviewPopup.IsOpen) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!EntryPreviewPopup.IsOpen) return;
            if (ItemsList.SelectedItem is ClipboardEntry e)
            {
                FloatingItemPopupPositioner.UpdateDetailsThenReveal(
                    EntryPreviewPopup,
                    () => UpdateEntryPreviewBubbleContent(e),
                    () => PositionEntryAuxiliaryPopups());
            }
            else
                CloseEntryPreviewBubble();
        });
    }
}
