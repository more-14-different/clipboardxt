using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using Media = System.Windows.Media;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void UpdateSearchChrome()
    {
        SearchBox.SetResultCount(_displayRows.Count);
        SetCurrentValue(HighlightSearchQueryProperty, _searchText.Trim());
    }

    private void ClearSearchText() => SearchBox.Clear();

    private void ResetSearchEditorState()
    {
        SearchBox.Reset();
        _hasSearchText = false;
    }

    private void InsertSearchChar(char character) => SearchBox.InsertChar(character);

    internal void InsertPastedSearchText(string? text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => InsertPastedSearchText(text));
            return;
        }
        if (!CanReceiveSearchPaste) return;

        SearchBox.InsertPastedText(text);
    }

    internal bool TryGetSearchPasteScreenAnchor(out System.Windows.Point anchor)
    {
        anchor = default;
        if (!CanReceiveSearchPaste || PresentationSource.FromVisual(this) == null) return false;
        return SearchBox.TryGetSearchPasteScreenAnchor(out anchor, MainBorder, FileJumpHeaderPanel);
    }

    private async Task PasteSystemClipboardIntoSearchAsync()
    {
        if (!CanReceiveSearchPaste) return;
        await SearchBox.PasteSystemClipboardAsync();
    }

    private void MoveSearchCaretLeft(bool ctrl, bool shift) =>
        SearchBox.MoveCaretLeft(ctrl, shift);

    private void MoveSearchCaretRight(bool ctrl, bool shift) =>
        SearchBox.MoveCaretRight(ctrl, shift);

    private void DeleteSearchBackward(bool ctrl) =>
        SearchBox.DeleteBackward(ctrl);

    private void DeleteSearchForward(bool ctrl) =>
        SearchBox.DeleteForward(ctrl);

    private void MoveSearchCaret(int newIndex, bool extendSelection) =>
        SearchBox.MoveCaret(newIndex, extendSelection);

    private void SelectAllSearchText() =>
        SearchBox.SelectAll();

    private Task CopySearchSelectionAsync() =>
        SearchBox.CopySearchSelectionAsync();

    private Task CutSearchSelectionAsync() =>
        SearchBox.CutSearchSelectionAsync();

    private void UndoSearchEdit() =>
        SearchBox.Undo();

    private void RedoSearchEdit() =>
        SearchBox.Redo();

    private bool TryGetSearchSelection(out int start, out int end) =>
        _searchEditor.TryGetSelection(out start, out end);

    private void RefreshAfterSearchTextEdit()
    {
        _hasSearchText = _searchEditor.HasText;
        ScheduleSearchRefresh();
    }
}
