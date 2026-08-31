using System.Runtime.InteropServices;
using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        var msg = wParam.ToInt32();
        var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
        var isKeyDown = msg is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
        var isKeyUp = msg is Win32.WM_KEYUP or Win32.WM_SYSKEYUP;
        var isInjected = (kb.flags & (Win32.LLKHF_INJECTED | Win32.LLKHF_LOWER_IL_INJECTED)) != 0;
        var forwardCountBeforeHandling = _keyboardHookForwardCount;

        // 私有载波是 ClipboardX 与外部 launcher/AHK 的协议边界。
        // 必须早于 consumed-release 判断，确保 Down/Up 始终成对透传。
        if (ExternalLauncherHotkeyHelper.IsTriggerKey(kb.vkCode))
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        if (isKeyDown
            && kb.vkCode == Win32.VK_C
            && (Win32.GetAsyncKeyState(Win32.VK_CONTROL) & 0x8000) != 0
            && !_isPopupVisible
            && (kb.flags & Win32.LLKHF_INJECTED) == 0)
        {
            _sourceTracker.NoteCopyShortcut();
        }

        // 排除列表中的应用：直接放行，不做任何拦截
        if (IsForegroundAppExcluded(_appSettings))
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        if (TryHandleGlobalKeyboardHookBeforePopup(nCode, wParam, lParam, kb, isKeyDown, isKeyUp, out var result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        // NOACTIVATE 面板消费 KeyDown 后也必须消费配对的 KeyUp；否则下层 Explorer、
        // 编辑器等仍会收到一个孤立的松键事件，部分应用会据此移动选择或执行快捷键。
        // 全局声音/队列状态先观察 KeyUp，再在它进入下一个钩子前截止。
        if (isKeyUp && !isInjected && _consumedKeyReleases.TryConsumeKeyUp(kb.vkCode))
            return (IntPtr)1;

        if (TryHandlePendingPanelInput(kb, isKeyDown, out result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        if (!_isPopupVisible)
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        if (Volatile.Read(ref _externalLauncherOverlayTarget)
            == (int)ClipboardXExternalTextTarget.Clipboard + 1)
        {
            return ForwardKeyboardEvent(nCode, wParam, lParam);
        }

        if (isKeyDown && _appSettings != null)
        {
            var panelTrigger = ClipboardXPanelHotkeyMatcher.Match(
                _appSettings,
                kb.vkCode,
                (Win32.GetAsyncKeyState(Win32.VK_CONTROL) & 0x8000) != 0,
                (Win32.GetAsyncKeyState(Win32.VK_MENU) & 0x8000) != 0,
                (Win32.GetAsyncKeyState(Win32.VK_SHIFT) & 0x8000) != 0,
                (Win32.GetAsyncKeyState(Win32.VK_LWIN) & 0x8000) != 0
                    || (Win32.GetAsyncKeyState(Win32.VK_RWIN) & 0x8000) != 0);
            if (panelTrigger == ClipboardXPanelHotkeyKind.ExplorerQuickFind)
                return ForwardKeyboardEvent(nCode, wParam, lParam);
            if (panelTrigger is ClipboardXPanelHotkeyKind.FileJump
                or ClipboardXPanelHotkeyKind.ExplorerCopyTo
                or ClipboardXPanelHotkeyKind.ExplorerMoveTo)
            {
                return SuppressPhysicalKeyDown(kb.vkCode);
            }
        }

        UpdatePassthroughModifierLatch(kb.vkCode, isKeyDown, isKeyUp);

        if (_activeFileJumpPicker != null && !_isFileJumpSearchPasteRoutingActive)
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        if (TryHandleTextEntryEditPopupKey(nCode, wParam, lParam, kb, isKeyDown, out result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        if (TryHandleMenuAltKeyUp(nCode, wParam, lParam, kb, isKeyUp, out result))
            return result;

        if (!isKeyDown)
            return ForwardKeyboardEvent(nCode, wParam, lParam);

        if (TryHandlePhraseEditPopupKey(nCode, wParam, lParam, kb, out result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        if (TryHandleBatchMenuPopupKey(kb, out result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        if (TryHandleContextMenuPopupKey(kb, out result))
            return TrackConsumedKeyDown(kb, isKeyDown, forwardCountBeforeHandling, result);

        return TrackConsumedKeyDown(
            kb,
            isKeyDown,
            forwardCountBeforeHandling,
            HandleMainPopupKeyDown(nCode, wParam, lParam, kb));
    }

    private IntPtr TrackConsumedKeyDown(
        Win32.KBDLLHOOKSTRUCT kb,
        bool isKeyDown,
        long forwardCountBeforeHandling,
        IntPtr result)
    {
        if (isKeyDown
            && result == (IntPtr)1
            && _keyboardHookForwardCount == forwardCountBeforeHandling
            && (kb.flags & (Win32.LLKHF_INJECTED | Win32.LLKHF_LOWER_IL_INJECTED)) == 0
            && !KeyPassthroughHelper.IsModifierVk(kb.vkCode))
        {
            _consumedKeyReleases.NoteKeyDown(kb.vkCode);
        }

        return result;
    }

    private IntPtr ForwardKeyboardEvent(int nCode, IntPtr wParam, IntPtr lParam)
    {
        _keyboardHookForwardCount++;
        return Win32.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private IntPtr SuppressPhysicalKeyDown(uint virtualKey)
    {
        if (!KeyPassthroughHelper.IsModifierVk(virtualKey))
            _consumedKeyReleases.NoteKeyDown(virtualKey);
        return (IntPtr)1;
    }

    private void UpdatePassthroughModifierLatch(uint vk, bool isKeyDown, bool isKeyUp)
    {
        var bit = KeyPassthroughHelper.VkToModifierLatchBit(vk);
        if (bit == 0) return;
        if (isKeyDown && (_appSettings?.KeyPassthroughEnabled ?? false))
            _passthroughModifierLatch |= bit;
        else if (isKeyUp)
        {
            _passthroughModifierLatch &= ~bit;
            if (KeyPassthroughHelper.IsModifierFamilyPhysicallyDown(bit))
                _passthroughModifierLatch |= bit;
        }
    }
}
