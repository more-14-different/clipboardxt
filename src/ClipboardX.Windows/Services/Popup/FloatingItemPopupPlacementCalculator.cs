namespace ClipboardManager;

internal static class FloatingItemPopupPlacementCalculator
{
    internal enum PopupSide
    {
        Left,
        Right,
    }

    internal readonly record struct RectD(double Left, double Top, double Width, double Height)
    {
        internal double Right => Left + Width;
        internal double Bottom => Top + Height;
    }

    internal readonly record struct SizeD(double Width, double Height);

    internal readonly record struct Placement(RectD Bounds, PopupSide Side);

    internal readonly record struct Layout(Placement Actions, Placement? Details);

    internal static Layout Place(
        RectD workArea,
        RectD anchor,
        RectD hostBounds,
        SizeD actionsSize,
        SizeD detailsSize,
        bool detailsVisible,
        double gap = 10,
        double workAreaMargin = 8)
    {
        var minX = workArea.Left + workAreaMargin;
        var maxX = workArea.Right - workAreaMargin;
        var minY = workArea.Top + workAreaMargin;
        var maxY = workArea.Bottom - workAreaMargin;

        var actionsRight = HeadAligned(
            hostBounds.Right + gap,
            anchor,
            actionsSize,
            PopupSide.Right,
            minY,
            maxY);
        var actionsLeft = HeadAligned(
            hostBounds.Left - gap - actionsSize.Width,
            anchor,
            actionsSize,
            PopupSide.Left,
            minY,
            maxY);

        if (!detailsVisible)
        {
            if (FitsHorizontally(actionsRight.Bounds, minX, maxX))
                return new Layout(actionsRight, null);
            if (FitsHorizontally(actionsLeft.Bounds, minX, maxX))
                return new Layout(actionsLeft, null);

            var side = SpaceRight(hostBounds, maxX, gap) >= SpaceLeft(hostBounds, minX, gap)
                ? PopupSide.Right
                : PopupSide.Left;
            return new Layout(
                ClampHorizontally(side == PopupSide.Right ? actionsRight : actionsLeft, minX, maxX),
                null);
        }

        var detailsLeft = HeadAligned(
            hostBounds.Left - gap - detailsSize.Width,
            anchor,
            detailsSize,
            PopupSide.Left,
            minY,
            maxY);
        if (FitsHorizontally(actionsRight.Bounds, minX, maxX)
            && FitsHorizontally(detailsLeft.Bounds, minX, maxX))
        {
            return new Layout(actionsRight, detailsLeft);
        }

        var detailsRight = HeadAligned(
            hostBounds.Right + gap,
            anchor,
            detailsSize,
            PopupSide.Right,
            minY,
            maxY);
        if (FitsHorizontally(actionsLeft.Bounds, minX, maxX)
            && FitsHorizontally(detailsRight.Bounds, minX, maxX))
        {
            return new Layout(actionsLeft, detailsRight);
        }

        return PlaceStackedFallback(
            workArea,
            anchor,
            hostBounds,
            actionsSize,
            detailsSize,
            gap,
            workAreaMargin);
    }

    private static Layout PlaceStackedFallback(
        RectD workArea,
        RectD anchor,
        RectD hostBounds,
        SizeD actionsSize,
        SizeD detailsSize,
        double gap,
        double margin)
    {
        var minX = workArea.Left + margin;
        var maxX = workArea.Right - margin;
        var minY = workArea.Top + margin;
        var maxY = workArea.Bottom - margin;
        var side = SpaceRight(hostBounds, maxX, gap) >= SpaceLeft(hostBounds, minX, gap)
            ? PopupSide.Right
            : PopupSide.Left;

        var blockHeight = actionsSize.Height + gap + detailsSize.Height;
        var blockTop = TailAlignWhenHeadOverflows(anchor, blockHeight, minY, maxY);
        var actionsX = side == PopupSide.Right
            ? hostBounds.Right + gap
            : hostBounds.Left - gap - actionsSize.Width;
        var detailsX = side == PopupSide.Right
            ? hostBounds.Right + gap
            : hostBounds.Left - gap - detailsSize.Width;

        var actions = new Placement(
            new RectD(
                Clamp(actionsX, minX, Math.Max(minX, maxX - actionsSize.Width)),
                blockTop,
                actionsSize.Width,
                actionsSize.Height),
            side);
        var details = new Placement(
            new RectD(
                Clamp(detailsX, minX, Math.Max(minX, maxX - detailsSize.Width)),
                blockTop + actionsSize.Height + gap,
                detailsSize.Width,
                detailsSize.Height),
            side);
        return new Layout(actions, details);
    }

    private static Placement HeadAligned(
        double left,
        RectD anchor,
        SizeD size,
        PopupSide side,
        double minY,
        double maxY) =>
        new(
            new RectD(
                left,
                TailAlignWhenHeadOverflows(anchor, size.Height, minY, maxY),
                size.Width,
                size.Height),
            side);

    private static double TailAlignWhenHeadOverflows(
        RectD anchor,
        double height,
        double minY,
        double maxY)
    {
        var desiredTop = anchor.Top + height <= maxY
            ? anchor.Top
            : anchor.Bottom - height;
        return Clamp(desiredTop, minY, Math.Max(minY, maxY - height));
    }

    private static Placement ClampHorizontally(Placement placement, double minX, double maxX) =>
        placement with
        {
            Bounds = placement.Bounds with
            {
                Left = Clamp(
                    placement.Bounds.Left,
                    minX,
                    Math.Max(minX, maxX - placement.Bounds.Width))
            }
        };

    private static bool FitsHorizontally(RectD bounds, double minX, double maxX) =>
        bounds.Left >= minX && bounds.Right <= maxX;

    private static double SpaceRight(RectD anchor, double maxX, double gap) =>
        Math.Max(0, maxX - anchor.Right - gap);

    private static double SpaceLeft(RectD anchor, double minX, double gap) =>
        Math.Max(0, anchor.Left - gap - minX);

    private static double Clamp(double value, double min, double max) =>
        Math.Clamp(value, min, Math.Max(min, max));
}
