using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using ClipboardManager;
using Xunit;
using WpfPopup = System.Windows.Controls.Primitives.Popup;
using Rectangle = System.Windows.Shapes.Rectangle;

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
    public void SetItems_SameStableItem_ReusesRowAndRefreshesItsCurrentState()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            menu.BindPopup(popup);
            menu.SetItems([
                new FloatingActionItem("stable", "Before", gesture: "Alt+B", action: () => { })
            ]);
            var originalRow = Assert.IsType<Border>(menu.ItemsHost.Children[0]);

            var executed = false;
            menu.SetItems([
                new FloatingActionItem("stable", "After", gesture: "Alt+A", action: () => executed = true)
            ]);

            var reusedRow = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
            Assert.Same(originalRow, reusedRow);
            var grid = Assert.IsType<Grid>(reusedRow.Child);
            Assert.Equal("After", grid.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1).Text);
            Assert.Equal("Alt+A", grid.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 2).Text);

            popup.IsOpen = true;
            Assert.True(menu.Controller!.ActivateNavigation(0));
            Assert.True(menu.Controller.TryHandleMenuKey(Win32.VK_RETURN, out _));
            Assert.True(executed);
        });
    }

    [Fact]
    public void Enter_ExecutesHighlightedItemInsteadOfFirstEnterGesture()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            menu.BindPopup(popup);

            var executed = new List<string>();
            menu.SetItems(new[]
            {
                new FloatingActionItem("default", "Default", gesture: "Enter", action: () => executed.Add("default")),
                new FloatingActionItem("selected", "Selected", action: () => executed.Add("selected")),
            });

            popup.IsOpen = true;
            Assert.True(menu.Controller!.ActivateNavigation(1));
            Assert.True(menu.Controller.TryHandleMenuKey(
                Win32.VK_RETURN,
                ctrlOverride: false,
                altOverride: false,
                shiftOverride: false,
                out _));

            Assert.Equal(new[] { "selected" }, executed);
        });
    }

    [Fact]
    public void Enter_InActiveSubMenuExecutesHighlightedSubItem()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            menu.BindPopup(popup);

            var executed = new List<string>();
            menu.SetItems(new[]
            {
                new FloatingActionItem("parent", "Parent", subItems: new[]
                {
                    new FloatingActionItem("default", "Default", gesture: "Enter", action: () => executed.Add("default")),
                    new FloatingActionItem("selected", "Selected", action: () => executed.Add("selected")),
                })
            });

            popup.IsOpen = true;
            Assert.True(menu.Controller!.ActivateNavigation(0));
            Assert.True(menu.Controller.TryHandleMenuKey(
                Win32.VK_RIGHT,
                ctrlOverride: false,
                altOverride: false,
                shiftOverride: false,
                out _));
            Assert.True(menu.Controller.TryHandleMenuKey(
                Win32.VK_RETURN,
                ctrlOverride: false,
                altOverride: false,
                shiftOverride: false,
                out _));

            Assert.Equal(new[] { "selected" }, executed);
        });
    }

    [Fact]
    public void ActiveNavigationRow_UsesSharedSelectedBrush()
    {
        RunInSta(() =>
        {
            var selectedBrush = System.Windows.Media.Brushes.DarkGreen;
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            menu.Resources["SelectedBrush"] = selectedBrush;
            menu.Resources["PanelItemOutlineBrush"] = selectedBrush;
            menu.BindPopup(popup);
            menu.SetItems(new[]
            {
                new FloatingActionItem("action1", "Action 1", group: 0)
            });

            popup.IsOpen = true;
            Assert.True(menu.Controller!.ActivateNavigation(0));

            var row = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
            Assert.Same(selectedBrush, row.Background);

            var grid = Assert.IsType<Grid>(row.Child);
            var outlines = grid.Children.OfType<Rectangle>().ToList();
            Assert.Same(selectedBrush, row.BorderBrush);
            Assert.Single(outlines);
            Assert.Equal(Visibility.Collapsed, outlines[0].Visibility);
        });
    }

    [Fact]
    public void PassiveMenuPreview_UsesHoverBackgroundAndSolidOutlineWithoutNavigation()
    {
        RunInSta(() =>
        {
            var hoverBrush = System.Windows.Media.Brushes.DarkSlateGray;
            var popup = new WpfPopup { IsOpen = true };
            var menu = new FloatingActionMenuView();
            menu.Resources["HoverBrush"] = hoverBrush;
            menu.Resources["PanelItemOutlineBrush"] = hoverBrush;
            menu.BindPopup(popup);
            menu.SetItems(new[]
            {
                new FloatingActionItem("action1", "Action 1", group: 0)
            });

            menu.Controller!.HandleItemHover(0);

            var row = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
            var grid = Assert.IsType<Grid>(row.Child);
            var outlines = grid.Children.OfType<Rectangle>().ToList();
            Assert.False(menu.Controller.IsNavigationActive);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(row));
            Assert.Same(hoverBrush, row.Background);
            Assert.Same(hoverBrush, row.BorderBrush);
            Assert.Single(outlines);
            Assert.Equal(Visibility.Collapsed, outlines[0].Visibility);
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

    [Fact]
    public void SetItems_SubMenuParentItem_RendersDefaultSubItemGestureAndArrow()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView();
            menu.SetItems(new[]
            {
                new FloatingActionItem("single", "单项动作", gesture: "Enter", group: 0),
                new FloatingActionItem("parent", "一级菜单组", group: 0, subItems: new[]
                {
                    new FloatingActionItem("sub1", "默认次级动作", gesture: "Alt+Z", group: 0),
                    new FloatingActionItem("sub2", "次要次级动作", gesture: "Alt+Shift+Z", group: 0)
                })
            });

            Assert.Equal(2, menu.ItemsHost.Children.Count);

            // Row 0: 单项动作 (no subitems)
            var row0 = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
            var grid0 = Assert.IsType<Grid>(row0.Child);
            Assert.Equal("FloatingActionArrowColumn", grid0.ColumnDefinitions[3].SharedSizeGroup);

            var gesture0 = grid0.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetColumn(t) == 2);
            Assert.NotNull(gesture0);
            Assert.Equal("Enter", gesture0.Text);

            var arrow0 = grid0.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetColumn(t) == 3);
            Assert.Null(arrow0);

            // Row 1: 一级菜单组 (has subitems)
            var row1 = Assert.IsType<Border>(menu.ItemsHost.Children[1]);
            var grid1 = Assert.IsType<Grid>(row1.Child);
            Assert.Equal("FloatingActionArrowColumn", grid1.ColumnDefinitions[3].SharedSizeGroup);

            // Gesture in Col 2 must be the default subitem's shortcut: "Alt+Z"
            var gesture1 = grid1.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetColumn(t) == 2);
            Assert.NotNull(gesture1);
            Assert.Equal("Alt+Z", gesture1.Text);

            // Arrow in Col 3 must be "›"
            var arrow1 = grid1.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetColumn(t) == 3);
            Assert.NotNull(arrow1);
            Assert.Equal("›", arrow1.Text);
        });
    }

    [Fact]
    public void SetItems_MultipleSubMenus_UsesOneStableWidthForEverySubMenu()
    {
        RunInSta(() =>
        {
            var menu = new FloatingActionMenuView { MinMenuWidth = 200 };
            menu.SetItems(new[]
            {
                new FloatingActionItem("short_parent", "Short", subItems: new[]
                {
                    new FloatingActionItem("short", "Short", gesture: "Alt+S")
                }),
                new FloatingActionItem("long_parent", "Long", subItems: new[]
                {
                    new FloatingActionItem(
                        "long",
                        "agy --dangerously-skip-permissions (Administrator)",
                        gesture: "Alt+Shift+A")
                })
            });

            Assert.False(double.IsNaN(menu.StableSubMenuWidth));
            Assert.True(menu.StableSubMenuWidth > menu.MinMenuWidth);
            Assert.Equal(0, menu.StableSubMenuItemCount);

            var measuredWidth = menu.StableSubMenuWidth;
            menu.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

            Assert.Equal(measuredWidth, menu.StableSubMenuWidth);
        });
    }

    [Fact]
    public void DismissMenuTree_ClosesBothLevelsAndUnregistersDynamicSubMenuBoundary()
    {
        RunInSta(() =>
        {
            var boundary = new FloatingPopupNativeBoundary();
            var popup = new WpfPopup();
            var menu = new FloatingActionMenuView();
            popup.Child = menu;
            menu.BindPopup(popup, boundary);
            menu.SetItems([
                new FloatingActionItem("parent", "Parent", subItems:
                [
                    new FloatingActionItem("child", "Child", action: () => { })
                ])
            ]);

            popup.IsOpen = true;
            Assert.True(menu.Controller!.ActivateNavigation(0));

            var childController = Assert.IsType<FloatingActionMenuController>(
                menu.Controller.ChildController);
            var childPopup = childController.MenuPopup;
            Assert.True(childPopup.IsOpen);
            Assert.True(childController.IsOpen);
            Assert.True(boundary.ContainsPopup(childPopup));

            var childVisual = Assert.IsAssignableFrom<Visual>(childPopup.Child);
            var childHwnd = Assert.IsType<HwndSource>(PresentationSource.FromVisual(childVisual)).Handle;
            Assert.True(boundary.ContainsWindow(childHwnd));

            menu.DismissMenuTree();

            Assert.False(popup.IsOpen);
            Assert.False(childPopup.IsOpen);
            Assert.False(menu.Controller.IsNavigationActive);
            Assert.False(childController.IsNavigationActive);
            Assert.False(boundary.ContainsPopup(childPopup));
        });
    }

    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
