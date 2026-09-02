using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _isPopupVisible)
        {
            var msg = wParam.ToInt32();
            var info = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);

            if (_isDragging)
            {
                if (msg == Win32.WM_LBUTTONUP)
                {
                    // 松手时刷新节流期间累积的最后一帧位置
                    if (_dragPosition.TryTakePending(out var pendingDragPosition))
                    {
                        _positionMutation.SetInternalMove(true);
                        try
                        {
                            Win32.SetWindowPos(_hwnd, IntPtr.Zero,
                                pendingDragPosition.X, pendingDragPosition.Y, 0, 0,
                                Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE
                                | Win32.SWP_NOSENDCHANGING);
                        }
                        finally { _positionMutation.SetInternalMove(false); }
                        Win32.GetWindowRect(_hwnd, out var rcPending);
                        _dragPosition.SetAuthoritative(new PopupPhysicalPosition(rcPending.Left, rcPending.Top));
                    }

                    // 壳/DWM 可能在钩子最后一帧 WM_MOUSEMOVE 与松手之间改写 HWND；此处立即对齐权威位置，减少与 BeginInvoke(Sync) 的竞态。
                    var authoritativePosition = _dragPosition.AuthoritativePosition;
                    if (Win32.GetWindowRect(_hwnd, out var rcUp))
                    {
                        int dl = Math.Abs(rcUp.Left - authoritativePosition.X);
                        int dt = Math.Abs(rcUp.Top - authoritativePosition.Y);
                        if (_dragPosition.HasDrifted(new PopupPhysicalPosition(rcUp.Left, rcUp.Top), tolerancePixels: 8))
                        {
                            #region agent log
                            AgentDbgLog("H15", "MouseHook WM_LBUTTONUP", "immediate drift vs hook auth; restoring",
                                new { rcUp.Left, rcUp.Top, authLeft = authoritativePosition.X, authTop = authoritativePosition.Y, dl, dt });
                            #endregion
                            _positionMutation.SetInternalMove(true);
                            try
                            {
                                Win32.SetWindowPos(_hwnd, IntPtr.Zero, authoritativePosition.X, authoritativePosition.Y, 0, 0,
                                    Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOSENDCHANGING);
                            }
                            finally
                            {
                                _positionMutation.SetInternalMove(false);
                            }
                            _dragPosition.ClearPostDragAuthoritative();
                        }
                        else
                        {
                            _dragPosition.RememberPostDragAuthoritative();
                        }
                    }
                    else
                    {
                        _dragPosition.RememberPostDragAuthoritative();
                    }

                    _isDragging = false;
                    #region agent log
                    _agentDbgDragMoveLogCount = 0;
                    #endregion
                    // 拖动结束再同步 WPF Left/Top；拖动过程中若每帧 TransformFromDevice，跨屏时与 HWND 实际所在监视器 DPI 不一致会导致错位。
                    Dispatcher.BeginInvoke(DispatcherPriority.Input,
                        new Action(() => SyncWindowPhysicalPositionToWpf("mouseHookLButtonUp")));
                }
                else if (msg == Win32.WM_MOUSEMOVE)
                {
                    // 必须用 GetCursorPos 与 Header_DragStart 一致：运行时日志显示 MSLLHOOKSTRUCT.pt 与 GetCursorPos
                    // 在混合 DPI 下可差 2 倍（如 pt.X=3221 而 GetCursorPos=6442），用 pt 算 dx 会把窗口 SetWindowPos 到错误屏区。
                    if (!Win32.GetCursorPos(out var curPt))
                        return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    var dx = curPt.X - _dragLastPt.X;
                    var dy = curPt.Y - _dragLastPt.Y;
                    if (dx != 0 || dy != 0)
                    {
                        if (Win32.GetWindowRect(_hwnd, out var rc))
                        {
                            var nx = rc.Left + dx;
                            var ny = rc.Top + dy;

                            // 节流：限制 SetWindowPos 频率到 ~120fps（8ms 间隔），减少 DWM/Shell 争用
                            var nowTick = Environment.TickCount64;
                            if (!_dragPosition.TryScheduleMove(
                                new PopupPhysicalPosition(nx, ny),
                                nowTick,
                                minimumIntervalMilliseconds: 8,
                                out var dragPositionToApply))
                            {
                                _dragLastPt = curPt;
                                return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                            }

                            _positionMutation.SetInternalMove(true);
                            try
                            {
                                Win32.SetWindowPos(_hwnd, IntPtr.Zero,
                                    dragPositionToApply.X, dragPositionToApply.Y, 0, 0,
                                    Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE
                                    | Win32.SWP_NOSENDCHANGING);
                            }
                            finally
                            {
                                _positionMutation.SetInternalMove(false);
                            }

                            Win32.GetWindowRect(_hwnd, out var rcAfter);
                            _dragPosition.SetAuthoritative(new PopupPhysicalPosition(rcAfter.Left, rcAfter.Top));

                            // 拖动中不同步 WPF Left/Top：日志显示每帧 Sync 与 SetWindowPos 竞争，且 desk→TryApply 曾把物理像素当 DIP，导致 HWND 跳到 2× 位置（如 486→972）。
                            #region agent log
                            if (_agentDbgH21MismatchLogCount < 50 &&
                                (Math.Abs(rcAfter.Left - nx) > 16 || Math.Abs(rcAfter.Top - ny) > 16))
                            {
                                _agentDbgH21MismatchLogCount++;
                                AgentDbgLog("H21", "MouseHook WM_MOUSEMOVE", "SetWindowPos vs GetWindowRect mismatch (shell/DWM?)",
                                    new
                                    {
                                        nx,
                                        ny,
                                        actualLeft = rcAfter.Left,
                                        actualTop = rcAfter.Top,
                                        dlx = rcAfter.Left - nx,
                                        dty = rcAfter.Top - ny
                                    });
                            }
                            #endregion
                            #region agent log
                            if (_agentDbgDragMoveLogCount < 500)
                            {
                                _agentDbgDragMoveLogCount++;
                                AgentDbgLog("H3", "MouseHookCallback WM_MOUSEMOVE", "after SetWindowPos+Sync",
                                    new
                                    {
                                        nx,
                                        ny,
                                        rcAfter.Left,
                                        rcAfter.Top,
                                        cursorX = curPt.X,
                                        cursorY = curPt.Y,
                                        hookPtX = info.pt.X,
                                        hookPtY = info.pt.Y
                                    });
                            }
                            #endregion
                            #region agent log
                            if (_agentDbgH20LogCount < 40 && _agentDbgCachedPrimarySeamX != int.MinValue)
                            {
                                int sx = _agentDbgCachedPrimarySeamX;
                                if (rcAfter.Left < sx && rcAfter.Right > sx)
                                {
                                    int ww = rcAfter.Right - rcAfter.Left;
                                    if (ww > 0)
                                    {
                                        double frac = (sx - rcAfter.Left) / (double)ww;
                                        AgentDbgLog("H20", "MouseHook WM_MOUSEMOVE", "straddle primary vertical seam",
                                            new { sx, rcAfter.Left, rcAfter.Right, fracFromWindowLeft = frac });
                                        _agentDbgH20LogCount++;
                                    }
                                }
                            }
                            #endregion
                            // 低级鼠标钩运行在 GlobalHookDispatcher 线程；不可在此读取 WPF Left/Top。
                            // HWND 的物理位置诊断保留在上面的 H3/H20，WPF 对照须在 UI Dispatcher 中完成。
                        }

                        _dragLastPt = curPt;
                    }
                }

                return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
            }

            if (msg is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN)
            {
                if (_hideOnSameAppClick)
                {
                    var clickHwnd = Win32.WindowFromPoint(info.pt);
                    var rootHwnd = clickHwnd != IntPtr.Zero ? Win32.GetAncestor(clickHwnd, Win32.GA_ROOT) : IntPtr.Zero;
                    if (rootHwnd == _hwnd || _floatingPopupBoundary.ContainsRoot(rootHwnd))
                    {
                        _clickReceivedByPopup = true;
                    }
                    else
                    {
                        _clickReceivedByPopup = false;
                        Dispatcher.BeginInvoke(
                            System.Windows.Threading.DispatcherPriority.Background, () =>
                            {
                                if (_isPopupVisible && !_popupPinned && !_clickReceivedByPopup
                                    && !_isContextPopupOpen && !_isPhraseEditPopupOpen && !_isTextEntryEditPopupOpen)
                                    HidePopup();
                            });
                    }
                }
            }
        }
        return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }
}
