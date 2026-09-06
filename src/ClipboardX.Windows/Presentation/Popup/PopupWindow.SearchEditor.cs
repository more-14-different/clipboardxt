using System.Threading.Tasks;
using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow
{
    private void UpdateSearchUI()
    {
        SearchBox.SetResultCount(_displayItems.Count);
        SetCurrentValue(HighlightSearchQueryProperty, _searchText.Trim());
    }

    private void ResetSearchEditorState()
    {
        SearchBox.Reset();
    }

    private void ClearSearchText() => SearchBox.Clear();

    private void InsertSearchChar(char character) => SearchBox.InsertChar(character);

    private void MoveSearchCaretLeft(bool ctrl, bool shift) => SearchBox.MoveCaretLeft(ctrl, shift);

    private void MoveSearchCaretRight(bool ctrl, bool shift) => SearchBox.MoveCaretRight(ctrl, shift);

    private void DeleteSearchBackward(bool ctrl) => SearchBox.DeleteBackward(ctrl);

    private void DeleteSearchForward(bool ctrl) => SearchBox.DeleteForward(ctrl);

    private void MoveSearchCaret(int newIndex, bool extendSelection) => SearchBox.MoveCaret(newIndex, extendSelection);

    private void InsertPastedSearchText(string? text) => SearchBox.InsertPastedText(text);

    private async Task PasteSystemClipboardIntoSearchAsync()
    {
        if (!_isPopupVisible) return;
        await SearchBox.PasteSystemClipboardAsync();
    }

    private void SelectAllSearchText() => SearchBox.SelectAll();

    private async Task CopySearchSelectionAsync() => await SearchBox.CopySearchSelectionAsync();

    private async Task CutSearchSelectionAsync() => await SearchBox.CutSearchSelectionAsync();

    private void UndoSearchEdit() => SearchBox.Undo();

    private void RedoSearchEdit() => SearchBox.Redo();

    private bool TryGetSearchSelection(out int start, out int end) =>
        _searchEditor.TryGetSelection(out start, out end);
}
