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
        var isJson = entry.Type == EntryType.Text && IsWellFormedJson(entry.TextContent);

        var isBatch = selectedEntries.Count > 1;
        var batchCount = selectedEntries.Count;
        var phraseCount = selectedEntries.Count(selected => !string.IsNullOrWhiteSpace(selected.ShortcutPhrase));

        var pasteText = UiLanguage.FormatBatch("粘贴", batchCount);
        var linePasteText = UiLanguage.FormatBatch("↵ 逐项换行粘贴", batchCount);
        var softLinePasteText = UiLanguage.FormatBatch("↲ 逐项软换行粘贴", batchCount);
        var openUrlsText = UiLanguage.FormatBatch("打开所选网址", batchCount);
        var pasteAsFileText = UiLanguage.FormatBatch("作为文件粘贴（资源管理器）", batchCount);
        var exportToText = UiLanguage.FormatBatch("导出到…", batchCount);
        var starLabel = UiLanguage.FormatBatch(starText, batchCount);
        var deleteText = UiLanguage.FormatBatch("删除", batchCount);

        var menuItems = new List<FloatingActionItem>();

        // Group 0: 基础粘贴
        menuItems.Add(new("paste", pasteText, pasteHotkey, CommandIconKind.Paste, group: 0, ActivateCtxPaste, isBatch: isBatch));

        var linePasteSubItems = new List<FloatingActionItem>();
        if (policy.ShowLinePaste)
            linePasteSubItems.Add(new("line_paste", linePasteText, "Alt+Enter", null, group: 0, ActivateCtxLinePaste, isBatch: isBatch));
        if (policy.ShowSoftLinePaste)
            linePasteSubItems.Add(new("soft_line_paste", softLinePasteText, "Shift+Enter", null, group: 0, ActivateCtxSoftLinePaste, isBatch: isBatch));

        if (linePasteSubItems.Count > 1)
        {
            menuItems.Add(new("line_paste_group", UiLanguage.FormatBatch("逐项粘贴", batchCount), null, CommandIconKind.Paste, group: 0, isBatch: isBatch, subItems: linePasteSubItems));
        }
        else if (linePasteSubItems.Count == 1)
        {
            menuItems.Add(linePasteSubItems[0]);
        }

        if (policy.ShowOpenUrls)
        {
            menuItems.Add(new("open_urls", openUrlsText, "Alt+Shift+Enter", CommandIconKind.OpenUrl, group: 0, ActivateCtxOpenUrls, isBatch: isBatch));
        }

        // Group 1: 文件与流转导出
        var fileExportSubItems = new List<FloatingActionItem>();
        if (policy.ShowPasteAsFile)
        {
            fileExportSubItems.Add(new("paste_as_file", pasteAsFileText, pasteAsFileHotkey, CommandIconKind.File, group: 1, ActivateCtxPasteAsFile, isBatch: isBatch));
            fileExportSubItems.Add(new("export_to", exportToText, exportToHotkey, CommandIconKind.File, group: 1, ActivateCtxExportTo, isBatch: isBatch));
        }
        if (isJson)
        {
            fileExportSubItems.Add(new("paste_json_file", "粘贴为 JSON 文件（资源管理器）", pasteJsonHotkey, CommandIconKind.Json, group: 1, ActivateCtxPasteJsonFile));
        }

        if (fileExportSubItems.Count > 1)
        {
            menuItems.Add(new("file_export_group", UiLanguage.FormatBatch("文件导出", batchCount), null, CommandIconKind.File, group: 1, isBatch: isBatch, subItems: fileExportSubItems));
        }
        else if (fileExportSubItems.Count == 1)
        {
            menuItems.Add(fileExportSubItems[0]);
        }

        // Group 2: 条目编辑与短语收藏
        if (entry.Type == EntryType.Text && !isBatch)
            menuItems.Add(new("edit_text", "编辑文本", editTextHotkey, CommandIconKind.Edit, group: 2, ActivateCtxEditText));
        menuItems.Add(new(
            "shortcut_group",
            UiLanguage.FormatBatch("快捷短语", batchCount),
            null,
            CommandIconKind.QuickPhrase,
            group: 2,
            isBatch: isBatch,
            subItems:
            [
                new("append_shortcut", UiLanguage.FormatBatch("追加短语…", batchCount), null, CommandIconKind.Edit,
                    action: () => ActivateCtxShortcut(TagMutationKind.Append), isBatch: isBatch),
                new("set_shortcut", UiLanguage.FormatBatch("覆盖短语…", batchCount), shortcutHotkey, CommandIconKind.Edit,
                    action: ActivateCtxShortcut, isBatch: isBatch),
                new("remove_shortcut", UiLanguage.FormatBatch("删除指定短语…", batchCount), null, CommandIconKind.Delete,
                    action: () => ActivateCtxShortcut(TagMutationKind.Remove), isEnabled: phraseCount > 0, isBatch: isBatch),
                new("clear_shortcut", UiLanguage.FormatBatch("清空全部短语", batchCount), null, CommandIconKind.Delete,
                    action: ActivateCtxClearShortcutPhrases, isEnabled: phraseCount > 0, isBatch: isBatch)
            ]));
        if (!entry.IsQuickPaste)
            menuItems.Add(new("star", starLabel, starHotkey, CommandIconKind.Favorite, group: 2, ActivateCtxStar, isBatch: isBatch));

        // Group 3: 危险删除操作
        menuItems.Add(new("delete", deleteText, deleteHotkey, CommandIconKind.Delete, group: 3, ActivateCtxDelete, isDestructive: true, isBatch: isBatch));

        ContextMenuView.SetItems(menuItems);
    }
}
