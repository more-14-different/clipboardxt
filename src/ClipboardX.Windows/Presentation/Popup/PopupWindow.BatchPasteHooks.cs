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

public partial class PopupWindow : Window
{
#if CLIPX_CLIPBOARD
    /// <summary>面板显示、FIFO/LIFO 且队列非空、或「队已贴完等下一次粘键切回普通」、或启用了替换系统 Win+V 时需 WH_KEYBOARD_LL。</summary>
    private void SyncBatchPasteKeyboardHook()
    {
        var need = KeyboardHookRequirementPolicy.IsRequired(new KeyboardHookRequirements(
            PopupVisible: _isPopupVisible,
            BatchMode: GetBatchMode(),
            BatchQueueCount: _batchQueue.Count,
            AwaitingAltChordCleanup: _hotkeyChordCleanup.IsPending,
            AwaitingQueueCompletion: _batchPasteCompletion.IsAwaitingNextPasteToSwitchOff,
            HasGlobalClipboardShortcutSounds: HasGlobalClipboardShortcutSounds(),
            ReplacesSystemWinV: _appSettings?.ReplaceSystemWinV ?? false,
            HasPendingPanelInputOwner: _pendingPanelInput.IsActive));
        if (need)
            InstallKeyboardHook();
        else
            UninstallKeyboardHook();
    }
#else
    private void SyncBatchPasteKeyboardHook()
    {
        if (_isPopupVisible || _hotkeyChordCleanup.IsPending || _pendingPanelInput.IsActive)
            InstallKeyboardHook();
        else
            UninstallKeyboardHook();
    }
#endif

    /// <summary>热键 Alt 收尾窗口超时后卸下钩子（若不再需要）。</summary>
    private void TryExpireHotkeyAltChordCleanupDeadline()
    {
        if (!_hotkeyChordCleanup.TryExpire(Environment.TickCount64))
            return;
#if CLIPX_CLIPBOARD
        SyncBatchPasteKeyboardHook();
#else
        SyncBatchPasteKeyboardHook();
#endif
    }
}
