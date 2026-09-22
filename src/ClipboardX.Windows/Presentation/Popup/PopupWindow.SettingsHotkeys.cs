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
#if CLIPX_CLIPBOARD
    public bool UpdateHotkey(uint modifiers, uint key)
    {
        Win32.UnregisterHotKey(_hwnd, HotkeyId);
        if (!Win32.RegisterHotKey(_hwnd, HotkeyId, modifiers | Win32.MOD_NOREPEAT, key))
        {
            Win32.RegisterHotKey(
                _hwnd,
                HotkeyId,
                _clipboardPopupHotkey.Modifiers | Win32.MOD_NOREPEAT,
                _clipboardPopupHotkey.Key);
            return false;
        }
        _clipboardPopupHotkey = new HotkeyBinding(modifiers, key);
        return true;
    }
#else
    public bool UpdateHotkey(uint modifiers, uint key) => true;
#endif

    public bool UpdateFileJumpHotkey(uint modifiers, uint key)
    {
        Win32.UnregisterHotKey(_hwnd, HotkeyJumpLastFolderId);
        if (!Win32.RegisterHotKey(_hwnd, HotkeyJumpLastFolderId, modifiers | Win32.MOD_NOREPEAT, key))
        {
            Win32.RegisterHotKey(_hwnd, HotkeyJumpLastFolderId,
                _fileJumpHotkey.Modifiers | Win32.MOD_NOREPEAT,
                _fileJumpHotkey.Key);
            return false;
        }
        _fileJumpHotkey = new HotkeyBinding(modifiers, key);
        return true;
    }

    public bool UpdateExplorerQuickFindHotkey(uint modifiers, uint key, bool enabled)
    {
        var oldHotkey = _explorerQuickFindHotkey;
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerQuickFindId);
        _explorerQuickFindHotkeyRegistered = false;
        _explorerQuickFindHotkey = new HotkeyBinding(modifiers, key);
        if (!enabled)
            return true;

        if (!Win32.RegisterHotKey(
                _hwnd,
                HotkeyExplorerQuickFindId,
                modifiers | Win32.MOD_NOREPEAT,
                key))
        {
            _explorerQuickFindHotkey = oldHotkey;
            _explorerQuickFindHotkeyRegistered = Win32.RegisterHotKey(
                _hwnd,
                HotkeyExplorerQuickFindId,
                oldHotkey.Modifiers | Win32.MOD_NOREPEAT,
                oldHotkey.Key);
            return false;
        }
        _explorerQuickFindHotkeyRegistered = true;
        return true;
    }

    private readonly record struct ExplorerTransferHotkeyRegistrationResult(
        bool CopyRegistered,
        bool MoveRegistered,
        bool QuickFavoriteRegistered)
    {
        internal bool AllRegistered => CopyRegistered && MoveRegistered && QuickFavoriteRegistered;
    }

    private ExplorerTransferHotkeyRegistrationResult RegisterExplorerTransferHotkeys()
    {
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerCopyToId);
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerMoveToId);
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerQuickFavoriteId);
        var copyOk = Win32.RegisterHotKey(
            _hwnd,
            HotkeyExplorerCopyToId,
            _explorerCopyToHotkey.Modifiers | Win32.MOD_NOREPEAT,
            _explorerCopyToHotkey.Key);
        var moveOk = Win32.RegisterHotKey(
            _hwnd,
            HotkeyExplorerMoveToId,
            _explorerMoveToHotkey.Modifiers | Win32.MOD_NOREPEAT,
            _explorerMoveToHotkey.Key);
        var quickFavoriteOk = Win32.RegisterHotKey(
            _hwnd,
            HotkeyExplorerQuickFavoriteId,
            _explorerQuickFavoriteHotkey.Modifiers | Win32.MOD_NOREPEAT,
            _explorerQuickFavoriteHotkey.Key);
        return new ExplorerTransferHotkeyRegistrationResult(copyOk, moveOk, quickFavoriteOk);
    }

    private ExplorerTransferHotkeyRegistrationResult UpdateExplorerTransferHotkeys(
        uint copyModifiers,
        uint copyKey,
        uint moveModifiers,
        uint moveKey,
        uint quickFavoriteModifiers,
        uint quickFavoriteKey)
    {
        var oldCopyHotkey = _explorerCopyToHotkey;
        var oldMoveHotkey = _explorerMoveToHotkey;
        var oldQuickFavoriteHotkey = _explorerQuickFavoriteHotkey;
        _explorerCopyToHotkey = new HotkeyBinding(copyModifiers, copyKey);
        _explorerMoveToHotkey = new HotkeyBinding(moveModifiers, moveKey);
        _explorerQuickFavoriteHotkey = new HotkeyBinding(quickFavoriteModifiers, quickFavoriteKey);
        var attempted = RegisterExplorerTransferHotkeys();
        if (attempted.AllRegistered) return attempted;

        _explorerCopyToHotkey = oldCopyHotkey;
        _explorerMoveToHotkey = oldMoveHotkey;
        _explorerQuickFavoriteHotkey = oldQuickFavoriteHotkey;
        RegisterExplorerTransferHotkeys();
        return attempted;
    }
}
