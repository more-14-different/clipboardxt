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

public partial class PopupWindow
{
    private bool _isUpdatingTypeFilterUi;

    private void TypeFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingTypeFilterUi) return;
        if (e.Source == TypeFilterTabs)
            SelectTypeFilterTab(TypeFilterTabs.SelectedIndex);
    }

    private int CurrentTypeFilterTabIndex => _quickPhraseOnly
        ? 4
        : _typeFilter switch
        {
            EntryType.Text => 1,
            EntryType.Image => 2,
            EntryType.Files => 3,
            _ => 0
        };

    private void CycleTypeFilter(int direction = 1)
    {
        var current = CurrentTypeFilterTabIndex;
        var next = direction < 0
            ? current is >= 1 and <= 3 ? current - 1 : 3
            : current is >= 0 and <= 2 ? current + 1 : 0;
        SelectTypeFilterTab(next);
    }

    private void SelectTypeFilterTab(int index)
    {
        index = Math.Clamp(index, 0, 4);
        var quickPhraseOnly = index == 4;
        EntryType? typeFilter = index switch
        {
            1 => EntryType.Text,
            2 => EntryType.Image,
            3 => EntryType.Files,
            _ => null
        };
        if (_quickPhraseOnly == quickPhraseOnly && _typeFilter == typeFilter) return;

        _quickPhraseOnly = quickPhraseOnly;
        _typeFilter = typeFilter;
        UpdateTypeFilterUi();
        RefreshFilter(resetDisplayItems: true);
    }

    private void ToggleQuickPhraseFilter()
    {
        SelectTypeFilterTab(_quickPhraseOnly ? 0 : 4);
    }

    private void UpdateTypeFilterUi()
    {
        if (TypeFilterTabs.SelectedIndex != CurrentTypeFilterTabIndex)
        {
            _isUpdatingTypeFilterUi = true;
            try
            {
                TypeFilterTabs.SelectedIndex = CurrentTypeFilterTabIndex;
            }
            finally
            {
                _isUpdatingTypeFilterUi = false;
            }
        }
    }

    private void PasteByIndex(int index)
    {
        var item = _displayItems.FirstOrDefault(i => i.DisplayIndex == index);
        if (item == null) return;
        ItemsList.SelectedItem = item;
        int li = _displayItems.IndexOf(item);
        if (li >= 0) _selectionCursor.SetMouseAnchor(_displayItems.Count, li);
        PasteSelectedItem();
    }
}
