using System.Collections.Generic;
using ClipboardManager;
using Xunit;

namespace ClipboardX.Tests.Popup;

public sealed class FloatingSubMenuPlacementCalculatorTests
{
    [Fact]
    public void Place_PlacesOnRightWhenSpaceAvailable()
    {
        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 260, 300, 32),
            level1Bounds: new(600, 200, 300, 400),
            subMenuSize: new(240, 180),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right, placement.Side);
        Assert.Equal(902, placement.Bounds.Left);
        Assert.Equal(260, placement.Bounds.Top);
        Assert.Equal(240, placement.Bounds.Width);
        Assert.Equal(180, placement.Bounds.Height);
    }

    [Fact]
    public void Place_FlipsToLeftWhenRightExceedsWorkArea()
    {
        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(1700, 260, 200, 32),
            level1Bounds: new(1700, 200, 200, 400),
            subMenuSize: new(240, 180),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, placement.Side);
        Assert.Equal(1458, placement.Bounds.Left);
        Assert.Equal(1698, placement.Bounds.Right);
        Assert.Equal(260, placement.Bounds.Top);
    }

    [Fact]
    public void Place_ClampsVerticallyWithinScreenBottom()
    {
        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 950, 300, 32),
            level1Bounds: new(600, 600, 300, 400),
            subMenuSize: new(240, 200),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right, placement.Side);
        Assert.Equal(872, placement.Bounds.Top);
        Assert.Equal(1072, placement.Bounds.Bottom);
    }

    [Fact]
    public void Place_AvoidsCollisionWithOtherPanels()
    {
        var otherPanels = new List<FloatingItemPopupPlacementCalculator.RectD>
        {
            // Panel on the right side of level 1
            new(900, 200, 300, 400)
        };

        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 260, 300, 32),
            level1Bounds: new(600, 200, 300, 400),
            subMenuSize: new(240, 180),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            otherPanels: otherPanels,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, placement.Side);
        Assert.Equal(358, placement.Bounds.Left);
        Assert.Equal(598, placement.Bounds.Right);
    }

    [Fact]
    public void Place_RespectsPreferredSideLeft()
    {
        var placement = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 260, 300, 32),
            level1Bounds: new(600, 200, 300, 400),
            subMenuSize: new(240, 180),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Left,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, placement.Side);
        Assert.Equal(358, placement.Bounds.Left);
        Assert.Equal(598, placement.Bounds.Right);
    }
}
