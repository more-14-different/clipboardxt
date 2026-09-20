using System.Windows.Input;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    /// <summary>
    /// Read by the dedicated low-level keyboard-hook thread. Never derive this
    /// value from a WPF dependency property: Popup.IsOpen is UI-thread-affine.
    /// </summary>
    internal bool IsFileTagEditorOpen => _isFileTagEditorOpen;

    internal void OpenFileTagEditor()
    {
        var item = GetFocusedResultItem();
        if (item == null || item.IsDirectory) return;

        _actionMenuController?.DeactivateNavigation();
        QuickFindShortcutHelpPopup.IsOpen = false;
        ResultActionPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;

        _fileTagEditPath = item.FullPath;
        FileTagEditPreview.Text = item.FileName;
        var text = string.Join(", ", item.FileTags);
        _fileTagEditor.Restore(text, text.Length, -1);
        FileTagEditBox.UpdateSearchUI();
        FileTagEditBox.ClearResultCount();
        _isFileTagEditorOpen = true;
        FileTagEditPopup.IsOpen = true;
    }

    internal void CommitFileTagEdit()
    {
        if (!FileTagEditPopup.IsOpen || string.IsNullOrWhiteSpace(_fileTagEditPath)) return;
        var path = _fileTagEditPath;
        var text = _fileTagEditor.Text;
        CancelFileTagEdit();
        FileTagsChangedRequested?.Invoke(path, text);
    }

    internal void CancelFileTagEdit()
    {
        if (FileTagEditPopup == null) return;
        _isFileTagEditorOpen = false;
        FileTagEditBox?.EndSearchMouseSelection();
        FileTagEditPopup.IsOpen = false;
        _fileTagEditPath = "";
        _fileTagEditor.Reset();
    }

    internal void InsertFileTagEditorChar(char character)
    {
        if (_fileTagEditor.Text.Length >= SearchEditorText.MaxLength
            && !_fileTagEditor.TryGetSelection(out _, out _)) return;
        FileTagEditBox.InsertChar(character);
    }

    internal void MoveFileTagEditorCaretLeft(bool byUnit, bool shift) =>
        FileTagEditBox.MoveCaretLeft(byUnit, shift);

    internal void MoveFileTagEditorCaretRight(bool byUnit, bool shift) =>
        FileTagEditBox.MoveCaretRight(byUnit, shift);

    internal void MoveFileTagEditorCaret(int index, bool shift) =>
        FileTagEditBox.MoveCaret(index, shift);

    internal void DeleteFileTagEditorBackward(bool byUnit) =>
        FileTagEditBox.DeleteBackward(byUnit);

    internal void DeleteFileTagEditorForward(bool byUnit) =>
        FileTagEditBox.DeleteForward(byUnit);

    internal void HandleFileTagEditorCommand(SearchEditKeyCommandResolver.Command command) =>
        FileTagEditBox.HandleKeyCommand(command);

    internal void PasteIntoFileTagEditor() => _ = FileTagEditBox.PasteSystemClipboardAsync();

    internal void ExecuteRemoveFileTags()
    {
        var items = ResultsList.SelectedItems.Cast<QuickFindResultItem>().ToList();
        if (items.Count == 0 && GetFocusedResultItem() is { } focused)
            items.Add(focused);

        var paths = items
            .Where(item => !item.IsDirectory && item.HasFileTags)
            .Select(item => item.FullPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (paths.Count > 0)
            FileTagsRemoveRequested?.Invoke(paths);
    }

    private void FileTagConfirm_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CommitFileTagEdit();
    }

    private void FileTagCancel_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CancelFileTagEdit();
    }
}
