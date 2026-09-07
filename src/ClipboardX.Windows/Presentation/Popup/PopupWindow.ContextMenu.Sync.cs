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
    private void SyncContextMenuForEntry(ClipboardEntry entry, bool selectEntry = true)
    {
        _contextEntry = entry;
        if (selectEntry && !ItemsList.SelectedItems.Contains(entry))
        {
            ItemsList.SelectedItems.Clear();
            ItemsList.SelectedItems.Add(entry);
        }
        var selectedEntries = ItemsList.SelectedItems.Cast<ClipboardEntry>()
            .Where(selected => _displayItems.Contains(selected))
            .OrderBy(selected => _displayItems.IndexOf(selected))
            .ToList();
        if (selectedEntries.Count == 0)
            selectedEntries.Add(entry);
        var policy = ClipboardContextMenuPolicy.Evaluate(selectedEntries, GetBatchMode());

        var pasteHotkey = _appSettings?.ClipboardPasteHotkeyDisplayName;
        var pasteAsFileHotkey = _appSettings?.ClipboardPasteAsFileHotkeyDisplayName;
        var exportToHotkey = _appSettings?.ClipboardExportToHotkeyDisplayName;
        var pasteJsonHotkey = _appSettings?.ClipboardPasteJsonHotkeyDisplayName;
        var editTextHotkey = _appSettings?.ClipboardEditTextHotkeyDisplayName;
        var shortcutHotkey = _appSettings?.ClipboardShortcutPhraseHotkeyDisplayName;
        var starHotkey = _appSettings?.StarToggleHotkeyDisplayName;
        var deleteHotkey = _appSettings != null ? _appSettings.ClipboardDeleteHotkeyDisplayName + " ×2" : "Del ×2";

        var starText = entry.IsStarred ? "取消收藏" : "收藏";
        var shortcutText = !string.IsNullOrWhiteSpace(entry.ShortcutPhrase) ? "修改快捷短语" : "设为快捷短语";
        var isJson = entry.Type == EntryType.Text && IsWellFormedJson(entry.TextContent);

        var isBatch = selectedEntries.Count > 1;
        var batchCount = selectedEntries.Count;

        var pasteText = UiLanguage.FormatBatch("粘贴", batchCount);
        var linePasteText = UiLanguage.FormatBatch("↵ 逐项换行粘贴", batchCount);
        var softLinePasteText = UiLanguage.FormatBatch("↲ 逐项软换行粘贴", batchCount);
        var openUrlsText = UiLanguage.FormatBatch("打开所选网址", batchCount);
        var pasteAsFileText = UiLanguage.FormatBatch("作为文件粘贴（资源管理器）", batchCount);
        var exportToText = UiLanguage.FormatBatch("导出到…", batchCount);
        var starLabel = UiLanguage.FormatBatch(starText, batchCount);
        var deleteText = UiLanguage.FormatBatch("删除", batchCount);

        ContextMenuView.SetItems([
            // Group 0: 基础粘贴
            new("paste", pasteText, pasteHotkey, CommandIconKind.Paste, group: 0, ActivateCtxPaste, isBatch: isBatch),
            new("line_paste", linePasteText, "Alt+Enter", null, group: 0, ActivateCtxLinePaste, isVisible: policy.ShowLinePaste, isBatch: isBatch),
            new("soft_line_paste", softLinePasteText, "Shift+Enter", null, group: 0, ActivateCtxSoftLinePaste, isVisible: policy.ShowSoftLinePaste, isBatch: isBatch),
            new("open_urls", openUrlsText, "Alt+Shift+Enter", CommandIconKind.OpenUrl, group: 0, ActivateCtxOpenUrls, isVisible: policy.ShowOpenUrls, isBatch: isBatch),

            // Group 1: 文件与流转导出
            new("paste_as_file", pasteAsFileText, pasteAsFileHotkey, CommandIconKind.Folder, group: 1, ActivateCtxPasteAsFile, isVisible: policy.ShowPasteAsFile, isBatch: isBatch),
            new("export_to", exportToText, exportToHotkey, CommandIconKind.Folder, group: 1, ActivateCtxExportTo, isVisible: policy.ShowPasteAsFile, isBatch: isBatch),
            new("paste_json_file", "粘贴为 JSON 文件（资源管理器）", pasteJsonHotkey, CommandIconKind.Json, group: 1, ActivateCtxPasteJsonFile, isVisible: isJson),

            // Group 2: 条目编辑与短语收藏
            new("edit_text", "编辑文本", editTextHotkey, CommandIconKind.Edit, group: 2, ActivateCtxEditText, isVisible: entry.Type == EntryType.Text && !isBatch),
            new("shortcut", shortcutText, shortcutHotkey, CommandIconKind.QuickPhrase, group: 2, ActivateCtxShortcut, isVisible: !isBatch),
            new("star", starLabel, starHotkey, CommandIconKind.Favorite, group: 2, ActivateCtxStar, isVisible: !entry.IsQuickPaste, isBatch: isBatch),

            // Group 3: 危险删除操作
            new("delete", deleteText, deleteHotkey, CommandIconKind.Delete, group: 3, ActivateCtxDelete, isDestructive: true, isBatch: isBatch)
        ]);
    }
}
