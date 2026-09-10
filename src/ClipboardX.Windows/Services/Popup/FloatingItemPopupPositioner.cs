using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace ClipboardManager;

internal static class FloatingItemPopupPositioner
{
    public static readonly DependencyProperty PopupSideProperty = DependencyProperty.RegisterAttached(
        "PopupSide",
        typeof(FloatingItemPopupPlacementCalculator.PopupSide),
        typeof(FloatingItemPopupPositioner),
        new PropertyMetadata(FloatingItemPopupPlacementCalculator.PopupSide.Right, OnPopupSideChanged));

    public static readonly DependencyProperty ActionMenuControllerProperty = DependencyProperty.RegisterAttached(
        "ActionMenuController",
        typeof(FloatingActionMenuController),
        typeof(FloatingItemPopupPositioner),
        new PropertyMetadata(null));

    internal static void SetPopupSide(Popup popup, FloatingItemPopupPlacementCalculator.PopupSide side) =>
        popup.SetValue(PopupSideProperty, side);

    internal static FloatingItemPopupPlacementCalculator.PopupSide GetPopupSide(Popup popup) =>
        (FloatingItemPopupPlacementCalculator.PopupSide)popup.GetValue(PopupSideProperty);

    private static void OnPopupSideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Popup popup && e.NewValue is FloatingItemPopupPlacementCalculator.PopupSide side)
        {
            var controller = popup.GetValue(ActionMenuControllerProperty) as FloatingActionMenuController;
            controller?.UpdateSide(side);
        }
    }

    private sealed class NativePositionState
    {
        internal int Version;
    }

    private static readonly ConditionalWeakTable<Popup, NativePositionState> NativePositionStates = new();

    internal static void UpdateDetailsThenReveal(
        Popup detailsPopup,
        Action updateContent,
        Action position)
    {
        var child = detailsPopup.Child;
        var visibleOpacity = child?.Opacity ?? 1;
        if (child != null)
            child.Opacity = 0;

        try
        {
            updateContent();
            child?.InvalidateMeasure();
            child?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            child?.UpdateLayout();

            position();
            if (!detailsPopup.IsOpen)
                detailsPopup.IsOpen = true;

            child?.UpdateLayout();
            position();
        }
        finally
        {
            if (child != null)
                child.Opacity = visibleOpacity;
        }
    }

    internal static void Position(
        FrameworkElement anchor,
        FrameworkElement host,
        Popup actionsPopup,
        Popup? detailsPopup,
        bool detailsVisible,
        double gap = 0)
    {
        if (!anchor.IsVisible || anchor.ActualWidth <= 0 || anchor.ActualHeight <= 0)
            return;

        var source = PresentationSource.FromVisual(anchor);
        var fromDevice = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var toDevice = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var anchorTopLeft = fromDevice.Transform(anchor.PointToScreen(new Point(0, 0)));
        var anchorBottomRight = fromDevice.Transform(
            anchor.PointToScreen(new Point(anchor.ActualWidth, anchor.ActualHeight)));
        var anchorBounds = new FloatingItemPopupPlacementCalculator.RectD(
            anchorTopLeft.X,
            anchorTopLeft.Y,
            Math.Max(1, anchorBottomRight.X - anchorTopLeft.X),
            Math.Max(1, anchorBottomRight.Y - anchorTopLeft.Y));
        var hostTopLeft = fromDevice.Transform(host.PointToScreen(new Point(0, 0)));
        var hostBottomRight = fromDevice.Transform(
            host.PointToScreen(new Point(host.ActualWidth, host.ActualHeight)));
        var hostBounds = new FloatingItemPopupPlacementCalculator.RectD(
            hostTopLeft.X,
            hostTopLeft.Y,
            Math.Max(1, hostBottomRight.X - hostTopLeft.X),
            Math.Max(1, hostBottomRight.Y - hostTopLeft.Y));

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)Math.Round((anchor.PointToScreen(new Point(0, 0)).X
                             + anchor.PointToScreen(new Point(anchor.ActualWidth, 0)).X) / 2),
            (int)Math.Round(anchor.PointToScreen(new Point(0, anchor.ActualHeight / 2)).Y)));
        var workTopLeft = fromDevice.Transform(new Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
        var workBottomRight = fromDevice.Transform(new Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));
        var workArea = new FloatingItemPopupPlacementCalculator.RectD(
            workTopLeft.X,
            workTopLeft.Y,
            Math.Max(1, workBottomRight.X - workTopLeft.X),
            Math.Max(1, workBottomRight.Y - workTopLeft.Y));

        var actionsSize = Measure(actionsPopup.Child, new Size(320, 360));
        var detailsSize = detailsPopup == null
            ? new FloatingItemPopupPlacementCalculator.SizeD(1, 1)
            : Measure(detailsPopup.Child, new Size(520, 380));
        var layout = FloatingItemPopupPlacementCalculator.Place(
            workArea,
            anchorBounds,
            hostBounds,
            actionsSize,
            detailsSize,
            detailsVisible && detailsPopup != null,
            gap);

        SetPopupSide(actionsPopup, layout.Actions.Side);
        if (actionsPopup.Child is FloatingActionMenuView menuView)
        {
            menuView.SetAuxiliaryContext(host, detailsPopup);
        }
        Apply(actionsPopup, anchor, anchorTopLeft, layout.Actions.Bounds, toDevice);
        if (detailsVisible && detailsPopup != null && layout.Details is { } details)
        {
            SetPopupSide(detailsPopup, details.Side);
            Apply(detailsPopup, anchor, anchorTopLeft, details.Bounds, toDevice);
        }
    }

    internal static void PositionAndShow(
        FrameworkElement anchor,
        FrameworkElement host,
        Popup actionsPopup,
        Popup? detailsPopup,
        bool detailsVisible,
        double gap = 0)
    {
        if (actionsPopup.IsOpen)
        {
            Position(anchor, host, actionsPopup, detailsPopup, detailsVisible, gap);
            return;
        }

        var child = actionsPopup.Child;
        var visibleOpacity = child?.Opacity ?? 1;
        if (child != null)
            child.Opacity = 0;

        try
        {
            child?.InvalidateMeasure();
            child?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Position(anchor, host, actionsPopup, detailsPopup, detailsVisible, gap);
            actionsPopup.IsOpen = true;
            child?.UpdateLayout();
            Position(anchor, host, actionsPopup, detailsPopup, detailsVisible, gap);
        }
        finally
        {
            if (child != null)
                child.Opacity = visibleOpacity;
        }
    }

    private static FloatingItemPopupPlacementCalculator.SizeD Measure(
        UIElement? child,
        Size fallback)
    {
        if (child == null)
            return new(fallback.Width, fallback.Height);

        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var desired = child.DesiredSize;
        return new(
            desired.Width > 1 ? desired.Width : fallback.Width,
            desired.Height > 1 ? desired.Height : fallback.Height);
    }

    private static void Apply(
        Popup popup,
        FrameworkElement anchor,
        Point anchorScreenTopLeft,
        FloatingItemPopupPlacementCalculator.RectD bounds,
        Matrix toDevice)
    {
        var state = NativePositionStates.GetValue(popup, static _ => new NativePositionState());
        var version = unchecked(++state.Version);
        if (popup.IsOpen && TryApplyNativePositionAndZOrder(popup, bounds, toDevice))
        {
            QueueNativePositionReassertion(popup, anchor, bounds, toDevice, state, version);
            return;
        }

        var offset = new Point(
            bounds.Left - anchorScreenTopLeft.X,
            bounds.Top - anchorScreenTopLeft.Y);
        popup.PlacementTarget = anchor;
        popup.Placement = PlacementMode.Custom;
        popup.CustomPopupPlacementCallback = (_, _, _) =>
        [
            new CustomPopupPlacement(offset, PopupPrimaryAxis.None)
        ];

        if (popup.IsOpen)
            QueueNativePositionReassertion(popup, anchor, bounds, toDevice, state, version);
    }

    private static void QueueNativePositionReassertion(
        Popup popup,
        FrameworkElement anchor,
        FloatingItemPopupPlacementCalculator.RectD bounds,
        Matrix toDevice,
        NativePositionState state,
        int version) =>
        anchor.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                if (state.Version == version)
                    TryApplyNativePositionAndZOrder(popup, bounds, toDevice);
            });

    private static bool TryApplyNativePositionAndZOrder(
        Popup popup,
        FloatingItemPopupPlacementCalculator.RectD bounds,
        Matrix toDevice)
    {
        if (!popup.IsOpen || popup.Child is not Visual child) return false;
        var popupHwnd = (PresentationSource.FromVisual(child) as System.Windows.Interop.HwndSource)?.Handle
                        ?? IntPtr.Zero;
        if (popupHwnd == IntPtr.Zero) return false;
        var physicalTopLeft = toDevice.Transform(new Point(bounds.Left, bounds.Top));
        var physicalBottomRight = toDevice.Transform(new Point(bounds.Right, bounds.Bottom));
        var physicalWidth = Math.Max(1, (int)Math.Round(physicalBottomRight.X - physicalTopLeft.X));
        var physicalHeight = Math.Max(1, (int)Math.Round(physicalBottomRight.Y - physicalTopLeft.Y));

        return Win32.SetWindowPos(
            popupHwnd,
            Win32.HWND_TOPMOST,
            (int)Math.Round(physicalTopLeft.X),
            (int)Math.Round(physicalTopLeft.Y),
            physicalWidth,
            physicalHeight,
            Win32.SWP_NOACTIVATE);
    }
}
