using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClipboardManager;

/// <summary>
/// 统一无边框、非抢焦点、自动屏幕避让的浮动面板基类。
/// 封装 WM_MOUSEACTIVATE (MA_NOACTIVATE)、WM_NCHITTEST (边缘调整)、
/// WM_SIZING (DPI 比例计算与尺寸约束)、屏幕工作区避让与外部点击检测边界。
/// </summary>
public class FloatingOverlayWindowBase : Window
{
    protected IntPtr _hwnd;
    protected bool _userHasResized;
    protected bool _isResizing;
    internal readonly FloatingPopupNativeBoundary PopupBoundary = new();

    public IntPtr NativeHwnd => _hwnd;

    public bool UserHasResized
    {
        get => _userHasResized;
        set => _userHasResized = value;
    }

    public bool IsResizing => _isResizing;

    public bool AutoApplyNoActivateStyle { get; set; } = true;
    public bool EnableResizeHelper { get; set; } = true;
    public double ResizeBorderMargin { get; set; } = 16;
    public double MinResizeWidth { get; set; } = 280;
    public double MaxResizeWidth { get; set; } = 1200;
    public double MinResizeHeight { get; set; } = 200;
    public double MaxResizeHeight { get; set; } = 900;

    public static readonly DependencyProperty HighlightSearchQueryProperty = DependencyProperty.Register(
        nameof(HighlightSearchQuery),
        typeof(string),
        typeof(FloatingOverlayWindowBase),
        new PropertyMetadata(""));

    public string HighlightSearchQuery
    {
        get => (string)GetValue(HighlightSearchQueryProperty);
        set => SetValue(HighlightSearchQueryProperty, value ?? "");
    }

    public FloatingOverlayWindowBase()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        MinWidth = 280;
        MinHeight = 200;

        SourceInitialized += OnSourceInitializedCore;
        SizeChanged += (_, _) => EnsureWithinScreenBounds();
    }

    private void OnSourceInitializedCore(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        helper.EnsureHandle();
        _hwnd = helper.Handle;

        if (AutoApplyNoActivateStyle)
        {
            var exStyle = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE,
                new IntPtr(exStyle.ToInt64() | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
        }

        OnWindowHandleCreated(_hwnd);
        HwndSource.FromHwnd(_hwnd)?.AddHook(BaseWndProc);
    }

    protected virtual void OnWindowHandleCreated(IntPtr hwnd)
    {
    }

    protected virtual bool ShouldActivateOnMouse() => false;

    protected virtual void OnWindowSizeMoveEnded()
    {
    }

    protected virtual void OnOutsideClickDetected()
    {
    }

    protected virtual IntPtr BaseWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case Win32.WM_MOUSEACTIVATE:
                if (!ShouldActivateOnMouse())
                {
                    handled = true;
                    return new IntPtr(Win32.MA_NOACTIVATE);
                }
                break;

            case Win32.WM_NCHITTEST:
                if (EnableResizeHelper)
                {
                    var ht = WindowResizeHelper.HandleNcHitTest(_hwnd, lParam, ResizeBorderMargin, ref handled);
                    if (handled) return ht;
                }
                break;

            case Win32.WM_SIZING:
                if (EnableResizeHelper)
                {
                    if (WindowResizeHelper.HandleWmSizing(_hwnd, wParam, lParam,
                        MinWidth > 0 ? MinWidth : MinResizeWidth, MaxResizeWidth,
                        MinHeight > 0 ? MinHeight : MinResizeHeight, MaxResizeHeight,
                        _userHasResized))
                    {
                        _userHasResized = true;
                        Dispatcher.BeginInvoke(() => SizeToContent = SizeToContent.Manual);
                    }
                    _isResizing = true;
                    var sizingRc = Marshal.PtrToStructure<Win32.RECT>(lParam);
                    Dispatcher.BeginInvoke(() =>
                    {
                        var src = HwndSource.FromHwnd(_hwnd);
                        double sx = src?.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M11 : 1;
                        double sy = src?.CompositionTarget != null ? src.CompositionTarget.TransformFromDevice.M22 : 1;
                        double w = (sizingRc.Right - sizingRc.Left) * sx;
                        double h = (sizingRc.Bottom - sizingRc.Top) * sy;
                        if (w > 0 && h > 0)
                        {
                            Width = w;
                            Height = h;
                            MaxHeight = Math.Max(MaxHeight, h);
                            OnWindowResized(w, h);
                        }
                    });
                    handled = true;
                    return IntPtr.Zero;
                }
                break;

            case Win32.WM_ENTERSIZEMOVE:
                _isResizing = true;
                break;

            case Win32.WM_EXITSIZEMOVE:
                _isResizing = false;
                OnWindowSizeMoveEnded();
                break;
        }

        return IntPtr.Zero;
    }

    protected virtual void OnWindowResized(double width, double height)
    {
    }

    public double GetDipScale()
    {
        var src = PresentationSource.FromVisual(this);
        if (src?.CompositionTarget != null)
        {
            var scale = src.CompositionTarget.TransformFromDevice.M11;
            if (scale > 0) return scale;
        }
        return 1.0;
    }

    public static double ClampDimension(double val, double size, double screenMin, double screenMax)
    {
        if (val + size > screenMax)
            val = Math.Max(screenMin, screenMax - size);
        if (val < screenMin)
            val = screenMin;
        return val;
    }

    public void EnsureWithinScreenBounds()
    {
        double winW = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : 500);
        double winH = ActualHeight > 0 ? ActualHeight : (_userHasResized && Height > 0 ? Height : MaxHeight);
        if (winW <= 0) winW = 500;
        if (winH <= 0) winH = 500;

        double dipScale = GetDipScale();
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

    public void ClampToMonitorWorkArea(ref double left, ref double top, double winW, double winH, IntPtr monitorHwnd = default)
    {
        var hMon = monitorHwnd != IntPtr.Zero && Win32.IsWindow(monitorHwnd)
            ? Win32.MonitorFromWindow(monitorHwnd, Win32.MONITOR_DEFAULTTONEAREST)
            : (_hwnd != IntPtr.Zero
                ? Win32.MonitorFromWindow(_hwnd, Win32.MONITOR_DEFAULTTONEAREST)
                : Win32.MonitorFromPoint(new Win32.POINT { X = (int)left, Y = (int)top }, Win32.MONITOR_DEFAULTTONEAREST));

        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(hMon, ref mi))
            mi.rcWork = new Win32.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        double dipScale = GetDipScale();
        double screenLeft = mi.rcWork.Left * dipScale;
        double screenRight = mi.rcWork.Right * dipScale;
        double screenTop = mi.rcWork.Top * dipScale;
        double screenBottom = mi.rcWork.Bottom * dipScale;

        left = ClampDimension(left, winW, screenLeft, screenRight);
        top = ClampDimension(top, winH, screenTop, screenBottom);
    }

    public void PositionNearCursor(int offsetX = 0, int offsetY = 16)
    {
        Win32.GetCursorPos(out var pt);
        var hMon = Win32.MonitorFromPoint(pt, Win32.MONITOR_DEFAULTTONEAREST);
        var mi = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(hMon, ref mi))
            mi.rcWork = new Win32.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        double dipScale = GetDipScale();
        double winW = ActualWidth > 0 ? ActualWidth : (Width > 0 ? Width : 500);
        double winH = ActualHeight > 0 ? ActualHeight : (_userHasResized && Height > 0 ? Height : MaxHeight);
        if (winH <= 0) winH = 500;

        double screenLeft = mi.rcWork.Left * dipScale;
        double screenRight = mi.rcWork.Right * dipScale;
        double screenTop = mi.rcWork.Top * dipScale;
        double screenBottom = mi.rcWork.Bottom * dipScale;

        double cursorX = pt.X * dipScale;
        double cursorY = pt.Y * dipScale;

        double x = cursorX + offsetX;
        double y = cursorY + offsetY;

        if (x + winW > screenRight)
            x = cursorX - winW;
        if (y + winH > screenBottom)
            y = cursorY - winH;

        x = ClampDimension(x, winW, screenLeft, screenRight);
        y = ClampDimension(y, winH, screenTop, screenBottom);

        Left = x;
        Top = y;
    }

    public void RegisterTransientPopup(Popup? popup) => PopupBoundary.Register(popup);
    public void UnregisterTransientPopup(Popup? popup) => PopupBoundary.Unregister(popup);

    internal bool IsScreenPointBelongsToWindowOrPopups(Win32.POINT pt)
    {
        var clickHwnd = Win32.WindowFromPoint(pt);
        if (clickHwnd == IntPtr.Zero) return false;
        var rootHwnd = Win32.GetAncestor(clickHwnd, Win32.GA_ROOT);
        var targetRoot = rootHwnd == IntPtr.Zero ? clickHwnd : rootHwnd;
        return targetRoot == _hwnd || PopupBoundary.ContainsRoot(targetRoot);
    }
}
