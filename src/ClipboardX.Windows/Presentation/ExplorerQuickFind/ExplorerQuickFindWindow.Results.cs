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

    internal int FirstVisibleIndex => _firstVisibleIndex;
    private int _firstVisibleIndex;
    private int _prevQuickIndexFirstVisible = -1;

    private ScrollViewer? GetListScrollViewer()
    {
        if (VisualTreeHelper.GetChildrenCount(ResultsList) == 0) return null;
        var border = VisualTreeHelper.GetChild(ResultsList, 0) as Decorator;
        return border?.Child as ScrollViewer;
    }

    private void ResultsList_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange == 0 || ResultsList.Items.Count == 0) return;
        var sv = GetListScrollViewer();
        if (sv == null) return;

        double itemHeight = sv.ExtentHeight / ResultsList.Items.Count;
        if (itemHeight <= 0) return;

        int newFirstVisible = Math.Max(0, (int)(sv.VerticalOffset / itemHeight));
        if (newFirstVisible == _firstVisibleIndex) return;

        _firstVisibleIndex = newFirstVisible;
        AssignVisibleQuickIndices(newFirstVisible);
    }

    private void AssignVisibleQuickIndices(int firstVisible)
    {
        var items = ResultsList.ItemsSource as IReadOnlyList<QuickFindResultItem>
            ?? ResultsList.Items.Cast<QuickFindResultItem>().ToList();
        var count = items.Count;
        if (count == 0)
        {
            _prevQuickIndexFirstVisible = firstVisible;
            return;
        }

        var oldFirst = _prevQuickIndexFirstVisible;
        _prevQuickIndexFirstVisible = firstVisible;

        int newLast = Math.Min(firstVisible + 8, count - 1);
        int oldLast = oldFirst >= 0 ? Math.Min(oldFirst + 8, count - 1) : -1;

        int rangeStart = Math.Max(0, Math.Min(firstVisible, oldFirst >= 0 ? oldFirst : firstVisible));
        int rangeEnd = Math.Max(newLast, oldLast);

        for (int i = rangeStart; i <= rangeEnd; i++)
        {
            int rel = i - firstVisible + 1;
            items[i].QuickIndexLabel = rel is >= 1 and <= 9 ? rel.ToString() : "";
        }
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
        _firstVisibleIndex = 0;
        _prevQuickIndexFirstVisible = -1;

        ResultsList.ItemsSource = items;
        AssignVisibleQuickIndices(0);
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
