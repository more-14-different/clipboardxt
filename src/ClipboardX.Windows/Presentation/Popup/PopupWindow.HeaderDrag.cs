using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void Settings_Click(object sender, MouseButtonEventArgs e)
    {
        HidePopup();
        SettingsRequested?.Invoke();
    }

    private void Header_DragStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        e.Handled = true;
        _isDragging = true;
        Win32.GetCursorPos(out _dragLastPt);
        Win32.GetWindowRect(_hwnd, out var rc0);
        _dragPosition.Begin(new PopupPhysicalPosition(rc0.Left, rc0.Top));
        #region agent log
        _agentDbgDragMoveLogCount = 0;
        _agentDbgH20LogCount = 0;
        _agentDbgH21MismatchLogCount = 0;
        _agentDbgCachedPrimarySeamX = int.MinValue;
        try
        {
            var hPrim = Win32.MonitorFromPoint(new Win32.POINT { X = 0, Y = 0 }, Win32.MONITOR_DEFAULTTOPRIMARY);
            var miPrim = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (hPrim != IntPtr.Zero && Win32.GetMonitorInfo(hPrim, ref miPrim))
                _agentDbgCachedPrimarySeamX = miPrim.rcMonitor.Right;
        }
        catch { /* 调试 */ }
        AgentDbgLog("H4", "Header_DragStart", "drag begin",
            new
            {
                _hwnd = _hwnd.ToInt64(),
                rc0.Left,
                rc0.Top,
                rc0.Right,
                rc0.Bottom,
                _dragLastPt.X,
                _dragLastPt.Y,
                wpfBeforeLeft = Left,
                wpfBeforeTop = Top,
                primarySeamX = _agentDbgCachedPrimarySeamX
            });
        #endregion
    }

}
