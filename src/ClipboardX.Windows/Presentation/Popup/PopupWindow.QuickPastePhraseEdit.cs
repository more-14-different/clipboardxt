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
    private IReadOnlyList<ClipboardEntry> _phraseEditEntries = [];
    private TagMutationKind _phraseMutationKind = TagMutationKind.Set;
    private readonly SearchEditorState _phraseEditor = new();

    private void AddQuickPaste(ClipboardEntry source) =>
        OpenShortcutPhraseEditor(TagMutationKind.Set, source);

    private void OpenShortcutPhraseEditor(TagMutationKind kind, ClipboardEntry? fallback = null)
    {
        var entries = GetSelectedShortcutPhraseEntries(fallback);
        if (entries.Count == 0) return;

        _phraseEditEntries = entries;
        _phraseMutationKind = kind;
        PhraseEditTitle.Text = kind switch
        {
            TagMutationKind.Append => "追加快捷短语",
            TagMutationKind.Remove => "删除指定快捷短语",
            _ => "设置快捷短语"
        };
        PhraseEditInstruction.Text = kind switch
        {
            TagMutationKind.Append => "用逗号分隔；追加到每个条目",
            TagMutationKind.Remove => "用逗号分隔；只删除输入的短语",
            _ => "用逗号分隔；覆盖所选条目的短语"
        };
        if (entries.Count == 1)
        {
            var previewText = entries[0].Preview;
            PhrasePreview.Text = previewText.Length > 60 ? previewText[..60] + "..." : previewText;
        }
        else
        {
            PhrasePreview.Text = $"已选择 {entries.Count} 个条目";
        }
        var phrase = kind == TagMutationKind.Set && entries.Count == 1
            ? entries[0].ShortcutPhrase ?? ""
            : "";
        _phraseEditor.Restore(phrase, phrase.Length, -1);
        PhraseEditPopup.IsOpen = true;
        RefreshPhraseEditDisplay();
    }

    private void CommitPhraseEdit()
    {
        var phrase = _phraseEditor.Text.Trim();
        if (_phraseEditEntries.Count == 0)
        {
            ResetPhraseEditState();
            return;
        }

        var kind = _phraseMutationKind;
        if (kind is TagMutationKind.Append or TagMutationKind.Remove
            && TagMutation.Parse(phrase).Count == 0)
            return;

        ApplyShortcutPhraseMutation(_phraseEditEntries, kind, phrase);
        ResetPhraseEditState();
    }

    private void ApplyShortcutPhraseMutation(
        IReadOnlyList<ClipboardEntry> entries,
        TagMutationKind kind,
        string requested)
    {
        var quickPastesChanged = false;
        foreach (var source in entries.Distinct().ToArray())
        {
            var phrase = TagMutation.ApplyText(source.ShortcutPhrase, kind, requested);
            if (source.IsQuickPaste)
            {
                _quickPastes.RemoveAll(q => q.Content == source.TextContent);
                if (phrase.Length == 0)
                    _allItems.Remove(source);
                else
                    _quickPastes.Add(new QuickPasteEntry { Phrase = phrase, Content = source.TextContent ?? "" });
                source.ShortcutPhrase = phrase;
                quickPastesChanged = true;
            }
            else
            {
                source.ShortcutPhrase = phrase;
                if (source.IsArchived)
                    _historyStore.TryRestoreArchived(source);
                if (source.PersistedId is long id)
                {
                    _historyStore.TryUpdateShortcutPhrase(id, phrase);
                    _historyStore.TryUpdateStarred(id, true);
                }
                source.IsStarred = true;
            }
        }

        if (quickPastesChanged)
            SaveQuickPastes();
        RefreshFilter();
    }

    private List<ClipboardEntry> GetSelectedShortcutPhraseEntries(ClipboardEntry? fallback = null)
    {
        var entries = ItemsList.SelectedItems.Cast<ClipboardEntry>()
            .Where(entry => _displayItems.Contains(entry))
            .OrderBy(entry => _displayItems.IndexOf(entry))
            .ToList();
        fallback ??= _contextEntry;
        if (entries.Count == 0 && fallback != null)
            entries.Add(fallback);
        return entries;
    }

    private void ResetPhraseEditState()
    {
        EndPhraseMouseSelection();
        PhraseEditPopup.IsOpen = false;
        PhraseSuggestionList.ItemsSource = null;
        PhraseSuggestionBorder.Visibility = Visibility.Collapsed;
        _phraseEditEntries = [];
        _phraseMutationKind = TagMutationKind.Set;
        _phraseEditor.Reset();
    }

    private IReadOnlyList<string> AvailableShortcutPhrases() => _allItems
        .Select(item => item.ShortcutPhrase)
        .Concat(_quickPastes.Select(item => item.Phrase))
        .Where(phrase => !string.IsNullOrWhiteSpace(phrase))
        .SelectMany(phrase => TagMutation.Parse(phrase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private void RefreshPhraseSuggestions()
    {
        if (!_isPhraseEditPopupOpen && !PhraseEditPopup.IsOpen)
        {
            PhraseSuggestionBorder.Visibility = Visibility.Collapsed;
            return;
        }

        var matches = TagSuggestionMatcher.Match(
            AvailableShortcutPhrases(),
            _phraseEditor.Text,
            _phraseEditor.CaretIndex,
            TagSuggestionMatcher.TagSeparators);
        PhraseSuggestionList.ItemsSource = matches;
        PhraseSuggestionList.SelectedIndex = -1;
        PhraseSuggestionBorder.Visibility = matches.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void MovePhraseSuggestion(int delta)
    {
        if (PhraseSuggestionBorder.Visibility != Visibility.Visible
            || PhraseSuggestionList.Items.Count == 0) return;
        var count = PhraseSuggestionList.Items.Count;
        var current = PhraseSuggestionList.SelectedIndex;
        PhraseSuggestionList.SelectedIndex = current < 0
            ? (delta < 0 ? count - 1 : 0)
            : (current + delta + count) % count;
        PhraseSuggestionList.ScrollIntoView(PhraseSuggestionList.SelectedItem);
    }

    private void AcceptPhraseSuggestionOrCommit(bool commitWhenUnselected)
    {
        if (PhraseSuggestionList.SelectedItem is string selected)
        {
            ApplyPhraseSuggestion(selected);
            return;
        }
        if (!commitWhenUnselected && PhraseSuggestionList.Items.Count > 0)
        {
            ApplyPhraseSuggestion((string)PhraseSuggestionList.Items[0]);
            return;
        }
        if (commitWhenUnselected)
            CommitPhraseEdit();
    }

    private void ApplyPhraseSuggestion(string suggestion)
    {
        var replacement = TagSuggestionMatcher.Apply(
            _phraseEditor.Text,
            _phraseEditor.CaretIndex,
            suggestion,
            TagSuggestionMatcher.TagSeparators);
        _phraseEditor.Restore(replacement.Text, replacement.CaretIndex, -1);
        RefreshPhraseEditDisplay();
    }

    private void SaveQuickPastes()
    {
        var settings = AppSettings.Load();
        settings.QuickPastes = _quickPastes;
        settings.Save();
    }

    private void PhraseConfirm_Click(object sender, MouseButtonEventArgs e) => CommitPhraseEdit();

    private void PhraseCancel_Click(object sender, MouseButtonEventArgs e)
    {
        ResetPhraseEditState();
    }

    private void PhraseSuggestion_Click(object sender, MouseButtonEventArgs e)
    {
        if (PhraseSuggestionList.SelectedItem is not string selected) return;
        e.Handled = true;
        ApplyPhraseSuggestion(selected);
    }
}
