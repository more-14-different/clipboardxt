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
        CtxStarText.Text = entry.IsStarred ? "取消收藏" : "收藏";
        CtxStarBorder.Visibility = entry.IsQuickPaste ? Visibility.Collapsed : Visibility.Visible;
        CtxShortcutText.Text = !string.IsNullOrWhiteSpace(entry.ShortcutPhrase) ? "修改快捷短语" : "设为快捷短语";
        CtxLinePasteBorder.Visibility = policy.ShowLinePaste
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxSoftLinePasteBorder.Visibility = policy.ShowSoftLinePaste
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxOpenUrlsBorder.Visibility = policy.ShowOpenUrls
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxPasteAsFileBorder.Visibility = policy.ShowPasteAsFile
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxExportToBorder.Visibility = policy.ShowPasteAsFile
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxPasteJsonFileBorder.Visibility = entry.Type == EntryType.Text && IsWellFormedJson(entry.TextContent)
            ? Visibility.Visible
            : Visibility.Collapsed;
        CtxEditTextBorder.Visibility = entry.Type == EntryType.Text
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_appSettings != null)
        {
            CtxPasteHotkeyText.Text = _appSettings.ClipboardPasteHotkeyDisplayName;
            CtxPasteAsFileHotkeyText.Text = _appSettings.ClipboardPasteAsFileHotkeyDisplayName;
            CtxExportToHotkeyText.Text = _appSettings.ClipboardExportToHotkeyDisplayName;
            CtxPasteJsonHotkeyText.Text = _appSettings.ClipboardPasteJsonHotkeyDisplayName;
            CtxEditTextHotkeyText.Text = _appSettings.ClipboardEditTextHotkeyDisplayName;
            CtxShortcutHotkeyText.Text = _appSettings.ClipboardShortcutPhraseHotkeyDisplayName;
            CtxStarHotkeyText.Text = _appSettings.StarToggleHotkeyDisplayName;
            CtxDeleteHotkeyText.Text = _appSettings.ClipboardDeleteHotkeyDisplayName + " ×2";
        }

        var group1Visible = CtxPasteBorder.Visibility == Visibility.Visible
            || CtxLinePasteBorder.Visibility == Visibility.Visible
            || CtxSoftLinePasteBorder.Visibility == Visibility.Visible
            || CtxOpenUrlsBorder.Visibility == Visibility.Visible;
        var group2Visible = CtxPasteAsFileBorder.Visibility == Visibility.Visible
            || CtxExportToBorder.Visibility == Visibility.Visible
            || CtxPasteJsonFileBorder.Visibility == Visibility.Visible;
        var group3Visible = CtxEditTextBorder.Visibility == Visibility.Visible
            || CtxShortcutBorder.Visibility == Visibility.Visible
            || CtxStarBorder.Visibility == Visibility.Visible;
        var group4Visible = CtxDeleteBorder.Visibility == Visibility.Visible;

        CtxPasteFileSep.Visibility = (group1Visible && group2Visible) ? Visibility.Visible : Visibility.Collapsed;
        CtxFileEditSep.Visibility = (group3Visible && (group1Visible || group2Visible)) ? Visibility.Visible : Visibility.Collapsed;
        CtxEditDeleteSep.Visibility = (group4Visible && (group1Visible || group2Visible || group3Visible)) ? Visibility.Visible : Visibility.Collapsed;
    }
}
