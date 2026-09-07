using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private bool _isUpdatingFilterModeUi;

    private void ToggleFavoritesFilter(int direction = 1)
    {
        var currentIndex = (int)_filterMode;
        SelectFileJumpFilter((currentIndex + (direction < 0 ? 2 : 1)) % 3);
    }

    private void FileJumpFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingFilterModeUi) return;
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
        RefreshFilter();
    }

    private void UpdateFilterModeUi()
    {
        var selectedIndex = (int)_filterMode;
        if (FileJumpFilterTabs.SelectedIndex != selectedIndex)
        {
            _isUpdatingFilterModeUi = true;
            try
            {
                FileJumpFilterTabs.SelectedIndex = selectedIndex;
            }
            finally
            {
                _isUpdatingFilterModeUi = false;
            }
        }
    }
}
