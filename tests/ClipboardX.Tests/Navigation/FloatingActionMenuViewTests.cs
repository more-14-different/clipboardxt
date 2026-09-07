using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ClipboardManager;
using Xunit;
using WpfPopup = System.Windows.Controls.Primitives.Popup;

namespace ClipboardX.Tests.Navigation;

public sealed class FloatingActionMenuViewTests
{
    [Fact]
    public void SetItems_SingleGroup_GeneratesNoSeparators()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView();
            menu.SetItems(new[]
            {
                new FloatingActionItem("item1", "Item 1", group: 0),
                new FloatingActionItem("item2", "Item 2", group: 0),
                new FloatingActionItem("item3", "Item 3", group: 0)
            });

            Assert.Equal(3, menu.ItemsHost.Children.Count);
            foreach (UIElement child in menu.ItemsHost.Children)
            {
                Assert.IsType<Border>(child);
                var border = (Border)child;
                Assert.NotNull(border.Child); // Content row has Grid child
            }
        });
    }

    [Fact]
    public void SetItems_MultipleGroups_InsertsSmartSeparatorsBetweenAdjacentGroups()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView();
            menu.SetItems(new[]
            {
                new FloatingActionItem("g0_1", "Group 0 Item 1", group: 0),
                new FloatingActionItem("g0_2", "Group 0 Item 2", group: 0),
                new FloatingActionItem("g1_1", "Group 1 Item 1", group: 1),
                new FloatingActionItem("g2_1", "Group 2 Item 1", group: 2),
            });

            // 4 items + 2 separators between 3 visible groups = 6 total children
            Assert.Equal(6, menu.ItemsHost.Children.Count);

            // Index 0, 1: Group 0 items (Border with Grid Child)
            Assert.NotNull(((Border)menu.ItemsHost.Children[0]).Child);
            Assert.NotNull(((Border)menu.ItemsHost.Children[1]).Child);

            // Index 2: Separator (Border with null Child)
            Assert.Null(((Border)menu.ItemsHost.Children[2]).Child);

            // Index 3: Group 1 item
            Assert.NotNull(((Border)menu.ItemsHost.Children[3]).Child);

            // Index 4: Separator
            Assert.Null(((Border)menu.ItemsHost.Children[4]).Child);

            // Index 5: Group 2 item
            Assert.NotNull(((Border)menu.ItemsHost.Children[5]).Child);
        });
    }

    [Fact]
    public void SetItems_InvisibleMiddleGroup_CollapsesSeparatorsWithoutDuplicates()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView();
            menu.SetItems(new[]
            {
                new FloatingActionItem("g0_1", "Group 0 Item 1", group: 0),
                // Group 1 items are all invisible
                new FloatingActionItem("g1_1", "Group 1 Item 1", group: 1, isVisible: false),
                new FloatingActionItem("g1_2", "Group 1 Item 2", group: 1, isVisible: false),
                new FloatingActionItem("g2_1", "Group 2 Item 1", group: 2),
            });

            // 2 visible items + 1 separator between group 0 and 2 = 3 total children
            Assert.Equal(3, menu.ItemsHost.Children.Count);
            Assert.NotNull(((Border)menu.ItemsHost.Children[0]).Child);
            Assert.Null(((Border)menu.ItemsHost.Children[1]).Child); // Separator
            Assert.NotNull(((Border)menu.ItemsHost.Children[2]).Child);
        });
    }

    [Fact]
    public void SetItems_AutomaticallySynchronizesControllerAndInvokesAction()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            menu.BindPopup(popup);

            var executed = false;
            menu.SetItems(new[]
            {
                new FloatingActionItem("action1", "Action 1", group: 0, action: () => executed = true)
            });

            Assert.NotNull(menu.Controller);
            popup.IsOpen = true;
            menu.Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // Activate navigation and execute
            Assert.True(menu.Controller.ActivateNavigation(0));
            Assert.True(menu.Controller.TryHandleMenuKey(Win32.VK_RETURN, out _));
            Assert.True(executed);
        });
    }

    [Fact]
    public void SetItems_BatchItem_AppendsBatchIconToOriginalIcon()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView();
            menu.SetItems(new[]
            {
                new FloatingActionItem("batch1", "Batch Action", group: 0, iconKind: CommandIconKind.Text, isBatch: true)
            });

            Assert.Single(menu.ItemsHost.Children);
            var border = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
            var grid = Assert.IsType<Grid>(border.Child);
            var iconPanel = Assert.IsType<StackPanel>(grid.Children[0]);
            Assert.Equal(2, iconPanel.Children.Count);
        });
    }

    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
