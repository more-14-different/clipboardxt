using System.Runtime.InteropServices;
using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private static IntPtr StaticKeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        var owner = s_popupKeyboardHookOwner;
        var hhk = s_popupKeyboardHookForNext;
        if (owner != null && hhk != IntPtr.Zero)
        {
            try
            {
                return owner.KeyboardHookCallback(nCode, wParam, lParam);
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write($"native keyboard hook exception: {ex}");
            }
        }

        return Win32.CallNextHookEx(hhk, nCode, wParam, lParam);
    }

    private void InstallKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero) return;
        s_popupKeyboardHookOwner = this;
        ClipboardManager.Services.GlobalHookDispatcher.Dispatcher.Invoke(() =>
        {
            _keyboardHook = Win32.SetWindowsHookEx(
                Win32.WH_KEYBOARD_LL, s_popupKeyboardHookThunk, Win32.GetModuleHandle(null), 0);
            s_popupKeyboardHookForNext = _keyboardHook;
            if (_keyboardHook == IntPtr.Zero)
            {
                s_popupKeyboardHookOwner = null;
                ClipboardDiagnosticsLog.Write(
                    $"native keyboard hook install failed win32={Marshal.GetLastWin32Error()}");
            }
        });
    }

    /// <summary>
    /// A visible no-activate panel must be the newest low-level keyboard hook owner.
    /// The background clipboard-sound hook can live for the whole process, while AHK,
    /// Kanata companions, Quick Find, or other launchers may install hooks after it.
    /// Reinstalling at the start of every explicit clipboard session puts this panel
    /// back at the head of the hook chain and also repairs handles silently retired
    /// by Windows after a low-level-hook timeout.
    /// </summary>
    private void ReinstallKeyboardHookForPanelInput()
    {
        UninstallKeyboardHook();
        InstallKeyboardHook();
    }

    private void UninstallKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            var hook = _keyboardHook;
            _keyboardHook = IntPtr.Zero;
            ClipboardManager.Services.GlobalHookDispatcher.Dispatcher.Invoke(
                () => Win32.UnhookWindowsHookEx(hook));
        }

        if (s_popupKeyboardHookOwner == this)
        {
            s_popupKeyboardHookOwner = null;
            s_popupKeyboardHookForNext = IntPtr.Zero;
        }

        _consumedKeyReleases.Clear();
    }
}
