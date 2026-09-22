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
    private void ApplyPopupPanelLayout(AppSettings settings)
    {
        AppSettings.NormalizePopupPanelSettings(settings);
        _pageSize = settings.PopupPageItems;
        _panelPageScrollUpHotkey = new HotkeyBinding(
            settings.PanelPageScrollUpModifiers,
            settings.PanelPageScrollUpKey);
        _panelPageScrollDownHotkey = new HotkeyBinding(
            settings.PanelPageScrollDownModifiers,
            settings.PanelPageScrollDownKey);
        _starToggleHotkey = new HotkeyBinding(
            settings.StarToggleHotkeyModifiers,
            settings.StarToggleHotkeyKey);
        Width = settings.PopupPanelWidth;
        MaxHeight = settings.PopupPanelMaxHeight;
        if (settings.PopupPanelHeight > 0)
        {
            _userHasResized = true;
            SizeToContent = SizeToContent.Manual;
            Height = settings.PopupPanelHeight;
        }
    }

    public void ApplySettings(AppSettings settings)
    {
        var searchColdArchivesChanged = _searchColdArchives != settings.SearchColdArchives;
        var clearOperationState = !settings.ShouldRememberClipboardHotkeyPanelOperationState;
        _appSettings = settings;
        _maxItems = settings.MaxItems;
        _searchColdArchives = settings.SearchColdArchives;
        _popupPosition = settings.PopupPosition;
        _popupOpacity = settings.PopupOpacity;
        _hideOnSameAppClick = settings.HideOnSameAppClick;
        _panelModifierKey = settings.PanelModifierKey;
        ClipboardEntry.PinyinFilterMode = PinyinFilterModes.Normalize(settings.PinyinFilterMode);
        ClipboardHistoryStore.PinyinFilterMode = ClipboardEntry.PinyinFilterMode;
        ClipboardEntry.PreviewMaxLines = settings.PreviewMaxLines;
        EnsurePinyinSearchIndexVersion(settings);
        Opacity = _popupOpacity;
        _quickPastes = settings.QuickPastes;
        ApplyPopupPanelLayout(settings);
        TrimItems();
        UpdateBatchHeaderUi();

        if (!settings.KeyPassthroughEnabled)
            _passthroughModifierLatch = 0;

#if CLIPX_CLIPBOARD
        if (settings.ImageOcrEnabled && _imageOcrQueue != null)
            _imageOcrQueue.EnqueueBackfill(_allItems, settings, OnImageOcrEntryUpdated);
#endif

        if (!settings.FileJumpAutoOnFirstClick)
        {
            _fileJumpAutoInteraction.ClearFirstJumpDone();
            DisarmFileJumpClickToNavigate();
        }

#if CLIPX_CLIPBOARD
        var requestedClipboardPopupHotkey = new HotkeyBinding(settings.HotkeyModifiers, settings.HotkeyKey);
        if (requestedClipboardPopupHotkey != _clipboardPopupHotkey)
        {
            if (!UpdateHotkey(settings.HotkeyModifiers, settings.HotkeyKey))
            {
                LocalizedMessageBox.Show(
                    $"热键 {settings.HotkeyDisplayName} 注册失败，已恢复原快捷键",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                settings.HotkeyModifiers = _clipboardPopupHotkey.Modifiers;
                settings.HotkeyKey = _clipboardPopupHotkey.Key;
            }
        }
#endif

        var requestedFileJumpHotkey = new HotkeyBinding(
            settings.FileJumpHotkeyModifiers,
            settings.FileJumpHotkeyKey);
        if (requestedFileJumpHotkey != _fileJumpHotkey)
        {
            if (!UpdateFileJumpHotkey(settings.FileJumpHotkeyModifiers, settings.FileJumpHotkeyKey))
            {
                LocalizedMessageBox.Show(
                    $"文件对话框跳转快捷键 {settings.FileJumpHotkeyDisplayName} 注册失败，已恢复原快捷键",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                settings.FileJumpHotkeyModifiers = _fileJumpHotkey.Modifiers;
                settings.FileJumpHotkeyKey = _fileJumpHotkey.Key;
            }
        }


#if CLIPX_FILEJUMP
        var requestedExplorerQuickFindHotkey = new HotkeyBinding(
            settings.ExplorerQuickFindHotkeyModifiers,
            settings.ExplorerQuickFindHotkeyKey);
        if (requestedExplorerQuickFindHotkey != _explorerQuickFindHotkey
            || settings.ExplorerEverythingQuickFindEnabled != _explorerQuickFindHotkeyRegistered)
        {
            if (!UpdateExplorerQuickFindHotkey(
                    settings.ExplorerQuickFindHotkeyModifiers,
                    settings.ExplorerQuickFindHotkeyKey,
                    settings.ExplorerEverythingQuickFindEnabled))
            {
                LocalizedMessageBox.Show(
                    $"当前文件夹筛选快捷键 {settings.ExplorerQuickFindHotkeyDisplayName} 注册失败，已恢复原快捷键",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                settings.ExplorerQuickFindHotkeyModifiers = _explorerQuickFindHotkey.Modifiers;
                settings.ExplorerQuickFindHotkeyKey = _explorerQuickFindHotkey.Key;
            }
        }
#endif

        UpdateFooterHints();

        if (clearOperationState)
        {
            ResetSearchEditorState();
            _typeFilter = null;
            _quickPhraseOnly = false;
            UpdateTypeFilterUi();
            if (_isPopupVisible)
                RefreshFilter();
            else
                UpdateSearchUI();
        }

        var requestedExplorerCopyToHotkey = new HotkeyBinding(
            settings.ExplorerCopyToHotkeyModifiers,
            settings.ExplorerCopyToHotkeyKey);
        var requestedExplorerMoveToHotkey = new HotkeyBinding(
            settings.ExplorerMoveToHotkeyModifiers,
            settings.ExplorerMoveToHotkeyKey);
        var requestedExplorerQuickFavoriteHotkey = new HotkeyBinding(
            settings.ExplorerQuickFavoriteHotkeyModifiers,
            settings.ExplorerQuickFavoriteHotkeyKey);
        if (requestedExplorerCopyToHotkey != _explorerCopyToHotkey
            || requestedExplorerMoveToHotkey != _explorerMoveToHotkey
            || requestedExplorerQuickFavoriteHotkey != _explorerQuickFavoriteHotkey)
        {
            var explorerHotkeys = UpdateExplorerTransferHotkeys(
                    settings.ExplorerCopyToHotkeyModifiers,
                    settings.ExplorerCopyToHotkeyKey,
                    settings.ExplorerMoveToHotkeyModifiers,
                    settings.ExplorerMoveToHotkeyKey,
                    settings.ExplorerQuickFavoriteHotkeyModifiers,
                    settings.ExplorerQuickFavoriteHotkeyKey);
            if (!explorerHotkeys.AllRegistered)
            {
                var failedHotkeys = new List<string>();
                if (!explorerHotkeys.CopyRegistered)
                    failedHotkeys.Add(settings.ExplorerCopyToHotkeyDisplayName);
                if (!explorerHotkeys.MoveRegistered)
                    failedHotkeys.Add(settings.ExplorerMoveToHotkeyDisplayName);
                if (!explorerHotkeys.QuickFavoriteRegistered)
                    failedHotkeys.Add(settings.ExplorerQuickFavoriteHotkeyDisplayName);
                LocalizedMessageBox.Show(
                    $"Explorer 文件操作快捷键注册失败，已恢复原快捷键：{string.Join(" / ", failedHotkeys)}",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                settings.ExplorerCopyToHotkeyModifiers = _explorerCopyToHotkey.Modifiers;
                settings.ExplorerCopyToHotkeyKey = _explorerCopyToHotkey.Key;
                settings.ExplorerMoveToHotkeyModifiers = _explorerMoveToHotkey.Modifiers;
                settings.ExplorerMoveToHotkeyKey = _explorerMoveToHotkey.Key;
                settings.ExplorerQuickFavoriteHotkeyModifiers = _explorerQuickFavoriteHotkey.Modifiers;
                settings.ExplorerQuickFavoriteHotkeyKey = _explorerQuickFavoriteHotkey.Key;
            }
        }

        if (searchColdArchivesChanged && !clearOperationState)
        {
            CancelPendingSearchRefresh();
            if (_isPopupVisible)
                RefreshFilter();
        }

#if CLIPX_CLIPBOARD
        // 更新键盘钩子状态（可能因为 ReplaceSystemWinV 设置变化需要激活/停用钩子）
        SyncBatchPasteKeyboardHook();
#endif
    }
}
