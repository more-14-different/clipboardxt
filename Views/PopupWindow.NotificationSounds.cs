using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private bool _globalCopySoundKeyDown;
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
        if (_lastCopyStartedSoundTick != 0 && now - _lastCopyStartedSoundTick <= 10_000)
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
        if (_isSettingClipboard || _pasteInProgress || _isPopupVisible || _activeFileJumpPicker != null) return;

        bool ctrlDown = (Win32.GetAsyncKeyState(0x11) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA2) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA3) & 0x8000) != 0;
        bool shiftDown = (Win32.GetAsyncKeyState(0x10) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA0) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(0xA1) & 0x8000) != 0;

        if (kb.vkCode == 0x43) // C
        {
            if (isKeyDown && ctrlDown && !_globalCopySoundKeyDown)
            {
                _globalCopySoundKeyDown = true;
                _lastCopyStartedSoundTick = Environment.TickCount64;
                Dispatcher.BeginInvoke(PlayCopyStartedSound);
            }
            else if (isKeyUp)
            {
                _globalCopySoundKeyDown = false;
            }
        }

        var isPasteKey = kb.vkCode == Win32.VK_V || kb.vkCode == Win32.VK_INSERT;
        if (!isPasteKey) return;
        if (isKeyDown
            && _globalPasteSoundKeyDown == 0
            && ((kb.vkCode == Win32.VK_V && ctrlDown) || (kb.vkCode == Win32.VK_INSERT && shiftDown)))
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
}
