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
    public void Place_WhenTopAlignmentWouldOverflow_AlignsSubMenuBottomToParentRow()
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
        Assert.Equal(782, placement.Bounds.Top);
        Assert.Equal(982, placement.Bounds.Bottom);
    }

    [Fact]
    public void Place_NearBottomAdjacentRows_KeepDistinctParentAnchors()
    {
        var upper = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 910, 300, 32),
            level1Bounds: new(600, 850, 300, 120),
            subMenuSize: new(240, 200),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            gap: 2,
            workAreaMargin: 8);
        var lower = FloatingSubMenuPlacementCalculator.Place(
            workArea: new(0, 0, 1920, 1080),
            parentRowBounds: new(600, 942, 300, 32),
            level1Bounds: new(600, 850, 300, 120),
            subMenuSize: new(240, 200),
            preferredSide: FloatingItemPopupPlacementCalculator.PopupSide.Right,
            gap: 2,
            workAreaMargin: 8);

        Assert.Equal(942, upper.Bounds.Bottom);
        Assert.Equal(974, lower.Bounds.Bottom);
        Assert.Equal(32, lower.Bounds.Top - upper.Bounds.Top);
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

    [Fact]
    public void Place_WithStableWidth_KeepsBothSideCoordinatesStableAcrossSubMenus()
    {
        var workArea = new FloatingItemPopupPlacementCalculator.RectD(0, 0, 1920, 1080);
        var rowBounds = new FloatingItemPopupPlacementCalculator.RectD(600, 260, 300, 32);
        var level1Bounds = new FloatingItemPopupPlacementCalculator.RectD(600, 200, 300, 400);
        var shortSize = new FloatingItemPopupPlacementCalculator.SizeD(340, 80);
        var tallSize = new FloatingItemPopupPlacementCalculator.SizeD(340, 180);

        var rightShort = FloatingSubMenuPlacementCalculator.Place(
            workArea, rowBounds, level1Bounds, shortSize,
            FloatingItemPopupPlacementCalculator.PopupSide.Right);
        var rightTall = FloatingSubMenuPlacementCalculator.Place(
            workArea, rowBounds, level1Bounds, tallSize,
            FloatingItemPopupPlacementCalculator.PopupSide.Right);
        var leftShort = FloatingSubMenuPlacementCalculator.Place(
            workArea, rowBounds, level1Bounds, shortSize,
            FloatingItemPopupPlacementCalculator.PopupSide.Left);
        var leftTall = FloatingSubMenuPlacementCalculator.Place(
            workArea, rowBounds, level1Bounds, tallSize,
            FloatingItemPopupPlacementCalculator.PopupSide.Left);

        Assert.Equal(902, rightShort.Bounds.Left);
        Assert.Equal(rightShort.Bounds.Left, rightTall.Bounds.Left);
        Assert.Equal(258, leftShort.Bounds.Left);
        Assert.Equal(leftShort.Bounds.Left, leftTall.Bounds.Left);
        Assert.Equal(598, leftShort.Bounds.Right);
        Assert.Equal(leftShort.Bounds.Right, leftTall.Bounds.Right);
    }
}
