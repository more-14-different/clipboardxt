using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private uint _globalCopySoundKeyDown;
    private uint _globalPasteSoundKeyDown;
    private long _lastCopyStartedSoundTick;

    private void PlayCopyStartedSound() =>
        NotificationSoundPlayer.Play(_appSettings?.CopyStartedSoundPath);

    private void PlayCopySucceededSound() =>
        NotificationSoundPlayer.Play(_appSettings?.CopySucceededSoundPath);

    private void PlayPasteStartedSound() =>
        NotificationSoundPlayer.Play(_appSettings?.PasteStartedSoundPath);

    private void PlayPasteSucceededSound() =>
        NotificationSoundPlayer.Play(_appSettings?.PasteSucceededSoundPath);

    private void PlayCopyStartedSoundForClipboardUpdate()
    {
        var now = Environment.TickCount64;
        if (_lastCopyStartedSoundTick != 0 && now - _lastCopyStartedSoundTick <= 3_000)
        {
            _lastCopyStartedSoundTick = 0;
            return;
        }
        _lastCopyStartedSoundTick = 0;
        PlayCopyStartedSound();
    }

    private bool HasGlobalClipboardShortcutSounds() =>
        !string.IsNullOrWhiteSpace(_appSettings?.CopyStartedSoundPath)
        || !string.IsNullOrWhiteSpace(_appSettings?.PasteStartedSoundPath)
        || !string.IsNullOrWhiteSpace(_appSettings?.PasteSucceededSoundPath);

    /// <summary>全局复制/粘贴按键只负责提醒；真实复制成功仍以 WM_CLIPBOARDUPDATE 为准。</summary>
    private void HandleGlobalClipboardSoundKeys(Win32.KBDLLHOOKSTRUCT kb, bool isKeyDown, bool isKeyUp)
    {
        if (!HasGlobalClipboardShortcutSounds()) return;
        if ((kb.flags & (Win32.LLKHF_INJECTED | Win32.LLKHF_LOWER_IL_INJECTED)) != 0) return;
        if (_clipboardWrite.IsWriteActive || _pasteExecution.IsPasteInProgress || _isPopupVisible || _activeFileJumpPicker != null) return;

        bool ctrlDown = (Win32.GetAsyncKeyState(0x11) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA2) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA3) & 0x8000) != 0;
        bool shiftDown = (Win32.GetAsyncKeyState(0x10) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA0) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA1) & 0x8000) != 0;
        bool altDown = (Win32.GetAsyncKeyState(0x12) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA4) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA5) & 0x8000) != 0;
        bool winDown = (Win32.GetAsyncKeyState(0x5B) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0x5C) & 0x8000) != 0;

        // 面板热键只负责显隐 UI；即使用户把它设为含 C/V 的组合，也不是复制粘贴动作。
        if (IsOpenPanelHotkey(kb.vkCode, ctrlDown, altDown, shiftDown, winDown))
            return;

        var isCopyChord = !altDown && !winDown
            && ((kb.vkCode == 0x43 && ctrlDown) // Ctrl+C / Ctrl+Shift+C
                || (kb.vkCode == Win32.VK_INSERT && ctrlDown && !shiftDown)); // Ctrl+Insert
        if (isKeyDown && isCopyChord && _globalCopySoundKeyDown == 0)
        {
            _globalCopySoundKeyDown = kb.vkCode;
            _lastCopyStartedSoundTick = Environment.TickCount64;
            Dispatcher.BeginInvoke(PlayCopyStartedSound);
        }
        else if (isKeyUp && _globalCopySoundKeyDown == kb.vkCode)
        {
            _globalCopySoundKeyDown = 0;
        }

        var isPasteKey = kb.vkCode == Win32.VK_V || kb.vkCode == Win32.VK_INSERT;
        if (!isPasteKey) return;
        var isPasteChord = !altDown && !winDown
            && ((kb.vkCode == Win32.VK_V && ctrlDown) // Ctrl+V / Ctrl+Shift+V
                || (kb.vkCode == Win32.VK_INSERT && shiftDown)); // Shift+Insert
        if (isKeyDown
            && _globalPasteSoundKeyDown == 0
            && isPasteChord)
        {
            _globalPasteSoundKeyDown = kb.vkCode;
            Dispatcher.BeginInvoke(PlayPasteStartedSound);
        }
        else if (isKeyUp && _globalPasteSoundKeyDown == kb.vkCode)
        {
            _globalPasteSoundKeyDown = 0;
            Dispatcher.BeginInvoke(PlayPasteSucceededSound);
        }
    }

    private bool IsOpenPanelHotkey(uint key, bool ctrl, bool alt, bool shift, bool win)
    {
        if (_appSettings == null || key != _appSettings.HotkeyKey) return false;
        const uint modifierMask = Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_SHIFT | Win32.MOD_WIN | Win32.MOD_CAPS;
        var actual = (ctrl ? Win32.MOD_CONTROL : 0u)
            | (alt ? Win32.MOD_ALT : 0u)
            | (shift ? Win32.MOD_SHIFT : 0u)
            | (win ? Win32.MOD_WIN : 0u)
            | ((Win32.GetAsyncKeyState(0x14) & 0x8000) != 0 ? Win32.MOD_CAPS : 0u);
        return actual == (_appSettings.HotkeyModifiers & modifierMask);
    }
}
