using ClipboardManager.Models;

namespace ClipboardManager;

public partial class PopupWindow
{
    private Func<bool>? _hasVisibleExplorerQuickFind;
    private Func<string, bool>? _insertTextIntoExplorerQuickFind;
    private Action<bool>? _setExplorerQuickFindClipboardOverlay;
    private Action<bool>? _setExplorerQuickFindTargetFolderOverlay;
    private volatile bool _isExplorerQuickFindSearchPasteRoutingActive;

    private bool HasHigherPrioritySearchPanel =>
        _isPopupOpening
        || _isPopupVisible
        || _hasVisibleExplorerQuickFind?.Invoke() == true;

    internal void ConfigureExplorerQuickFindInterop(
        Func<bool> hasVisibleSession,
        Func<string, bool> insertText,
        Action<bool> setClipboardOverlay,
        Action<bool> setTargetFolderOverlay)
    {
        _hasVisibleExplorerQuickFind = hasVisibleSession;
        _insertTextIntoExplorerQuickFind = insertText;
        _setExplorerQuickFindClipboardOverlay = setClipboardOverlay;
        _setExplorerQuickFindTargetFolderOverlay = setTargetFolderOverlay;
    }

    private void BeginExplorerQuickFindSearchPasteRoutingIfAvailable()
    {
        EndExplorerQuickFindSearchPasteRouting();
        if (_isFileJumpSearchPasteRoutingActive
            || _hasVisibleExplorerQuickFind?.Invoke() != true)
        {
            return;
        }

        _isExplorerQuickFindSearchPasteRoutingActive = true;
        _setExplorerQuickFindClipboardOverlay?.Invoke(true);
    }

    private void EndExplorerQuickFindSearchPasteRouting()
    {
        if (!_isExplorerQuickFindSearchPasteRoutingActive) return;
        _isExplorerQuickFindSearchPasteRoutingActive = false;
        _setExplorerQuickFindClipboardOverlay?.Invoke(false);
    }

    private Task<bool> TryPasteEntryIntoExplorerQuickFindAsync(
        ClipboardEntry item,
        bool hidePopupAfter)
    {
        if (!_isExplorerQuickFindSearchPasteRoutingActive)
            return Task.FromResult(false);

        var inserted = item.Type == EntryType.Text
            && !string.IsNullOrEmpty(item.TextContent)
            && _insertTextIntoExplorerQuickFind?.Invoke(item.TextContent) == true;
        ClipboardDiagnosticsLog.Write(
            $"explorer quick-find search paste direct accepted={inserted} len={item.TextContent?.Length ?? 0}");
        if (hidePopupAfter)
            HidePopup();
        return Task.FromResult(true);
    }
}
