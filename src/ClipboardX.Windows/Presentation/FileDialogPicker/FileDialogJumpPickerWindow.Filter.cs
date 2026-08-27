using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow : Window
{
    private void ToggleFavoritesFilter(int direction = 1)
    {
        var currentIndex = (int)_filterMode;
        SelectFileJumpFilter((currentIndex + (direction < 0 ? 2 : 1)) % 3);
    }

    private void FileJumpFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == FileJumpFilterTabs)
            SelectFileJumpFilter(FileJumpFilterTabs.SelectedIndex);
    }

    private void SelectFileJumpFilter(int index)
    {
        var next = index switch
        {
            1 => FileJumpPickerFilterMode.FavoritesOnly,
            2 => FileJumpPickerFilterMode.RecentOnly,
            _ => FileJumpPickerFilterMode.All,
        };
        if (_filterMode == next) return;

        _filterMode = next;
        UpdateFilterModeUi();
        ResetSearchEditorState();
        var keepPath = (ItemsList.SelectedItem as FileJumpPickerRow)?.Path;
        RefreshFilter();
        if (string.IsNullOrEmpty(keepPath)) return;

        var indexToRestore = _displayRows
            .ToList()
            .FindIndex(row => string.Equals(
                row.Path,
                keepPath,
                StringComparison.OrdinalIgnoreCase));
        if (indexToRestore >= 0)
            ItemsList.SelectedIndex = indexToRestore;
    }

    private void UpdateFilterModeUi()
    {
        var selectedIndex = (int)_filterMode;
        if (FileJumpFilterTabs.SelectedIndex != selectedIndex)
            FileJumpFilterTabs.SelectedIndex = selectedIndex;
    }
}
