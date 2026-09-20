using System.Windows.Input;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    /// <summary>
    /// Read by the dedicated low-level keyboard-hook thread. Never derive this
    /// value from a WPF dependency property: Popup.IsOpen is UI-thread-affine.
    /// </summary>
    internal bool IsFileTagEditorOpen => _isFileTagEditorOpen;

    internal void SetAvailableFileTags(IEnumerable<string> tags)
    {
        _availableFileTags = tags
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (_isFileTagEditorOpen)
            RefreshFileTagSuggestions();
    }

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
        RefreshFileTagSuggestions();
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
        FileTagSuggestionList.ItemsSource = null;
        FileTagSuggestionBorder.Visibility = System.Windows.Visibility.Collapsed;
        _fileTagEditPath = "";
        _fileTagEditor.Reset();
    }

    internal void InsertFileTagEditorChar(char character)
    {
        if (_fileTagEditor.Text.Length >= SearchEditorText.MaxLength
            && !_fileTagEditor.TryGetSelection(out _, out _)) return;
        FileTagEditBox.InsertChar(character);
    }

    internal void MoveFileTagEditorCaretLeft(bool byUnit, bool shift)
    {
        FileTagEditBox.MoveCaretLeft(byUnit, shift);
        RefreshFileTagSuggestions();
    }

    internal void MoveFileTagEditorCaretRight(bool byUnit, bool shift)
    {
        FileTagEditBox.MoveCaretRight(byUnit, shift);
        RefreshFileTagSuggestions();
    }

    internal void MoveFileTagEditorCaret(int index, bool shift)
    {
        FileTagEditBox.MoveCaret(index, shift);
        RefreshFileTagSuggestions();
    }

    internal void DeleteFileTagEditorBackward(bool byUnit) =>
        FileTagEditBox.DeleteBackward(byUnit);

    internal void DeleteFileTagEditorForward(bool byUnit) =>
        FileTagEditBox.DeleteForward(byUnit);

    internal void HandleFileTagEditorCommand(SearchEditKeyCommandResolver.Command command)
    {
        FileTagEditBox.HandleKeyCommand(command);
        RefreshFileTagSuggestions();
    }

    internal void PasteIntoFileTagEditor() => _ = FileTagEditBox.PasteSystemClipboardAsync();

    internal void MoveFileTagSuggestion(int delta)
    {
        if (FileTagSuggestionBorder.Visibility != System.Windows.Visibility.Visible
            || FileTagSuggestionList.Items.Count == 0) return;
        var count = FileTagSuggestionList.Items.Count;
        var current = FileTagSuggestionList.SelectedIndex;
        FileTagSuggestionList.SelectedIndex = current < 0
            ? (delta < 0 ? count - 1 : 0)
            : (current + delta + count) % count;
        FileTagSuggestionList.ScrollIntoView(FileTagSuggestionList.SelectedItem);
    }

    internal void AcceptFileTagSuggestionOrCommit(bool commitWhenUnselected)
    {
        if (FileTagSuggestionList.SelectedItem is string selected)
        {
            ApplyFileTagSuggestion(selected);
            return;
        }
        if (!commitWhenUnselected && FileTagSuggestionList.Items.Count > 0)
        {
            ApplyFileTagSuggestion((string)FileTagSuggestionList.Items[0]);
            return;
        }
        if (commitWhenUnselected)
            CommitFileTagEdit();
    }

    private void RefreshFileTagSuggestions()
    {
        if (!_isFileTagEditorOpen)
        {
            FileTagSuggestionBorder.Visibility = System.Windows.Visibility.Collapsed;
            return;
        }

        var matches = TagSuggestionMatcher.Match(
            _availableFileTags,
            _fileTagEditor.Text,
            _fileTagEditor.CaretIndex,
            TagSuggestionMatcher.TagSeparators);
        FileTagSuggestionList.ItemsSource = matches;
        FileTagSuggestionList.SelectedIndex = -1;
        FileTagSuggestionBorder.Visibility = matches.Count > 0
            ? System.Windows.Visibility.Visible
            : System.Windows.Visibility.Collapsed;
    }

    private void ApplyFileTagSuggestion(string suggestion)
    {
        var replacement = TagSuggestionMatcher.Apply(
            _fileTagEditor.Text,
            _fileTagEditor.CaretIndex,
            suggestion,
            TagSuggestionMatcher.TagSeparators);
        _fileTagEditor.Restore(replacement.Text, replacement.CaretIndex, -1);
        FileTagEditBox.UpdateSearchUI();
        RefreshFileTagSuggestions();
    }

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

    private void FileTagSuggestion_Click(object sender, MouseButtonEventArgs e)
    {
        if (FileTagSuggestionList.SelectedItem is not string selected) return;
        e.Handled = true;
        ApplyFileTagSuggestion(selected);
    }
}
