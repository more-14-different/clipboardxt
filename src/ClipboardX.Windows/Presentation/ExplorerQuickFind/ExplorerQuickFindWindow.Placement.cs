using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow : Window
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
        double winH = ActualHeight > 0 ? ActualHeight : (_userHasResized && Height > 0 ? Height : MaxHeight);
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

    private void PositionNearCursor()
    {
        Win32.GetCursorPos(out var pt);
        var hMon = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(hMon, ref mi))
            mi.rcWork = new Win32.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        var src = PresentationSource.FromVisual(this);
        double dipScale = 1;
        if (src?.CompositionTarget != null)
            dipScale = src.CompositionTarget.TransformFromDevice.M11;
        if (dipScale <= 0) dipScale = 1;

        double winW = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : 540);
        double winH = ActualHeight > 0 ? ActualHeight : (_userHasResized && Height > 0 ? Height : MaxHeight);
        if (winH <= 0) winH = 520;

        double screenLeft = mi.rcWork.Left * dipScale;
        double screenRight = mi.rcWork.Right * dipScale;
        double screenTop = mi.rcWork.Top * dipScale;
        double screenBottom = mi.rcWork.Bottom * dipScale;

        double cursorX = pt.X * dipScale;
        double cursorY = pt.Y * dipScale;

        // Default position: below cursor (with 16px offset)
        double x = cursorX;
        double y = cursorY + 16;

        // Flip to left of cursor if overflowing right edge
        if (x + winW > screenRight)
            x = cursorX - winW;

        // Flip above cursor if overflowing bottom edge
        if (y + winH > screenBottom)
            y = cursorY - winH - 16;

        // Strict clamp against work area bounds
        x = ClampDimension(x, winW, screenLeft, screenRight);
        y = ClampDimension(y, winH, screenTop, screenBottom);

        Left = x;
        Top = y;
    }

    internal void EnsureWithinScreenBounds()
    {
        if (!IsVisible) return;

        var src = PresentationSource.FromVisual(this);
        double dipScale = 1;
        if (src?.CompositionTarget != null)
            dipScale = src.CompositionTarget.TransformFromDevice.M11;
        if (dipScale <= 0) dipScale = 1;

        double winW = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : 540);
        double winH = ActualHeight > 0 ? ActualHeight : (_userHasResized && Height > 0 ? Height : MaxHeight);
        if (winH <= 0) winH = 520;

        var centerPt = new Win32.POINT
        {
            X = (int)((Left + winW / 2.0) / dipScale),
            Y = (int)((Top + winH / 2.0) / dipScale)
        };

        var hMon = Win32.MonitorFromPoint(centerPt, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(hMon, ref mi)) return;

        double screenLeft = mi.rcWork.Left * dipScale;
        double screenRight = mi.rcWork.Right * dipScale;
        double screenTop = mi.rcWork.Top * dipScale;
        double screenBottom = mi.rcWork.Bottom * dipScale;

        double newLeft = ClampDimension(Left, winW, screenLeft, screenRight);
        double newTop = ClampDimension(Top, winH, screenTop, screenBottom);

        if (Math.Abs(newLeft - Left) > 0.5) Left = newLeft;
        if (Math.Abs(newTop - Top) > 0.5) Top = newTop;
    }

    private static double ClampDimension(double coord, double size, double screenMin, double screenMax)
    {
        if (coord + size > screenMax)
            coord = Math.Max(screenMin, screenMax - size);
        if (coord < screenMin)
            coord = screenMin;
        return coord;
    }

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var cls = Win32.GetWindowClassName(hwnd);
        return cls.Equals("Progman", StringComparison.OrdinalIgnoreCase)
               || cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase);
    }
}
