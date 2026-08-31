using System.Windows;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private const int PendingPanelInputTimeoutMs = 20_000;

    private PendingPanelInputTicket BeginPendingPanelInput(PendingPanelInputTarget target)
    {
        var ticket = _pendingPanelInput.BeginOrContinue(
            target,
            Environment.TickCount64,
            PendingPanelInputTimeoutMs);
        SchedulePendingPanelInputExpiry();
        SyncBatchPasteKeyboardHook();
        return ticket;
    }

    private void BeginPendingClipboardInputFromKeyboardHook()
    {
        // Win+V 已在本低级钩子内，因此这里只需同步发布 owner；UI 线程进入
        // ShowPopup 时会续租并确认钩子需求，不能在钩子回调内重装钩子。
        _pendingPanelInput.BeginOrContinue(
            PendingPanelInputTarget.Clipboard,
            Environment.TickCount64,
            PendingPanelInputTimeoutMs);
        Dispatcher.BeginInvoke(SchedulePendingPanelInputExpiry);
    }

    private void SchedulePendingPanelInputExpiry()
    {
        _ = ExpirePendingPanelInputAfterLeaseAsync();
    }

    private async Task ExpirePendingPanelInputAfterLeaseAsync()
    {
        await Task.Delay(PendingPanelInputTimeoutMs + 50).ConfigureAwait(false);
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        try
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (_pendingPanelInput.TryExpire(Environment.TickCount64))
                    _pendingFileJumpInputTicket = null;
                if (!_pendingPanelInput.IsActive)
                    SyncBatchPasteKeyboardHook();
            });
        }
        catch (TaskCanceledException) when (Dispatcher.HasShutdownStarted) { }
        catch (InvalidOperationException) when (Dispatcher.HasShutdownStarted) { }
    }

    private void BeginPendingFileJumpInput()
    {
        if (_activeFileJumpPicker != null) return;
        _pendingFileJumpInputTicket = BeginPendingPanelInput(PendingPanelInputTarget.FileJump);
    }

    private void CompletePendingFileJumpInput(FileDialogJumpPickerWindow picker)
    {
        if (_pendingFileJumpInputTicket is not { } ticket) return;
        _pendingFileJumpInputTicket = null;
        var completion = _pendingPanelInput.Complete(ticket);
        if (completion.Accepted && completion.Text.Length > 0)
            picker.InsertPastedSearchText(completion.Text);
        SyncBatchPasteKeyboardHook();
    }

    private void CancelPendingFileJumpInput()
    {
        if (_pendingFileJumpInputTicket is { } ticket)
            _pendingPanelInput.Cancel(ticket);
        else
            _pendingPanelInput.Cancel(PendingPanelInputTarget.FileJump);
        _pendingFileJumpInputTicket = null;
        SyncBatchPasteKeyboardHook();
    }

    private void CancelPendingFileJumpInputIfIdle()
    {
        // 已经存在正式 picker 时，它自己的钩子就是唯一 owner；新一轮热键若走
        // “直接跳转/关闭现有 picker”分支，不能让刚创建的 pending owner 压住它。
        if (_activeFileJumpPicker != null)
        {
            CancelPendingFileJumpInput();
            return;
        }

        if (_isFileJumpRequestPending || _fileJumpPickerOpen.IsPending)
        {
            return;
        }

        CancelPendingFileJumpInput();
    }

    private bool TryHandlePendingPanelInput(
        Win32.KBDLLHOOKSTRUCT kb,
        bool isKeyDown,
        out IntPtr result)
    {
        result = IntPtr.Zero;
        if (!isKeyDown || !_pendingPanelInput.IsActive)
            return false;
        if (KeyPassthroughHelper.IsModifierVk(kb.vkCode))
            return false;

        var ctrl = IsPhysicalCtrlDown();
        var alt = AltPhysicallyDown();
        var win = (Win32.GetAsyncKeyState(Win32.VK_LWIN) & 0x8000) != 0
            || (Win32.GetAsyncKeyState(Win32.VK_RWIN) & 0x8000) != 0;
        if (ctrl || alt || win)
            return false;

        if (!_pendingPanelInput.TryCapture(
                VkToChar(kb.vkCode, kb.scanCode),
                Environment.TickCount64))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_pendingPanelInput.IsActive) return;
                _pendingFileJumpInputTicket = null;
                SyncBatchPasteKeyboardHook();
            });
            return false;
        }

        result = (IntPtr)1;
        return true;
    }
}
