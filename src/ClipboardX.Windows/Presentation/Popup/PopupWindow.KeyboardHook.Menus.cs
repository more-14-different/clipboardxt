using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow
{
    private bool TryHandleMenuAltKeyUp(
        int nCode,
        IntPtr wParam,
        IntPtr lParam,
        Win32.KBDLLHOOKSTRUCT kb,
        bool isKeyUp,
        out IntPtr result)
    {
        if (!isKeyUp || !IsMenuAltVk(kb.vkCode))
        {
            result = IntPtr.Zero;
            return false;
        }

        _menuAltGesture.ReleaseSwallowedAlt();
        if (_isPhraseEditPopupOpen)
        {
            result = ForwardKeyboardEvent(nCode, wParam, lParam);
            return true;
        }

        if (_hotkeyChordCleanup.IsPending && !_menuAltGesture.IsAwaitingOpenRelease)
        {
            _hotkeyChordCleanup.Clear();
            _menuAltGesture.CancelOpenGesture();
            InjectHotkeyAltKeyUpCleanup(kb);
            result = (IntPtr)1;
            return true;
        }

        if (_isBatchMenuPopupOpen)
        {
            if (_menuAltGesture.CompleteCloseGesture())
                Dispatcher.BeginInvoke(() => { BatchMenuPopup.IsOpen = false; CloseBatchMenuNavUi(); });
            result = (IntPtr)1;
            return true;
        }

        if (_isContextMenuNavigationActive)
        {
            if (_menuAltGesture.CompleteCloseGesture())
                Dispatcher.BeginInvoke(DeactivateContextMenuNavigation);
            result = (IntPtr)1;
            return true;
        }

        if (_menuAltGesture.CompleteOpenGesture())
            Dispatcher.BeginInvoke(TryOpenBatchOrContextMenuFromKeyboard);
        // 吞掉 Alt 松开，避免宿主在未收到 Down 时仍收到 Up，或双次触发菜单栏
        result = (IntPtr)1;
        return true;
    }

    private bool TryHandleBatchMenuPopupKey(Win32.KBDLLHOOKSTRUCT kb, out IntPtr result)
    {
        if (!_isBatchMenuPopupOpen)
        {
            result = IntPtr.Zero;
            return false;
        }

        if (IsMenuAltVk(kb.vkCode))
        {
            _menuAltGesture.ArmCloseGesture();
            result = (IntPtr)1;
            return true;
        }

        if (TryDispatchRegisteredAppHotkeyChordFromHook(kb.vkCode))
        {
            result = (IntPtr)1;
            return true;
        }

        bool altPhyB = ((Win32.GetAsyncKeyState(0x12) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA4) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA5) & 0x8000) != 0);
        if (altPhyB)
            _menuAltGesture.MarkCloseGestureCombination();

        switch (kb.vkCode)
        {
            case Win32.VK_UP:
                Dispatcher.BeginInvoke(() => MoveBatchMenuHighlight(-1));
                result = (IntPtr)1;
                return true;
            case Win32.VK_DOWN:
                Dispatcher.BeginInvoke(() => MoveBatchMenuHighlight(1));
                result = (IntPtr)1;
                return true;
            case Win32.VK_RETURN:
                Dispatcher.BeginInvoke(ActivateBatchMenuHighlight);
                result = (IntPtr)1;
                return true;
            case Win32.VK_ESCAPE:
                Dispatcher.BeginInvoke(() => { BatchMenuPopup.IsOpen = false; CloseBatchMenuNavUi(); });
                result = (IntPtr)1;
                return true;
            default:
                result = (IntPtr)1;
                return true;
        }
    }

    private bool TryHandleContextMenuPopupKey(Win32.KBDLLHOOKSTRUCT kb, out IntPtr result)
    {
        if (!_isContextMenuNavigationActive)
        {
            result = IntPtr.Zero;
            return false;
        }

        if (IsMenuAltVk(kb.vkCode))
        {
            _menuAltGesture.ArmCloseGesture();
            result = (IntPtr)1;
            return true;
        }

        // Keep Ctrl Down visible to the system. The low-level hook runs before
        // GetAsyncKeyState is updated; swallowing Ctrl here makes a later U/O/H/J/K/L look
        // unmodified. Returning false routes Ctrl to the main handler, which
        // forwards modifier keys, while the chord key remains owned by the menu.
        if (KeyPassthroughHelper.IsControlModifierVk(kb.vkCode))
        {
            result = IntPtr.Zero;
            return false;
        }

        bool ctrlPhy = ((Win32.GetAsyncKeyState(0x11) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA2) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA3) & 0x8000) != 0);
        bool altPhy = ((Win32.GetAsyncKeyState(0x12) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA4) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA5) & 0x8000) != 0);
        bool shiftPhy = ((Win32.GetAsyncKeyState(0x10) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA0) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA1) & 0x8000) != 0);

        // Navigation keys belong to an active menu even if a user-configurable
        // application/item hotkey happens to use the same chord.
        if (FloatingActionMenuController.IsMenuNavigationChord(
                kb.vkCode, ctrlPhy, altPhy, shiftPhy)
            && ContextMenuController.TryHandleMenuKey(
                kb.vkCode, ctrlPhy, altPhy, shiftPhy, out result))
        {
            return true;
        }

        if (TryDispatchRegisteredAppHotkeyChordFromHook(kb.vkCode))
        {
            result = (IntPtr)1;
            return true;
        }

        // 无修饰 Enter 始终确认当前高亮菜单项；否则默认“粘贴 = Enter”会让菜单无法键盘导航。
        if (!(kb.vkCode == Win32.VK_RETURN && HotkeyChordMatches(0))
            && TryDispatchClipboardItemActionHotkey(kb.vkCode))
        {
            result = (IntPtr)1;
            return true;
        }

        if (altPhy)
            _menuAltGesture.MarkCloseGestureCombination();

        if (ContextMenuController.TryHandleMenuKey(kb.vkCode, ctrlPhy, altPhy, shiftPhy, out result))
            return true;

        result = (IntPtr)1;
        return true;
    }
}
