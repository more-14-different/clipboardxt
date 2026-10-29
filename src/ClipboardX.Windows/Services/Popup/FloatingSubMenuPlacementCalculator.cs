using System;
using System.Collections.Generic;

namespace ClipboardManager;

/// <summary>
/// 计算二级浮动子菜单（SubMenu）相对于一级菜单、屏幕边界及其他浮动面板的防碰撞排版位置。
/// </summary>
internal static class FloatingSubMenuPlacementCalculator
{
    internal static FloatingItemPopupPlacementCalculator.Placement Place(
        FloatingItemPopupPlacementCalculator.RectD workArea,
        FloatingItemPopupPlacementCalculator.RectD parentRowBounds,
        FloatingItemPopupPlacementCalculator.RectD level1Bounds,
        FloatingItemPopupPlacementCalculator.SizeD subMenuSize,
        FloatingItemPopupPlacementCalculator.PopupSide preferredSide = FloatingItemPopupPlacementCalculator.PopupSide.Right,
        IReadOnlyList<FloatingItemPopupPlacementCalculator.RectD>? otherPanels = null,
        double gap = 2,
        double workAreaMargin = 8)
    {
        var minX = workArea.Left + workAreaMargin;
        var maxX = workArea.Right - workAreaMargin;
        var minY = workArea.Top + workAreaMargin;
        var maxY = workArea.Bottom - workAreaMargin;

        // Prefer top alignment with the hovered row. Near the work-area bottom,
        // align the submenu's bottom with the row's bottom instead of clamping
        // every lower row to one shared Y coordinate; this preserves the visual
        // anchor while keeping the whole submenu on-screen.
        var maxTop = Math.Max(minY, maxY - subMenuSize.Height);
        var desiredY = parentRowBounds.Top + subMenuSize.Height <= maxY
            ? parentRowBounds.Top
            : parentRowBounds.Bottom - subMenuSize.Height;
        var y = Math.Clamp(desiredY, minY, maxTop);

        var rightX = level1Bounds.Right + gap;
        var leftX = level1Bounds.Left - gap - subMenuSize.Width;

        var rightBounds = new FloatingItemPopupPlacementCalculator.RectD(rightX, y, subMenuSize.Width, subMenuSize.Height);
        var leftBounds = new FloatingItemPopupPlacementCalculator.RectD(leftX, y, subMenuSize.Width, subMenuSize.Height);

        bool fitsRight = rightBounds.Left >= minX && rightBounds.Right <= maxX;
        bool fitsLeft = leftBounds.Left >= minX && leftBounds.Right <= maxX;

        bool collidesRight = Collides(rightBounds, otherPanels);
        bool collidesLeft = Collides(leftBounds, otherPanels);

        if (preferredSide == FloatingItemPopupPlacementCalculator.PopupSide.Right)
        {
            if (fitsRight && !collidesRight)
                return new(rightBounds, FloatingItemPopupPlacementCalculator.PopupSide.Right);
            if (fitsLeft && !collidesLeft)
                return new(leftBounds, FloatingItemPopupPlacementCalculator.PopupSide.Left);
            if (fitsRight)
                return new(rightBounds, FloatingItemPopupPlacementCalculator.PopupSide.Right);
            if (fitsLeft)
                return new(leftBounds, FloatingItemPopupPlacementCalculator.PopupSide.Left);

            var side = (maxX - level1Bounds.Right) >= (level1Bounds.Left - minX)
                ? FloatingItemPopupPlacementCalculator.PopupSide.Right
                : FloatingItemPopupPlacementCalculator.PopupSide.Left;
            var targetX = side == FloatingItemPopupPlacementCalculator.PopupSide.Right ? rightX : leftX;
            var clampedX = Math.Clamp(targetX, minX, Math.Max(minX, maxX - subMenuSize.Width));
            return new(new FloatingItemPopupPlacementCalculator.RectD(clampedX, y, subMenuSize.Width, subMenuSize.Height), side);
        }
        else
        {
            if (fitsLeft && !collidesLeft)
                return new(leftBounds, FloatingItemPopupPlacementCalculator.PopupSide.Left);
            if (fitsRight && !collidesRight)
                return new(rightBounds, FloatingItemPopupPlacementCalculator.PopupSide.Right);
            if (fitsLeft)
                return new(leftBounds, FloatingItemPopupPlacementCalculator.PopupSide.Left);
            if (fitsRight)
                return new(rightBounds, FloatingItemPopupPlacementCalculator.PopupSide.Right);

            var side = (level1Bounds.Left - minX) >= (maxX - level1Bounds.Right)
                ? FloatingItemPopupPlacementCalculator.PopupSide.Left
                : FloatingItemPopupPlacementCalculator.PopupSide.Right;
            var targetX = side == FloatingItemPopupPlacementCalculator.PopupSide.Right ? rightX : leftX;
            var clampedX = Math.Clamp(targetX, minX, Math.Max(minX, maxX - subMenuSize.Width));
            return new(new FloatingItemPopupPlacementCalculator.RectD(clampedX, y, subMenuSize.Width, subMenuSize.Height), side);
        }
    }

    private static bool Collides(
        FloatingItemPopupPlacementCalculator.RectD candidate,
        IReadOnlyList<FloatingItemPopupPlacementCalculator.RectD>? panels)
    {
        if (panels == null || panels.Count == 0) return false;
        foreach (var p in panels)
        {
            if (candidate.Left < p.Right && candidate.Right > p.Left
                && candidate.Top < p.Bottom && candidate.Bottom > p.Top)
            {
                return true;
            }
        }
        return false;
    }
}
