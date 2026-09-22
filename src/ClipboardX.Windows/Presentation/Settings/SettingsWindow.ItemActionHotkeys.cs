using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipboardManager;

public partial class SettingsWindow : Window
{
    private void InitializeItemActionHotkeys(AppSettings settings)
    {
        Add("ClipboardPaste", settings.ClipboardPasteHotkeyModifiers, settings.ClipboardPasteHotkeyKey, ClipboardPasteHotkeyText);
        Add("ClipboardPasteAsFile", settings.ClipboardPasteAsFileHotkeyModifiers, settings.ClipboardPasteAsFileHotkeyKey, ClipboardPasteAsFileHotkeyText);
        Add("ClipboardExportTo", settings.ClipboardExportToHotkeyModifiers, settings.ClipboardExportToHotkeyKey, ClipboardExportToHotkeyText);
        Add("ClipboardPasteJson", settings.ClipboardPasteJsonHotkeyModifiers, settings.ClipboardPasteJsonHotkeyKey, ClipboardPasteJsonHotkeyText);
        Add("ClipboardEditText", settings.ClipboardEditTextHotkeyModifiers, settings.ClipboardEditTextHotkeyKey, ClipboardEditTextHotkeyText);
        Add("ClipboardShortcutPhrase", settings.ClipboardShortcutPhraseHotkeyModifiers, settings.ClipboardShortcutPhraseHotkeyKey, ClipboardShortcutPhraseHotkeyText);
        Add("ClipboardDelete", settings.ClipboardDeleteHotkeyModifiers, settings.ClipboardDeleteHotkeyKey, ClipboardDeleteHotkeyText);
        Add("FileJumpFavorite", settings.FileJumpFavoriteHotkeyModifiers, settings.FileJumpFavoriteHotkeyKey, FileJumpFavoriteHotkeyText);
        Add("FileJumpEditPhrase", settings.FileJumpEditPhraseHotkeyModifiers, settings.FileJumpEditPhraseHotkeyKey, FileJumpEditPhraseHotkeyText);
        Add("FileJumpRemoveRecent", settings.FileJumpRemoveRecentHotkeyModifiers, settings.FileJumpRemoveRecentHotkeyKey, FileJumpRemoveRecentHotkeyText);
        Add("ExplorerCopyTo", settings.ExplorerCopyToHotkeyModifiers, settings.ExplorerCopyToHotkeyKey, ExplorerCopyToHotkeyText);
        Add("ExplorerMoveTo", settings.ExplorerMoveToHotkeyModifiers, settings.ExplorerMoveToHotkeyKey, ExplorerMoveToHotkeyText);
        Add("ExplorerQuickFavorite", settings.ExplorerQuickFavoriteHotkeyModifiers, settings.ExplorerQuickFavoriteHotkeyKey, ExplorerQuickFavoriteHotkeyText);

        void Add(string name, uint modifiers, uint key, TextBlock display)
        {
            _pendingItemActionHotkeys[name] = (modifiers, key);
            display.Text = AppSettings.FormatHotkey(modifiers, key);
        }
    }

    private void ItemActionHotkeyBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Border { Tag: string name } box || box.Child is not TextBlock display) return;
        _recordingItemActionHotkey = name;
        display.Text = "按下快捷键…";
        display.Foreground = (System.Windows.Media.Brush)FindResource("AccentBg");
        box.Focus();
    }

    private void ItemActionHotkeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Border { Tag: string name } box || box.Child is not TextBlock display) return;
        if (_recordingItemActionHotkey != name) return;
        e.Handled = true;
        if (!HotkeyRecordingController.TryRecord(
                e.Key,
                e.SystemKey,
                GetHotkeyModifiersForRecording(),
                out var result,
                allowNoModifiers: !IsExplorerGlobalHotkey(name)))
            return;

        _pendingItemActionHotkeys[name] = (result.Modifiers, result.Key);
        _recordingItemActionHotkey = null;
        display.Text = AppSettings.FormatHotkey(result.Modifiers, result.Key);
        display.Foreground = (System.Windows.Media.Brush)FindResource("PrimaryText");
    }

    private void ItemActionHotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not Border { Tag: string name } box || box.Child is not TextBlock display) return;
        if (_recordingItemActionHotkey != name) return;
        _recordingItemActionHotkey = null;
        var binding = _pendingItemActionHotkeys[name];
        display.Text = AppSettings.FormatHotkey(binding.Modifiers, binding.Key);
        display.Foreground = (System.Windows.Media.Brush)FindResource("PrimaryText");
    }

    private string? FindItemActionHotkeyConflict()
    {
#if CLIPX_CLIPBOARD
        var clipboard = new List<(string Label, uint Modifiers, uint Key)>
        {
            Item("粘贴", "ClipboardPaste"),
            Item("图片/文本/文件作为文件粘贴", "ClipboardPasteAsFile"),
            Item("导出到", "ClipboardExportTo"),
            Item("粘贴为 JSON 文件", "ClipboardPasteJson"),
            Item("编辑文本", "ClipboardEditText"),
            Item("设为/修改快捷短语", "ClipboardShortcutPhrase"),
            ("收藏/取消收藏", _pendingStarToggleModifiers, _pendingStarToggleKey),
            Item("删除", "ClipboardDelete")
        };
        var clipboardConflict = Find(clipboard, "剪贴板");
        if (clipboardConflict != null) return clipboardConflict;
#endif
#if CLIPX_FILEJUMP
        var fileJump = new List<(string Label, uint Modifiers, uint Key)>
        {
            Item("加入/移除收藏", "FileJumpFavorite"),
            Item("修改关键词", "FileJumpEditPhrase"),
            Item("移除常用路径", "FileJumpRemoveRecent")
        };
        var fileJumpConflict = Find(fileJump, "文件跳转");
        if (fileJumpConflict != null) return fileJumpConflict;
#endif

        var explorer = new List<(string Label, uint Modifiers, uint Key)>
        {
            Item("复制到", "ExplorerCopyTo"),
            Item("移动到", "ExplorerMoveTo"),
            Item("批量快捷收藏", "ExplorerQuickFavorite")
        };
        var explorerConflict = Find(explorer, "Explorer 文件操作");
        if (explorerConflict != null) return explorerConflict;

        var globalHotkeys = new List<(string Label, uint Modifiers, uint Key)>();
#if CLIPX_CLIPBOARD
        globalHotkeys.Add(("呼出剪贴板", _pendingModifiers, _pendingKey));
        globalHotkeys.Add(("批量模式切换", _pendingBatchModeCycleModifiers, _pendingBatchModeCycleKey));
#endif
#if CLIPX_FILEJUMP
        globalHotkeys.Add(("文件对话框跳转", _pendingFileJumpModifiers, _pendingFileJumpKey));
        globalHotkeys.Add(("当前文件夹筛选", _pendingExplorerQuickFindHotkeyModifiers, _pendingExplorerQuickFindHotkeyKey));
#endif
        foreach (var action in explorer)
        foreach (var global in globalHotkeys)
            if (Same(action, global))
                return $"Explorer 文件操作“{action.Label}”不能与全局快捷键“{global.Label}”相同。";

#if CLIPX_CLIPBOARD
        foreach (var action in explorer)
        foreach (var panelAction in clipboard)
            if (Same(action, panelAction))
                return $"Explorer 文件操作“{action.Label}”不能与剪贴板条目动作“{panelAction.Label}”相同。";
#endif
        return null;

        (string Label, uint Modifiers, uint Key) Item(string label, string name)
        {
            var binding = _pendingItemActionHotkeys[name];
            return (label, binding.Modifiers, binding.Key);
        }

        static string? Find(List<(string Label, uint Modifiers, uint Key)> actions, string panel)
        {
            for (var i = 0; i < actions.Count; i++)
            for (var j = i + 1; j < actions.Count; j++)
                if (actions[i].Modifiers == actions[j].Modifiers && actions[i].Key == actions[j].Key)
                    return $"{panel}条目动作“{actions[i].Label}”与“{actions[j].Label}”不能使用相同快捷键。";
            return null;
        }

        static bool Same(
            (string Label, uint Modifiers, uint Key) left,
            (string Label, uint Modifiers, uint Key) right) =>
            left.Modifiers == right.Modifiers && left.Key == right.Key;
    }

    private static bool IsExplorerGlobalHotkey(string name) =>
        name is "ExplorerCopyTo" or "ExplorerMoveTo" or "ExplorerQuickFavorite";

    private void ApplyItemActionHotkeys(AppSettings settings)
    {
        var v = _pendingItemActionHotkeys;
        (settings.ClipboardPasteHotkeyModifiers, settings.ClipboardPasteHotkeyKey) = v["ClipboardPaste"];
        (settings.ClipboardPasteAsFileHotkeyModifiers, settings.ClipboardPasteAsFileHotkeyKey) = v["ClipboardPasteAsFile"];
        (settings.ClipboardExportToHotkeyModifiers, settings.ClipboardExportToHotkeyKey) = v["ClipboardExportTo"];
        (settings.ClipboardPasteJsonHotkeyModifiers, settings.ClipboardPasteJsonHotkeyKey) = v["ClipboardPasteJson"];
        (settings.ClipboardEditTextHotkeyModifiers, settings.ClipboardEditTextHotkeyKey) = v["ClipboardEditText"];
        (settings.ClipboardShortcutPhraseHotkeyModifiers, settings.ClipboardShortcutPhraseHotkeyKey) = v["ClipboardShortcutPhrase"];
        (settings.ClipboardDeleteHotkeyModifiers, settings.ClipboardDeleteHotkeyKey) = v["ClipboardDelete"];
        (settings.FileJumpFavoriteHotkeyModifiers, settings.FileJumpFavoriteHotkeyKey) = v["FileJumpFavorite"];
        (settings.FileJumpEditPhraseHotkeyModifiers, settings.FileJumpEditPhraseHotkeyKey) = v["FileJumpEditPhrase"];
        (settings.FileJumpRemoveRecentHotkeyModifiers, settings.FileJumpRemoveRecentHotkeyKey) = v["FileJumpRemoveRecent"];
        (settings.ExplorerCopyToHotkeyModifiers, settings.ExplorerCopyToHotkeyKey) = v["ExplorerCopyTo"];
        (settings.ExplorerMoveToHotkeyModifiers, settings.ExplorerMoveToHotkeyKey) = v["ExplorerMoveTo"];
        (settings.ExplorerQuickFavoriteHotkeyModifiers, settings.ExplorerQuickFavoriteHotkeyKey) = v["ExplorerQuickFavorite"];
    }
}
