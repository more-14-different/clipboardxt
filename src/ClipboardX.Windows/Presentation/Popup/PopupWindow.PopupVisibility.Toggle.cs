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
    public void TogglePopup()
    {
        var now = Environment.TickCount64;
        if (!_popupToggleDebounce.TryAccept(now, 45))
        {
            if (!_isPopupOpening && !_isPopupVisible)
            {
                _pendingPanelInput.Cancel(PanelInputOwner.Clipboard);
                Interlocked.Exchange(ref _pendingPanelInputForegroundHwnd, 0);
            }
            return;
        }
        if (_isPopupVisible) HidePopup(closingViaClipboardHotkey: true);
        else ShowPopup();
    }

    private void ShowPopup()
    {
        var presentationTrace = new PanelPresentationTrace("clipboard", "hotkey");
        presentationTrace.Mark("window_reused");
        var pendingInputTicket = BeginPendingPanelInput(PanelInputOwner.Clipboard);
        // 全局提示音会让主钩子常驻；此后安装的 AHK/Kanata/Quick Find 钩子会排在它前面。
        // 每次显式打开都重新取得钩子链首位，确保 NOACTIVATE 面板而非原前台窗口收到输入。
        ReinstallKeyboardHookForPanelInput();
        try
        {
            ShowPopupCore(pendingInputTicket, presentationTrace);
        }
        finally
        {
            if (!_isPopupVisible)
            {
                _isPopupOpening = false;
                _pendingPanelInput.Cancel(pendingInputTicket);
                Interlocked.Exchange(ref _pendingPanelInputForegroundHwnd, 0);
            }
            SyncBatchPasteKeyboardHook();
        }
    }

    private void ShowPopupCore(
        PendingPanelInputTicket pendingInputTicket,
        PanelPresentationTrace presentationTrace)
    {
        _isPopupOpening = true;
        _targetWindow = Win32.GetForegroundWindow();
        BeginExternalTextSinkLease();
        BeginFileJumpSearchPasteRoutingIfAvailable();
        BeginExplorerQuickFindSearchPasteRoutingIfAvailable();
        var rememberOperationState = _appSettings?.ShouldRememberClipboardHotkeyPanelOperationState == true;
        var selectedBeforeRefresh = rememberOperationState
            ? ItemsList.SelectedItem as ClipboardEntry
            : null;
        if (!rememberOperationState)
        {
            ResetSearchEditorState();
            _typeFilter = null;
            _quickPhraseOnly = false;
        }
        _selectionCursor.Reset();
        ClearKeyboardPointSelectionCursor();
        UpdateTypeFilterUi();

        if (!FilterResultsMatchCurrentState())
            RefreshFilter();
        if (selectedBeforeRefresh != null)
        {
            var restoredIndex = _displayItems.IndexOf(selectedBeforeRefresh);
            if (restoredIndex >= 0)
            {
                ItemsList.SelectedIndex = restoredIndex;
                _selectionCursor.SetMouseAnchor(_displayItems.Count, restoredIndex);
                ItemsList.ScrollIntoView(ItemsList.SelectedItem);
            }
        }

        Opacity = 0;
        var caretAutomationProbe = StartCaretAutomationProbeIfUseful();

        _positionMutation.SetPresentationLock(true);
        try
        {
            #region agent log
            AgentDbgLog("H23", "ShowPopup", "phase=pre-show",
                new { _targetWindow = _targetWindow.ToInt64(), ActualHeight, MaxHeight });
            #endregion
            // 先用纯 Win32 快路径给隐藏窗口一个初始坐标；UIA 与首次 WPF 布局并行执行。
            PositionPopup(caretAutomationProbe, allowCaretAutomation: false);
            TryApplyPendingPositionAsWpfLeftTop();
            ApplyPendingPositionSetWindowPos();
            TryApplyPendingPositionAsWpfLeftTop();

            presentationTrace.ObserveFirstRendering(this, () =>
            {
                _ = Dispatcher.BeginInvoke(
                    () => OpenInitialContextMenuAfterFirstFrame(presentationTrace),
                    DispatcherPriority.ContextIdle);
            });
            Show();
            presentationTrace.Mark("show_returned");
            UpdateLayout();
            presentationTrace.Mark("layout_ready");

            #region agent log
            AgentDbgLog("H23", "ShowPopup", "phase=post-show",
                new { ActualHeight });
            #endregion
            PositionPopup(caretAutomationProbe);

            _isPopupVisible = true;
            _isPopupOpening = false;

            var pendingInput = _pendingPanelInput.Complete(pendingInputTicket);
            Interlocked.Exchange(ref _pendingPanelInputForegroundHwnd, 0);
            if (pendingInput.Accepted && pendingInput.Text.Length > 0)
                InsertPastedSearchText(pendingInput.Text);

            ApplyPendingPositionSetWindowPos();
            TryApplyPendingPositionAsWpfLeftTop();
            ReassertPopupTopmostZOrder();
            ApplyShellForegroundZOrderFix();
        }
        finally
        {
            _positionMutation.SetPresentationLock(false);
            _isPopupOpening = false;
        }

        // Show()+UpdateLayout 后再做一次定位 + SetWindowPos，确保最终帧停在第二次（caret/UIA 命中）的坐标后才点亮 Opacity，避免「先错位再闪到正确位置」
        Opacity = _popupOpacity;

        if (_displayItems.Count > 0 && ItemsList.SelectedIndex < 0)
            ItemsList.SelectedIndex = 0;

        _hotkeyChordCleanup.SetPending(
            pending: _clipboardPopupHotkey.HasModifier(Win32.MOD_ALT),
            now: Environment.TickCount64,
            timeoutMilliseconds: 750);

#if CLIPX_CLIPBOARD
        SyncBatchPasteKeyboardHook();
#else
        SyncBatchPasteKeyboardHook();
#endif
        InstallMouseHook();

        // Shell 会在后续帧继续改 Z 序：延迟重申相对置顶（尽力而为）。
        Dispatcher.BeginInvoke(ReassertPopupTopmostZOrder, DispatcherPriority.Loaded);
        Dispatcher.BeginInvoke(() =>
        {
            ReassertPopupTopmostZOrder();
            ApplyShellForegroundZOrderFix();
        }, DispatcherPriority.ContextIdle);

        if (IsShellForegroundWindow(Win32.GetForegroundWindow()))
            ShellForegroundMayOccludePopup?.Invoke();

        _popupPinned = false;
        UpdatePinHeaderUi();
    }

    private void OpenInitialContextMenuAfterFirstFrame(PanelPresentationTrace presentationTrace)
    {
        if (!_isPopupVisible)
            return;

        // Keep construction and measurement of the action tree out of the main
        // window's first composition pass.  The menu still follows the focused
        // row from the next frame onward and does not take keyboard ownership.
        OpenContextMenuForFocusedItem();
        presentationTrace.MarkActionReady($"items={ContextMenuController.Count}");
    }

    private void HidePopup(bool closingViaClipboardHotkey = false)
    {
        if (_isResizing) return;
        _pendingPanelInput.Cancel(PanelInputOwner.Clipboard);
        CancelPendingSearchRefresh();
        EndFileJumpSearchPasteRouting();
        EndExplorerQuickFindSearchPasteRouting();
        _menuAltGesture.ReleaseSwallowedAlt();
        _passthroughModifierLatch = 0;
        _popupPinned = false;
        UpdatePinHeaderUi();
        _isPopupVisible = false;
        _positionMutation.SetPresentationLock(false);
        UninstallMouseHook();
        CloseEntryPreviewBubble();
        CloseContextMenuPopup();
        BatchMenuPopup.IsOpen = false;
        CloseBatchMenuNavUi();
#if CLIPX_CLIPBOARD
        if (GetBatchMode() == BatchPasteQueueMode.Off)
        {
            _batchQueue.Clear();
            if (_batchQueueProviderSession != null)
            {
                _ = _batchQueueProviderSession.DisposeAsync();
                _batchQueueProviderSession = null;
            }
            UpdateBatchOrderProperties();
        }
#else
        _batchQueue.Clear();
        UpdateBatchOrderProperties();
#endif
        _selectionCursor.Reset();
        ShortcutHelpPopup.IsOpen = false;
        PhraseEditPopup.IsOpen = false;
        _phraseEditEntries = [];
        _phraseMutationKind = TagMutationKind.Set;
        EndPhraseMouseSelection();
        _phraseEditor.Reset();
        TextEntryEditPopup.IsOpen = false;
        _entryTextEditTarget = null;
        _textEditRestoreForegroundHwnd = IntPtr.Zero;
        RestoreNoActivateAfterEntryTextEditIfLifted();
        ClearPendingDelete();
        if (closingViaClipboardHotkey && _clipboardPopupHotkey.HasModifier(Win32.MOD_ALT))
        {
            _hotkeyChordCleanup.Arm(Environment.TickCount64, timeoutMilliseconds: 750);
            _menuAltGesture.Reset();
        }
        else
        {
            _hotkeyChordCleanup.Clear();
        }
#if CLIPX_CLIPBOARD
        SyncBatchPasteKeyboardHook();
#else
        SyncBatchPasteKeyboardHook();
#endif
        SavePopupSize();
        Hide();
        EndExternalTextSinkLease();
    }
}
