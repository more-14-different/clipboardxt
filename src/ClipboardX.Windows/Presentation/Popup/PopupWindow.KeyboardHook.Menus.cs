using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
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

        bool altPhy = ((Win32.GetAsyncKeyState(0x12) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA4) & 0x8000) != 0)
            || ((Win32.GetAsyncKeyState(0xA5) & 0x8000) != 0);
        if (altPhy)
            _menuAltGesture.MarkCloseGestureCombination();

        switch (kb.vkCode)
        {
            case Win32.VK_UP:
                Dispatcher.BeginInvoke(() => MoveContextMenuHighlight(-1));
                result = (IntPtr)1;
                return true;
            case Win32.VK_DOWN:
                Dispatcher.BeginInvoke(() => MoveContextMenuHighlight(1));
                result = (IntPtr)1;
                return true;
            case Win32.VK_RETURN:
                Dispatcher.BeginInvoke(ActivateContextMenuHighlight);
                result = (IntPtr)1;
                return true;
            case Win32.VK_ESCAPE:
                Dispatcher.BeginInvoke(DeactivateContextMenuNavigation);
                result = (IntPtr)1;
                return true;
            default:
                result = (IntPtr)1;
                return true;
        }
    }
}
