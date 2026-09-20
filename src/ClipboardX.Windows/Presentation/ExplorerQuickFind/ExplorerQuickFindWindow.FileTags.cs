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

    internal void OpenFileTagEditor() => OpenFileTagEditor(TagMutationKind.Set);

    internal void OpenFileTagEditor(TagMutationKind kind)
    {
        var items = GetSelectedFileTagItems();
        if (items.Count == 0) return;

        _actionMenuController?.DeactivateNavigation();
        QuickFindShortcutHelpPopup.IsOpen = false;
        ResultActionPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;

        _fileTagEditPaths = items.Select(item => item.FullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _fileTagMutationKind = kind;
        FileTagEditTitle.Text = kind switch
        {
            TagMutationKind.Append => "追加文件标签",
            TagMutationKind.Remove => "删除指定文件标签",
            _ => "设置文件标签"
        };
        FileTagEditPreview.Text = items.Count == 1
            ? items[0].FileName
            : $"已选择 {items.Count} 个文件";
        FileTagEditInstruction.Text = kind switch
        {
            TagMutationKind.Append => "用逗号分隔；输入的标签会追加到每个文件",
            TagMutationKind.Remove => "用逗号分隔；只删除输入的标签",
            _ => "用逗号分隔；将以此列表覆盖所选文件的标签"
        };
        var text = kind == TagMutationKind.Set && items.Count == 1
            ? string.Join(", ", items[0].FileTags)
            : "";
        _fileTagEditor.Restore(text, text.Length, -1);
        FileTagEditBox.UpdateSearchUI();
        FileTagEditBox.ClearResultCount();
        _isFileTagEditorOpen = true;
        FileTagEditPopup.IsOpen = true;
        RefreshFileTagSuggestions();
    }

    internal void CommitFileTagEdit()
    {
        if (!FileTagEditPopup.IsOpen || _fileTagEditPaths.Count == 0) return;
        var paths = _fileTagEditPaths;
        var kind = _fileTagMutationKind;
        var text = _fileTagEditor.Text;
        if (kind is TagMutationKind.Append or TagMutationKind.Remove
            && TagMutation.Parse(text).Count == 0)
            return;
        CancelFileTagEdit();
        FileTagsChangedRequested?.Invoke(paths, kind, text);
    }

    internal void CancelFileTagEdit()
    {
        if (FileTagEditPopup == null) return;
        _isFileTagEditorOpen = false;
        FileTagEditBox?.EndSearchMouseSelection();
        FileTagEditPopup.IsOpen = false;
        FileTagSuggestionList.ItemsSource = null;
        FileTagSuggestionBorder.Visibility = System.Windows.Visibility.Collapsed;
        _fileTagEditPaths = [];
        _fileTagMutationKind = TagMutationKind.Set;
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

    internal void ExecuteClearAllFileTags()
    {
        var paths = GetSelectedFileTagItems()
            .Select(item => item.FullPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (paths.Count > 0)
            FileTagsChangedRequested?.Invoke(paths, TagMutationKind.Clear, "");
    }

    private List<QuickFindResultItem> GetSelectedFileTagItems()
    {
        var items = ResultsList.SelectedItems.Cast<QuickFindResultItem>()
            .Where(item => !item.IsDirectory)
            .ToList();
        if (items.Count == 0 && GetFocusedResultItem() is { IsDirectory: false } focused)
            items.Add(focused);
        return items;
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
