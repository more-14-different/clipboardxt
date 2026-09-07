using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace ClipboardManager;

/// <summary>
/// 负责二级浮动子菜单（SubMenu）的实际屏幕物理定位、多级面板碰撞感知及置顶 Z 序维护。
/// </summary>
internal static class FloatingSubMenuPositioner
{
    private sealed class NativePositionState
    {
        internal int Version;
    }

    private static readonly ConditionalWeakTable<Popup, NativePositionState> NativePositionStates = new();

    internal static FloatingItemPopupPlacementCalculator.Placement Position(
        FrameworkElement parentRow,
        FrameworkElement level1View,
        Popup subMenuPopup,
        FloatingItemPopupPlacementCalculator.PopupSide preferredSide,
        FrameworkElement? host = null,
        Popup? detailsPopup = null,
        double gap = 2)
    {
        if (!parentRow.IsVisible || parentRow.ActualWidth <= 0 || parentRow.ActualHeight <= 0)
            return new(new FloatingItemPopupPlacementCalculator.RectD(), preferredSide);

        var source = PresentationSource.FromVisual(parentRow);
        var fromDevice = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var toDevice = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;

        var rowTopLeft = fromDevice.Transform(parentRow.PointToScreen(new Point(0, 0)));
        var rowBottomRight = fromDevice.Transform(
            parentRow.PointToScreen(new Point(parentRow.ActualWidth, parentRow.ActualHeight)));
        var rowBounds = new FloatingItemPopupPlacementCalculator.RectD(
            rowTopLeft.X,
            rowTopLeft.Y,
            Math.Max(1, rowBottomRight.X - rowTopLeft.X),
            Math.Max(1, rowBottomRight.Y - rowTopLeft.Y));

        var l1TopLeft = fromDevice.Transform(level1View.PointToScreen(new Point(0, 0)));
        var l1BottomRight = fromDevice.Transform(
            level1View.PointToScreen(new Point(level1View.ActualWidth, level1View.ActualHeight)));
        var level1Bounds = new FloatingItemPopupPlacementCalculator.RectD(
            l1TopLeft.X,
            l1TopLeft.Y,
            Math.Max(1, l1BottomRight.X - l1TopLeft.X),
            Math.Max(1, l1BottomRight.Y - l1TopLeft.Y));

        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)Math.Round((level1Bounds.Left + level1Bounds.Right) / 2),
            (int)Math.Round((level1Bounds.Top + level1Bounds.Bottom) / 2)));
        var workTopLeft = fromDevice.Transform(new Point(screen.WorkingArea.Left, screen.WorkingArea.Top));
        var workBottomRight = fromDevice.Transform(new Point(screen.WorkingArea.Right, screen.WorkingArea.Bottom));
        var workArea = new FloatingItemPopupPlacementCalculator.RectD(
            workTopLeft.X,
            workTopLeft.Y,
            Math.Max(1, workBottomRight.X - workTopLeft.X),
            Math.Max(1, workBottomRight.Y - workTopLeft.Y));

        var otherPanels = new List<FloatingItemPopupPlacementCalculator.RectD>();
        if (host != null && host.IsVisible && host.ActualWidth > 0 && host.ActualHeight > 0)
        {
            var hTopLeft = fromDevice.Transform(host.PointToScreen(new Point(0, 0)));
            var hBottomRight = fromDevice.Transform(host.PointToScreen(new Point(host.ActualWidth, host.ActualHeight)));
            otherPanels.Add(new FloatingItemPopupPlacementCalculator.RectD(
                hTopLeft.X, hTopLeft.Y, Math.Max(1, hBottomRight.X - hTopLeft.X), Math.Max(1, hBottomRight.Y - hTopLeft.Y)));
        }

        if (detailsPopup != null && detailsPopup.IsOpen && detailsPopup.Child is FrameworkElement detailsChild
            && detailsChild.IsVisible && detailsChild.ActualWidth > 0 && detailsChild.ActualHeight > 0)
        {
            var dTopLeft = fromDevice.Transform(detailsChild.PointToScreen(new Point(0, 0)));
            var dBottomRight = fromDevice.Transform(detailsChild.PointToScreen(new Point(detailsChild.ActualWidth, detailsChild.ActualHeight)));
            otherPanels.Add(new FloatingItemPopupPlacementCalculator.RectD(
                dTopLeft.X, dTopLeft.Y, Math.Max(1, dBottomRight.X - dTopLeft.X), Math.Max(1, dBottomRight.Y - dTopLeft.Y)));
        }

        var subMenuSize = Measure(subMenuPopup.Child, new Size(240, 200));

        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea,
            rowBounds,
            level1Bounds,
            subMenuSize,
            preferredSide,
            otherPanels,
            gap);

        Apply(subMenuPopup, parentRow, rowTopLeft, placement.Bounds, toDevice);
        return placement;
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
