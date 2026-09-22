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
    public void Cleanup()
    {
        _floatingPopupBoundary.Clear();
        _fileJumpCandidateCollection.Stop();
        _explorerNavigationHints.Dispose();
        _explorerPathPollCoordinator.Dispose();
#if CLIPX_FILEJUMP
        UninstallFileJumpPersistFolderHook();
        DisarmFileJumpClickToNavigate();
        _fileJumpFolderResolveQueue.Stop();
        _fileJumpAutoInteraction.ClearFirstJumpDone();
        _fileJumpAutoOpenDelay.Cancel();
        _fileJumpPickerOpen.Stop();
#endif
        _pendingPanelInput.Clear();
        _pendingFileJumpInputTicket = null;
        UninstallKeyboardHook();
        UninstallMouseHook();
#if CLIPX_FILEJUMP
        UninstallForegroundWatcher();
#endif
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerCopyToId);
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerMoveToId);
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerQuickFavoriteId);
#if CLIPX_FILEJUMP
        Win32.UnregisterHotKey(_hwnd, HotkeyExplorerQuickFindId);
        _explorerQuickFindHotkeyRegistered = false;
#endif
#if CLIPX_CLIPBOARD
        Win32.UnregisterHotKey(_hwnd, HotkeyId);
#endif
#if CLIPX_FILEJUMP
        Win32.UnregisterHotKey(_hwnd, HotkeyJumpLastFolderId);
#endif
#if CLIPX_CLIPBOARD
        Win32.RemoveClipboardFormatListener(_hwnd);
#endif
    }
}
