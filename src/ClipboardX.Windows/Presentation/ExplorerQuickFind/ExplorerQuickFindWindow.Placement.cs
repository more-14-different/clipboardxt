using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    public void PositionNearExplorer(IntPtr explorerHwnd)
    {
        if (explorerHwnd == IntPtr.Zero || !Win32.IsWindow(explorerHwnd) || IsDesktopWindow(explorerHwnd))
        {
            PositionNearCursor();
            return;
        }

        if (!Win32.GetWindowRect(explorerHwnd, out var rc))
        {
            PositionNearCursor();
            return;
        }

        var hMon = Win32.MonitorFromWindow(explorerHwnd, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(hMon, ref mi))
            mi.rcWork = new Win32.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        var src = PresentationSource.FromVisual(this);
        double dipScale = 1;
        if (src?.CompositionTarget != null)
            dipScale = src.CompositionTarget.TransformFromDevice.M11;
        if (dipScale <= 0) dipScale = 1;

        double winW = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : 540);
        double winH = ActualHeight > 0 ? ActualHeight : (UserHasResized && Height > 0 ? Height : MaxHeight);
        if (winH <= 0) winH = 520;

        double explorerRight = rc.Right * dipScale;
        double explorerLeft = rc.Left * dipScale;
        double explorerCenterY = (rc.Top + rc.Bottom) / 2.0 * dipScale;
        double screenRight = mi.rcWork.Right * dipScale;
        double screenLeft = mi.rcWork.Left * dipScale;
        double screenTop = mi.rcWork.Top * dipScale;
        double screenBottom = mi.rcWork.Bottom * dipScale;

        double x;
        if (explorerRight + winW + 8 <= screenRight)
            x = explorerRight + 4;
        else if (explorerLeft - winW - 8 >= screenLeft)
            x = explorerLeft - winW - 4;
        else
            x = Math.Max(screenLeft, screenRight - winW - 16);

        double y = explorerCenterY - winH / 2.0;

        // Collision detection & screen work-area clamping
        x = ClampDimension(x, winW, screenLeft, screenRight);
        y = ClampDimension(y, winH, screenTop, screenBottom);

        Left = x;
        Top = y;
    }

    public void PositionNearCursor() => base.PositionNearCursor(0, 16);

    internal new void EnsureWithinScreenBounds() => base.EnsureWithinScreenBounds();

    private new static double ClampDimension(double val, double size, double screenMin, double screenMax) =>
        FloatingOverlayWindowBase.ClampDimension(val, size, screenMin, screenMax);

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var cls = Win32.GetWindowClassName(hwnd);
        return cls.Equals("Progman", StringComparison.OrdinalIgnoreCase)
               || cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase);
    }
}
