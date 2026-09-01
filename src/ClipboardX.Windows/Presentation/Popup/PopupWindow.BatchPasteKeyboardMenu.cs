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
    private void TryOpenBatchOrContextMenuFromKeyboard()
    {
        if (_displayItems.Count == 0) return;
        if (ItemsList.SelectedItem is not ClipboardEntry) return;

        if (ShouldPreferBatchMenuOverItemContext())
        {
            CloseContextMenuPopup();
            if (ItemsList.SelectedItem is ClipboardEntry entry
                && ItemsList.ItemContainerGenerator.ContainerFromItem(entry) is ListBoxItem li)
            {
                BatchMenuPopup.PlacementTarget = li;
                BatchMenuPopup.Placement = PlacementMode.Right;
            }
            else
            {
                BatchMenuPopup.PlacementTarget = BatchModeHeaderBorder;
                BatchMenuPopup.Placement = PlacementMode.Bottom;
            }
            OpenBatchMenuPopup();
            return;
        }
        OpenContextMenuFromKeyboard();
    }

    private bool ShouldPreferBatchMenuOverItemContext() =>
        GetBatchMode() != BatchPasteQueueMode.Off || _batchQueue.Count > 0;
}
