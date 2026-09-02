using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow : Window
{
    private void CacheBrushes()
    {
        _primaryBrush ??= (Brush)FindResource("PrimaryText");
        _secondaryBrush ??= (Brush)FindResource("SecondaryText");
        _mutedBrush ??= (Brush)FindResource("MutedText");
        if (_highlightBrush == null)
        {
            try
            {
                _highlightBrush = (Brush)FindResource("AccentBg");
            }
            catch
            {
                _highlightBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x13, 0x94, 0x93));
            }
        }
    }

    public void SetQueryText(string folderLabel, string typing, string? highlightNeedle = null)
    {
        FolderLabel.Text = folderLabel;
        SetCurrentValue(HighlightSearchQueryProperty, highlightNeedle ?? typing.Trim());
        RefreshSearchEditor();
    }

    public void RefreshSearchEditor()
    {
        CacheBrushes();
        SearchMouseController.Render(_primaryBrush!, _highlightBrush!);
        SearchCountText.Text = ResultsList.Items.Count > 0
            ? $"{ResultsList.Items.Count} 条结果"
            : "";
    }

    public void SetResults(
        IReadOnlyList<QuickFindResultItem> items,
        string? status,
        string? countLine = null,
        string? highlightNeedle = null)
    {
        CacheBrushes();
        SetSelectionOutlineFocus(null);
        SetHitFocus(null);
        for (int idx = 0; idx < items.Count; idx++)
            items[idx].QuickIndexLabel = idx < 9 ? (idx + 1).ToString() : "";

        ResultsList.ItemsSource = items;
        _selectionCursor.Reset();
        SetCurrentValue(HighlightSearchQueryProperty, highlightNeedle ?? "");

        if (ResultsList.Items.Count > 0)
            ResultsList.SelectedIndex = 0;

        CountLabel.Text = items.Count > 0
            ? (countLine ?? $"{items.Count} 项")
            : "";
        SearchCountText.Text = items.Count > 0 ? $"{items.Count} 条结果" : "";
        HintLabel.Text = string.IsNullOrEmpty(status) ? DefaultHint : status;
        QueueAuxiliaryPopupSync();
    }

    private SearchEditorMouseController SearchMouseController =>
        _searchMouseController ??= new(
            SearchTextBlock,
            _searchEditor,
            RefreshSearchEditor,
            IsPhysicalShiftDown);

    private static bool IsPhysicalShiftDown() =>
        (Win32.GetAsyncKeyState(0x10) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(0xA0) & 0x8000) != 0
        || (Win32.GetAsyncKeyState(0xA1) & 0x8000) != 0;

    private void SearchTextBlock_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        SearchMouseController.PreviewMouseLeftButtonDown(e);

    private void SearchTextBlock_PreviewMouseMove(object sender, MouseEventArgs e) =>
        SearchMouseController.PreviewMouseMove(e);

    private void SearchTextBlock_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) =>
        SearchMouseController.PreviewMouseLeftButtonUp(e);

    private void SearchTextBlock_LostMouseCapture(object sender, MouseEventArgs e) =>
        _searchMouseController?.LostMouseCapture();
}
