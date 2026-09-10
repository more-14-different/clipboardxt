using System.Text;
using System.Windows;
using System.Windows.Threading;
using ClipboardManager.Models;
using ClipboardManager.Services;
using KeyCommand = ClipboardManager.FileJumpPickerKeyCommandResolver.Command;
using KeyCommandKind = ClipboardManager.FileJumpPickerKeyCommandResolver.CommandKind;
using KeyCommandContext = ClipboardManager.FileJumpPickerKeyCommandResolver.Context;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private KeyCommand ResolveKeyCommand(uint vk, uint scan)
    {
        var modifiers = FileJumpPickerHotkeyMatcher.Capture();
        var removeRecentHotkeyMatch = FileJumpPickerHotkeyMatcher.MatchesConfigured(
                _settings.FileJumpRemoveRecentHotkeyModifiers,
                _settings.FileJumpRemoveRecentHotkeyKey,
                vk,
                modifiers)
            && !(_hasSearchText && _settings.FileJumpRemoveRecentHotkeyModifiers == 0);

        var command = FileJumpPickerKeyCommandResolver.Resolve(new KeyCommandContext(
            vk,
            modifiers.Control,
            modifiers.Alt,
            modifiers.Shift,
            FileJumpPickerHotkeyMatcher.MatchesPanelModifier(
                _settings.PanelModifierKey,
                modifiers),
            FileJumpPickerHotkeyMatcher.MatchesConfigured(
                _settings.FileJumpFavoriteHotkeyModifiers,
                _settings.FileJumpFavoriteHotkeyKey,
                vk,
                modifiers),
            FileJumpPickerHotkeyMatcher.MatchesConfigured(
                _settings.FileJumpEditPhraseHotkeyModifiers,
                _settings.FileJumpEditPhraseHotkeyKey,
                vk,
                modifiers),
            removeRecentHotkeyMatch,
            _hasSearchText));

        return command.IsHandled
            ? command
            : FileJumpPickerKeyCommandResolver.ResolveCharacter(VkToChar(vk, scan));
    }

    private void ApplyKeyCommand(KeyCommand command)
    {
        switch (command.Kind)
        {
            case KeyCommandKind.ToggleFavorite:
                ToggleFavoriteForCurrentSelection();
                break;
            case KeyCommandKind.EditPhrase:
                EditPhraseForCurrentSelection();
                break;
            case KeyCommandKind.RemoveRecent:
                RemoveRecentForCurrentSelection();
                break;
            case KeyCommandKind.PasteClipboardIntoSearch:
                _ = PasteSystemClipboardIntoSearchAsync();
                break;
            case KeyCommandKind.CopySearchSelection:
                _ = CopySearchSelectionAsync();
                break;
            case KeyCommandKind.CutSearchSelection:
                _ = CutSearchSelectionAsync();
                break;
            case KeyCommandKind.JumpQuickIndex:
                JumpByQuickIndex(command.Value);
                break;
            case KeyCommandKind.ToggleFavoritesFilter:
                ToggleFavoritesFilter(command.Value);
                break;
            case KeyCommandKind.SelectFilter:
                SelectFileJumpFilter(command.Value);
                break;
            case KeyCommandKind.ScrollPage:
                if (command.FlushSearch)
                    FlushPendingSearchRefresh();
                ScrollPage(command.Value);
                break;
            case KeyCommandKind.MoveBoundary:
                HandleSearchOrListBoundary(
                    moveToEnd: command.Value != 0,
                    extendSelection: command.Shift);
                break;
            case KeyCommandKind.SelectAllSearchText:
                SelectAllSearchText();
                break;
            case KeyCommandKind.RedoSearchEdit:
                RedoSearchEdit();
                break;
            case KeyCommandKind.UndoSearchEdit:
                UndoSearchEdit();
                break;
            case KeyCommandKind.MoveSearchCaret:
                if (command.Value < 0)
                    MoveSearchCaretLeft(command.Ctrl, command.Shift);
                else
                    MoveSearchCaretRight(command.Ctrl, command.Shift);
                break;
            case KeyCommandKind.DeleteSearch:
                if (command.Value < 0)
                    DeleteSearchBackward(command.Ctrl);
                else
                    DeleteSearchForward(command.Ctrl);
                break;
            case KeyCommandKind.MoveSelection:
                FlushPendingSearchRefresh();
                MoveSelection(command.Value, command.Shift);
                break;
            case KeyCommandKind.CommitSelection:
                FlushPendingSearchRefresh();
                if (GetFocusedRow() is { } row)
                    CommitSelection(row.Path, command.PasteText && !IsTargetFolderMode);
                break;
            case KeyCommandKind.TogglePreview:
                ToggleJumpPreviewBubble();
                break;
            case KeyCommandKind.Escape:
                if (FileJumpShortcutHelpPopup.IsOpen)
                    FileJumpShortcutHelpPopup.IsOpen = false;
                else if (JumpPreviewPopup.IsOpen)
                    CloseJumpPreviewBubble();
                else if (_searchText.Length > 0)
                    ClearSearchText();
                else
                {
                    _restoreOwnerFocusOnClose = true;
                    Close();
                }
                break;
            case KeyCommandKind.InsertCharacter:
                InsertSearchChar(command.Character);
                break;
            case KeyCommandKind.OpenHelix:
                ExecuteOpenHelix();
                break;
            case KeyCommandKind.OpenZed:
                ExecuteOpenZed();
                break;
            case KeyCommandKind.OpenRio:
                ExecuteOpenRio();
                break;
            case KeyCommandKind.OpenRioAdmin:
                ExecuteOpenRioAdmin();
                break;
            case KeyCommandKind.OpenCodexResume:
                ExecuteOpenCodexResume();
                break;
            case KeyCommandKind.OpenCodexResumeAdmin:
                ExecuteOpenCodexResumeAdmin();
                break;
            case KeyCommandKind.OpenAgy:
                ExecuteOpenAgy();
                break;
            case KeyCommandKind.OpenAgyAdmin:
                ExecuteOpenAgyAdmin();
                break;
            case KeyCommandKind.RevealInExplorer:
                ExecuteRevealInExplorer();
                break;
            case KeyCommandKind.TransferFullPath:
                if (!IsTargetFolderMode)
                    ExecuteTransferPathFormat(PanelPathTextFormat.FullPath);
                break;
            case KeyCommandKind.TransferQuotedPath:
                if (IsTargetFolderMode)
                {
                    FlushPendingSearchRefresh();
                    if (GetFocusedRow() is { } targetRow)
                        CommitSelection(targetRow.Path);
                }
                else
                {
                    ExecuteTransferPathFormat(PanelPathTextFormat.QuotedFullPath);
                }
                break;
            case KeyCommandKind.CopySelectedItemsToClipboard:
                _ = CopySelectedItemsToClipboardAsync();
                break;
        }
    }

    private void ScheduleSearchRefresh()
    {
        _searchRefreshTimer?.Stop();
        _searchRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(30)
        };
        _searchRefreshTimer.Tick += (_, _) =>
        {
            _searchRefreshTimer?.Stop();
            _searchRefreshTimer = null;
            if (!IsLoaded) return;
            RefreshFilter();
        };
        _searchRefreshTimer.Start();
    }

    private void FlushPendingSearchRefresh()
    {
        if (_searchRefreshTimer == null) return;
        _searchRefreshTimer.Stop();
        _searchRefreshTimer = null;
        RefreshFilter();
    }

    private static char? VkToChar(uint vkCode, uint scanCode)
    {
        var keyState = new byte[256];
        if ((Win32.GetAsyncKeyState(0x10) & 0x8000) != 0) { keyState[0x10] = 0x80; keyState[0xA0] = 0x80; }
        if ((Win32.GetKeyState(0x14) & 0x0001) != 0) keyState[0x14] = 0x01;

        var sb = new StringBuilder(4);
        int result = Win32.ToUnicode(vkCode, scanCode, keyState, sb, sb.Capacity, 0);
        if (result < 0) Win32.ToUnicode(vkCode, scanCode, keyState, sb, sb.Capacity, 0);
        if (result == 1 && !char.IsControl(sb[0])) return sb[0];
        return null;
    }

    private void HandleSearchOrListBoundary(bool moveToEnd, bool extendSelection)
    {
        if (_searchText.Length > 0)
        {
            MoveSearchCaret(moveToEnd ? _searchText.Length : 0, extendSelection);
            return;
        }

        FlushPendingSearchRefresh();
        MoveSelectionToBoundary(moveToEnd, extendSelection);
    }
}

