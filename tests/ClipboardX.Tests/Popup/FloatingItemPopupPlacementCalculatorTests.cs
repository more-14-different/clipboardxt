using ClipboardManager;

namespace ClipboardX.Tests.Popup;

public sealed class FloatingItemPopupPlacementCalculatorTests
{
    [Fact]
    public void Place_UsesHeadAlignedOppositeSidesWhenBothFit()
    {
        var layout = FloatingItemPopupPlacementCalculator.Place(
            new(0, 0, 1920, 1080),
            new(700, 300, 400, 40),
            new(700, 300, 400, 40),
            new(300, 300),
            new(500, 400),
            detailsVisible: true,
            gap: 10,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right, layout.Actions.Side);
        Assert.Equal(new FloatingItemPopupPlacementCalculator.RectD(1110, 300, 300, 300), layout.Actions.Bounds);
        Assert.NotNull(layout.Details);
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, layout.Details.Value.Side);
        Assert.Equal(new FloatingItemPopupPlacementCalculator.RectD(190, 300, 500, 400), layout.Details.Value.Bounds);
    }

    [Fact]
    public void Place_SwapsSidesTogetherWhenThePreferredDetailSideHitsTheEdge()
    {
        var layout = FloatingItemPopupPlacementCalculator.Place(
            new(0, 0, 1920, 1080),
            new(350, 300, 400, 40),
            new(350, 300, 400, 40),
            new(300, 300),
            new(500, 400),
            detailsVisible: true,
            gap: 10,
            workAreaMargin: 8);

        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, layout.Actions.Side);
        Assert.Equal(new FloatingItemPopupPlacementCalculator.RectD(40, 300, 300, 300), layout.Actions.Bounds);
        Assert.NotNull(layout.Details);
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right, layout.Details.Value.Side);
        Assert.Equal(new FloatingItemPopupPlacementCalculator.RectD(760, 300, 500, 400), layout.Details.Value.Bounds);
    }

    [Fact]
    public void Place_NeverOverlapsVisiblePopupsDuringTightEdgeFallback()
    {
        var layout = FloatingItemPopupPlacementCalculator.Place(
            new(0, 0, 1200, 800),
            new(400, 250, 400, 40),
            new(400, 250, 400, 40),
            new(300, 300),
            new(500, 350),
            detailsVisible: true,
            gap: 10,
            workAreaMargin: 8);

        var actions = layout.Actions.Bounds;
        var details = Assert.IsType<FloatingItemPopupPlacementCalculator.Placement>(layout.Details).Bounds;
        Assert.False(Intersects(actions, details));
        Assert.True(actions.Left >= 8 && actions.Right <= 1192);
        Assert.True(details.Left >= 8 && details.Right <= 1192);
        Assert.True(actions.Top >= 8 && actions.Bottom <= 792);
        Assert.True(details.Top >= 8 && details.Bottom <= 792);
    }

    [Fact]
    public void Place_TailAlignsOppositeSidePopupsToAnchorAtBottomEdge()
    {
        var layout = FloatingItemPopupPlacementCalculator.Place(
            new(0, 0, 1920, 800),
            new(700, 700, 400, 40),
            new(700, 700, 400, 40),
            new(300, 300),
            new(500, 400),
            detailsVisible: true,
            gap: 10,
            workAreaMargin: 8);

        Assert.Equal(440, layout.Actions.Bounds.Top);
        Assert.Equal(340, Assert.IsType<FloatingItemPopupPlacementCalculator.Placement>(layout.Details).Bounds.Top);
    }

    [Fact]
    public void Place_LowerHoveredRowsKeepDistinctActionPanelHeightsNearBottomEdge()
    {
        var workArea = new FloatingItemPopupPlacementCalculator.RectD(0, 0, 1920, 800);
        var host = new FloatingItemPopupPlacementCalculator.RectD(700, 300, 400, 440);
        var actions = new FloatingItemPopupPlacementCalculator.SizeD(300, 300);
        var details = new FloatingItemPopupPlacementCalculator.SizeD(1, 1);

        var first = FloatingItemPopupPlacementCalculator.Place(
            workArea,
            new(700, 650, 400, 40),
            host,
            actions,
            details,
            detailsVisible: false,
            gap: 10,
            workAreaMargin: 8);
        var second = FloatingItemPopupPlacementCalculator.Place(
            workArea,
            new(700, 700, 400, 40),
            host,
            actions,
            details,
            detailsVisible: false,
            gap: 10,
            workAreaMargin: 8);

        Assert.Equal(390, first.Actions.Bounds.Top);
        Assert.Equal(440, second.Actions.Bounds.Top);
        Assert.Equal(50, second.Actions.Bounds.Top - first.Actions.Bounds.Top);
    }

    [Fact]
    public void Place_UsesHostEdgesSoPopupsDoNotCoverTheMainPanel()
    {
        var host = new FloatingItemPopupPlacementCalculator.RectD(500, 200, 600, 500);
        var layout = FloatingItemPopupPlacementCalculator.Place(
            new(0, 0, 1920, 1080),
            new(520, 360, 560, 40),
            host,
            new(300, 300),
            new(400, 350),
            detailsVisible: true,
            gap: 0,
            workAreaMargin: 8);

        Assert.Equal(host.Right, layout.Actions.Bounds.Left);
        Assert.Equal(host.Left, Assert.IsType<FloatingItemPopupPlacementCalculator.Placement>(layout.Details).Bounds.Right);
        Assert.Equal(360, layout.Actions.Bounds.Top);
        Assert.Equal(360, layout.Details.Value.Bounds.Top);
    }

    private static bool Intersects(
        FloatingItemPopupPlacementCalculator.RectD first,
        FloatingItemPopupPlacementCalculator.RectD second) =>
        first.Left < second.Right
        && first.Right > second.Left
        && first.Top < second.Bottom
        && first.Bottom > second.Top;
}
