using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Controls;
using ClipboardManager;
using Xunit;
using WpfPopup = System.Windows.Controls.Primitives.Popup;

namespace ClipboardX.Tests.Navigation;

public sealed class FloatingSubMenuNavigationTests
{
    [Fact]
    public void FloatingActionItem_SubItemsProperties_WorkCorrectly()
    {
        bool defaultExecuted = false;
        bool secondExecuted = false;

        var subItems = new List<FloatingActionItem>
        {
            new("sub_1", "默认命令", gesture: "Alt+Z", action: () => defaultExecuted = true),
            new("sub_2", "管理员命令", gesture: "Alt+Shift+Z", action: () => secondExecuted = true)
        };

        var parent = new FloatingActionItem(
            id: "parent_group",
            text: "终端命令",
            subItems: subItems);

        Assert.True(parent.HasSubItems);
        Assert.Equal(2, parent.SubItems!.Count);
        Assert.NotNull(parent.Action);
        Assert.Equal("Alt+Z", parent.Gesture);

        // Parent action defaults to subItems[0].Action
        parent.Action();
        Assert.True(defaultExecuted);
        Assert.False(secondExecuted);

        // Explicit gesture overrides default subitem gesture
        var explicitParent = new FloatingActionItem(
            id: "parent_explicit",
            text: "终端命令",
            gesture: "Ctrl+T",
            subItems: subItems);
        Assert.Equal("Ctrl+T", explicitParent.Gesture);

        // Invisible first subitem skips to first visible subitem
        var subItemsWithInvisibleFirst = new List<FloatingActionItem>
        {
            new("sub_invis", "隐藏命令", gesture: "Alt+X", isVisible: false),
            new("sub_vis", "可见默认命令", gesture: "Alt+V", isVisible: true)
        };
        var parentSkippingInvisible = new FloatingActionItem(
            id: "parent_skip",
            text: "终端命令",
            subItems: subItemsWithInvisibleFirst);
        Assert.Equal("Alt+V", parentSkippingInvisible.Gesture);
    }

    [Fact]
    public void Controller_EnterOnParentWithSubItems_ExecutesDefaultSubItem()
    {
        RunInSta(() =>
        {
            var l1Popup = new WpfPopup();
            var l1Controller = new FloatingActionMenuController(l1Popup);
            l1Popup.IsOpen = true;

            bool defaultExecuted = false;
            bool secondExecuted = false;

            var subItems = new List<FloatingActionItem>
            {
                new("sub_1", "默认命令", action: () => defaultExecuted = true),
                new("sub_2", "次要命令", action: () => secondExecuted = true)
            };

            var parentRow = new Border();
            l1Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(
                    parentRow,
                    () => subItems[0].Action?.Invoke(),
                    subItems)
            ]);

            l1Controller.ActivateNavigation(0);
            Assert.True(l1Controller.IsNavigationActive);

            // 按回车应直接触发默认项
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_RETURN, out _));
            Assert.True(defaultExecuted);
            Assert.False(secondExecuted);
        });
    }

    [Fact]
    public void Controller_ArrowIntoSubMenu_SkipsItem0AndSelectsItem1()
    {
        RunInSta(() =>
        {
            var l1Popup = new WpfPopup();
            var l2Popup = new WpfPopup();
            var l1Controller = new FloatingActionMenuController(l1Popup);
            var l2Controller = new FloatingActionMenuController(l2Popup);

            l1Popup.IsOpen = true;
            l2Popup.IsOpen = true;

            var subRow0 = new Border();
            var subRow1 = new Border();
            bool sub0Executed = false;
            bool sub1Executed = false;

            var subItems = new List<FloatingActionItem>
            {
                new("sub_0", "默认项", action: () => sub0Executed = true),
                new("sub_1", "第二项", action: () => sub1Executed = true)
            };

            l2Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(subRow0, () => sub0Executed = true),
                new FloatingActionMenuController.ActionRowItem(subRow1, () => sub1Executed = true)
            ]);

            l1Controller.ConnectChildController(
                l2Controller,
                showSubMenu: (_, _) => { },
                closeSubMenu: () => { });

            var parentRow = new Border();
            l1Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(parentRow, () => sub0Executed = true, subItems)
            ]);

            l1Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l1Controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l2Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // 激活一级菜单第 0 项（带有二级菜单）
            l1Controller.ActivateNavigation(0);
            Assert.True(l1Controller.IsNavigationActive);
            Assert.False(l2Controller.IsNavigationActive);
            Assert.True(FloatingActionMenuView.GetIsActiveSelection(parentRow));

            // 按向右方向键进入二级菜单：
            // 依据需求(d)：当左右方向键从一级菜单划至二级菜单时，为节省按键，直接跳过默认 item，选中其下一个 item (index 1)！
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_RIGHT, out _));
            Assert.True(l2Controller.IsNavigationActive);
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(parentRow));
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(parentRow));
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(subRow0));
            Assert.True(FloatingActionMenuView.GetIsActiveSelection(subRow1));

            // 在二级菜单中按回车：应执行 index 1 (sub1)，而不是默认首项 sub0！
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_RETURN, out _));
            Assert.True(sub1Executed);
            Assert.False(sub0Executed);
        });
    }

    [Fact]
    public void Controller_LeftArrowInSubMenu_ReturnsToParentController()
    {
        RunInSta(() =>
        {
            var l1Popup = new WpfPopup();
            var l2Popup = new WpfPopup();
            var l1Controller = new FloatingActionMenuController(l1Popup);
            var l2Controller = new FloatingActionMenuController(l2Popup);

            l1Popup.IsOpen = true;
            l2Popup.IsOpen = true;

            var subRow0 = new Border();
            var subRow1 = new Border();
            var subItems = new List<FloatingActionItem>
            {
                new("sub_0", "默认项", action: () => { }),
                new("sub_1", "第二项", action: () => { })
            };

            l2Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(subRow0, () => { }),
                new FloatingActionMenuController.ActionRowItem(subRow1, () => { })
            ]);

            l1Controller.ConnectChildController(
                l2Controller,
                showSubMenu: (_, _) => { },
                closeSubMenu: () => { });

            var parentRow = new Border();
            l1Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(parentRow, () => { }, subItems)
            ]);

            l1Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l1Controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l2Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            l1Controller.ActivateNavigation(0);
            // 右键进入子菜单
            l1Controller.TryHandleMenuKey(Win32.VK_RIGHT, out _);
            Assert.True(l2Controller.IsNavigationActive);

            // 在子菜单中按反向向左键：退回一级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_LEFT, out _));
            Assert.False(l2Controller.IsNavigationActive);
            Assert.True(l1Controller.IsNavigationActive);

            // 再次按向左键：退出一级菜单回主面板
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_LEFT, out _));
            Assert.False(l1Controller.IsNavigationActive);
        });
    }

    [Fact]
    public void Controller_EscapeInSubMenu_ReturnsToParentController()
    {
        RunInSta(() =>
        {
            var l1Popup = new WpfPopup();
            var l2Popup = new WpfPopup();
            var l1Controller = new FloatingActionMenuController(l1Popup);
            var l2Controller = new FloatingActionMenuController(l2Popup);

            l1Popup.IsOpen = true;
            l2Popup.IsOpen = true;

            var subRow0 = new Border();
            var subRow1 = new Border();
            var subItems = new List<FloatingActionItem>
            {
                new("sub_0", "默认项", action: () => { }),
                new("sub_1", "第二项", action: () => { })
            };

            l2Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(subRow0, () => { }),
                new FloatingActionMenuController.ActionRowItem(subRow1, () => { })
            ]);

            l1Controller.ConnectChildController(
                l2Controller,
                showSubMenu: (_, _) => { },
                closeSubMenu: () => { });

            var parentRow = new Border();
            l1Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(parentRow, () => { }, subItems)
            ]);

            l1Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l1Controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l2Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            l1Controller.ActivateNavigation(0);
            l1Controller.TryHandleMenuKey(Win32.VK_RIGHT, out _);
            Assert.True(l2Controller.IsNavigationActive);

            // 在子菜单中按 Escape：退回一级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_ESCAPE, out _));
            Assert.False(l2Controller.IsNavigationActive);
            Assert.True(l1Controller.IsNavigationActive);
        });
    }

    [Fact]
    public void MatchesGesture_ParsesAndMatchesVariousKeyCombinations()
    {
        // Alt+H
        Assert.True(FloatingActionMenuView.MatchesGesture("Alt+H", 0x48, ctrl: false, alt: true, shift: false));
        Assert.False(FloatingActionMenuView.MatchesGesture("Alt+H", 0x48, ctrl: true, alt: true, shift: false));
        Assert.False(FloatingActionMenuView.MatchesGesture("Alt+H", 0x5A, ctrl: false, alt: true, shift: false));

        // Alt+Z
        Assert.True(FloatingActionMenuView.MatchesGesture("Alt+Z", 0x5A, ctrl: false, alt: true, shift: false));

        // Ctrl+Alt+D
        Assert.True(FloatingActionMenuView.MatchesGesture("Ctrl+Alt+D", 0x44, ctrl: true, alt: true, shift: false));

        // Alt+Enter
        Assert.True(FloatingActionMenuView.MatchesGesture("Alt+Enter", Win32.VK_RETURN, ctrl: false, alt: true, shift: false));
    }

    [Fact]
    public void TryExecuteGesture_ExecutesNestedSubItemDirectlyEvenIfSubMenuClosed()
    {
        RunInSta(() =>
        {
            var menuView = new FloatingActionMenuView();
            bool helixExecuted = false;
            bool zedExecuted = false;

            var items = new List<FloatingActionItem>
            {
                new(
                    id: "open_editor_group",
                    text: "用 Zed 打开",
                    subItems:
                    [
                        new("open_zed", "用 Zed 打开", gesture: "Alt+Z", action: () => zedExecuted = true),
                        new("open_helix", "用 Helix 打开", gesture: "Alt+H", action: () => helixExecuted = true)
                    ])
            };

            menuView.SetItems(items);

            // 即使二级菜单未展开，按下 Alt+H 必须直接触发 Helix 命令！
            Assert.True(menuView.TryExecuteGesture(0x48, ctrl: false, alt: true, shift: false));
            Assert.True(helixExecuted);
            Assert.False(zedExecuted);

            // 按下 Alt+Z 必须直接触发 Zed 命令！
            Assert.True(menuView.TryExecuteGesture(0x5A, ctrl: false, alt: true, shift: false));
            Assert.True(zedExecuted);
        });
    }

    [Fact]
    public void Controller_CtrlUO_NavigatesAcrossThreeLevelsSymmetrically()
    {
        RunInSta(() =>
        {
            var l1Popup = new WpfPopup();
            var l2Popup = new WpfPopup();
            var l1Controller = new FloatingActionMenuController(l1Popup);
            var l2Controller = new FloatingActionMenuController(l2Popup);

            l1Popup.IsOpen = true;
            l2Popup.IsOpen = true;

            var subRow0 = new Border();
            var subRow1 = new Border();

            var subItems = new List<FloatingActionItem>
            {
                new("sub_0", "默认项", action: () => { }),
                new("sub_1", "第二项", action: () => { })
            };

            l2Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(subRow0, () => { }),
                new FloatingActionMenuController.ActionRowItem(subRow1, () => { })
            ]);

            l1Controller.ConnectChildController(
                l2Controller,
                showSubMenu: (_, _) => { },
                closeSubMenu: () => { });

            var parentRow = new Border();
            l1Controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(parentRow, () => { }, subItems)
            ]);

            // ===== 场景 A: 右侧级联 (Main [Left] -> L1 Menu [Right] -> L2 SubMenu [Right]) =====
            l1Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l1Controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            l2Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // 主面板判断：Menu 在右侧，Ctrl+O 可激活，Ctrl+U 不可激活
            Assert.True(l1Controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Right));
            Assert.False(l1Controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));

            // 从主面板按 Ctrl+O 激活一级菜单
            l1Controller.ActivateNavigation(0);
            Assert.True(l1Controller.IsNavigationActive);
            Assert.False(l2Controller.IsNavigationActive);

            // 一级菜单中按 Ctrl+O 进入二级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(l2Controller.IsNavigationActive);

            // 二级菜单中按 Ctrl+U 退回一级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(l2Controller.IsNavigationActive);
            Assert.True(l1Controller.IsNavigationActive);

            // 一级菜单中再次按 Ctrl+U 退回主面板
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(l1Controller.IsNavigationActive);

            // ===== 场景 B: 左侧级联 (L2 SubMenu [Left] <- L1 Menu [Left] <- Main [Right]) =====
            l1Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            l1Controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            l2Controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            // 主面板判断：Menu 在左侧，Ctrl+U 可激活，Ctrl+O 不可激活
            Assert.True(l1Controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));
            Assert.False(l1Controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Right));

            // 从主面板按 Ctrl+U 激活一级菜单
            l1Controller.ActivateNavigation(0);
            Assert.True(l1Controller.IsNavigationActive);
            Assert.False(l2Controller.IsNavigationActive);

            // 一级菜单中按 Ctrl+U 进入二级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(l2Controller.IsNavigationActive);

            // 二级菜单中按 Ctrl+O 退回一级菜单
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(l2Controller.IsNavigationActive);
            Assert.True(l1Controller.IsNavigationActive);

            // 一级菜单中再次按 Ctrl+O 退回主面板
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(l1Controller.IsNavigationActive);
        });
    }

    [Fact]
    public void FloatingActionMenuView_RealNavigation_DownToSubMenuItem_CtrlUOReturnsAndTransitions()
    {
        RunInSta(() =>
        {
            var menuView = new FloatingActionMenuView();
            var popup = new WpfPopup();
            popup.Child = menuView;
            menuView.BindPopup(popup);

            var items = new List<FloatingActionItem>
            {
                new("paste", "粘贴"),
                new("line_paste_group", "逐项粘贴", subItems: new List<FloatingActionItem>
                {
                    new("line_1", "换行粘贴"),
                    new("line_2", "软换行粘贴")
                })
            };
            menuView.SetItems(items);
            popup.IsOpen = true;

            var controller = menuView.Controller!;
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // 1. 激活一级菜单第 0 项
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // 2. 向下移动到第 1 项（带有二级菜单）
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));

            // 3. 在第 1 项按 Ctrl+O（向右，指向二级子菜单）：应当进入二级子菜单并选中 index 1！
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsSubMenuOpen);
            Assert.NotNull(controller.ActiveChildController);
            Assert.True(controller.ActiveChildController.IsNavigationActive);
            Assert.Equal(1, controller.ActiveChildController.SelectedIndex);

            // In Level 2, press Ctrl+U to return to Level 1:
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsNavigationActive);

            // 4. 在第 1 项按 Ctrl+U（向左，指向主面板）：应当能成功回到主面板！
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void FloatingActionMenuView_RealNavigation_DownToSubMenuItem_DirectCtrlU_ReturnsToMain()
    {
        RunInSta(() =>
        {
            var menuView = new FloatingActionMenuView();
            var popup = new WpfPopup();
            popup.Child = menuView;
            menuView.BindPopup(popup);

            var items = new List<FloatingActionItem>
            {
                new("paste", "粘贴"),
                new("line_paste_group", "逐项粘贴", subItems: new List<FloatingActionItem>
                {
                    new("line_1", "换行粘贴"),
                    new("line_2", "软换行粘贴")
                })
            };
            menuView.SetItems(items);
            popup.IsOpen = true;

            var controller = menuView.Controller!;
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // 激活一级菜单第 0 项
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // 向下移动到第 1 项（带有二级菜单），未进入二级菜单
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));
            Assert.Equal(1, controller.SelectedIndex);

            // 此时直接按 Ctrl+U（向左指向主面板）：必须能直接回到主面板！
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void FloatingActionMenuView_RealNavigation_DownToSubMenuItem_UpToItem0_ReturnsToMain()
    {
        RunInSta(() =>
        {
            var menuView = new FloatingActionMenuView();
            var popup = new WpfPopup();
            popup.Child = menuView;
            menuView.BindPopup(popup);

            var items = new List<FloatingActionItem>
            {
                new("paste", "粘贴"),
                new("line_paste_group", "逐项粘贴", subItems: new List<FloatingActionItem>
                {
                    new("line_1", "换行粘贴"),
                    new("line_2", "软换行粘贴")
                })
            };
            menuView.SetItems(items);
            popup.IsOpen = true;

            var controller = menuView.Controller!;
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // 激活一级菜单第 0 项
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // 向下移动到第 1 项
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));
            Assert.Equal(1, controller.SelectedIndex);

            // 向上移动回第 0 项
            Assert.True(controller.TryHandleMenuKey(Win32.VK_UP, out _));
            Assert.Equal(0, controller.SelectedIndex);

            // 按 Ctrl+U：必须能回到主面板！
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void FloatingActionMenuView_RealNavigation_LeftCascade_CtrlUO_TransitionsAndReturns()
    {
        RunInSta(() =>
        {
            var menuView = new FloatingActionMenuView();
            var popup = new WpfPopup();
            popup.Child = menuView;
            menuView.BindPopup(popup);

            var items = new List<FloatingActionItem>
            {
                new("paste", "粘贴"),
                new("line_paste_group", "逐项粘贴", subItems: new List<FloatingActionItem>
                {
                    new("line_1", "换行粘贴"),
                    new("line_2", "软换行粘贴")
                })
            };
            menuView.SetItems(items);
            popup.IsOpen = true;

            var controller = menuView.Controller!;
            // 左侧级联：菜单在主面板左侧
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            // 主面板按 Ctrl+U 激活一级菜单
            Assert.True(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // 向下移动到第 1 项（带有二级菜单）
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));
            Assert.Equal(1, controller.SelectedIndex);
            // A headless Popup has no trustworthy screen bounds; pin the
            // physical submenu placement promised by this scenario.
            controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            // 在第 1 项按 Ctrl+O（向右，指向主面板）：必须能直接回到主面板！
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);

            // 再次从主面板按 Ctrl+U 激活
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // 移到第 1 项，再移回第 0 项
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));
            Assert.True(controller.TryHandleMenuKey(Win32.VK_UP, out _));
            // 按 Ctrl+O 回主面板
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);

            // 再次激活，向下移到第 1 项，按 Ctrl+U 进入二级子菜单（向左）
            controller.ActivateNavigation(0);
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));
            controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsSubMenuOpen);
            Assert.NotNull(controller.ActiveChildController);
            Assert.True(controller.ActiveChildController.IsNavigationActive);
            Assert.Equal(1, controller.ActiveChildController.SelectedIndex);
            controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            // 二级菜单按 Ctrl+O 退回一级菜单
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsNavigationActive);
            Assert.Null(controller.ActiveChildController);
            controller.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, controller.CurrentSide);
            Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, controller.SubMenuSide);

            // 一级菜单按 Ctrl+O 退回主面板
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void Controller_UpdateSubMenuSide_UsesActualPlacementAndUpdatesChild()
    {
        RunInSta(() =>
        {
            var parentPopup = new WpfPopup();
            var childPopup = new WpfPopup();
            var parent = new FloatingActionMenuController(parentPopup);
            var child = new FloatingActionMenuController(childPopup);

            parent.ConnectChildController(child, (_, _) => { }, () => { });
            parent.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // The submenu can flip at a screen edge independently of its parent.
            parent.UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, parent.SubMenuSide);
            Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left, child.CurrentSide);
        });
    }

    [Fact]
    public void Controller_MouseHoveredChild_PreviewsWithoutTakingKeyboardNavigation()
    {
        RunInSta(() =>
        {
            var parentPopup = new WpfPopup { IsOpen = true };
            var childPopup = new WpfPopup { IsOpen = true };
            var parent = new FloatingActionMenuController(parentPopup);
            var child = new FloatingActionMenuController(childPopup);
            parent.ConnectChildController(child, (_, _) => { }, () => { });

            var childRows = Enumerable.Range(0, 3)
                .Select(_ => new Border())
                .ToArray();
            child.Rebuild(childRows.Select(row =>
                new FloatingActionMenuController.ActionRowItem(row, () => { })));

            parent.HandleChildHover(child, 2);

            Assert.False(parent.IsNavigationActive);
            Assert.False(child.IsNavigationActive);
            Assert.Null(parent.ActiveChildController);
            Assert.Equal(2, child.SelectedIndex);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(childRows[2]));
        });
    }

    [Fact]
    public void Controller_MouseActivatedChild_AllBackKeysExitWithoutRebuildingHoveredSubMenu()
    {
        RunInSta(() =>
        {
            var cases = new[]
            {
                (Key: Win32.VK_ESCAPE, Ctrl: false, Side: FloatingItemPopupPlacementCalculator.PopupSide.Right),
                (Key: Win32.VK_LEFT, Ctrl: false, Side: FloatingItemPopupPlacementCalculator.PopupSide.Right),
                (Key: (uint)Win32.VK_U, Ctrl: true, Side: FloatingItemPopupPlacementCalculator.PopupSide.Right),
                (Key: Win32.VK_RIGHT, Ctrl: false, Side: FloatingItemPopupPlacementCalculator.PopupSide.Left),
                (Key: (uint)Win32.VK_O, Ctrl: true, Side: FloatingItemPopupPlacementCalculator.PopupSide.Left),
            };

            foreach (var testCase in cases)
            {
                var parentPopup = new WpfPopup { IsOpen = true };
                var childPopup = new WpfPopup { IsOpen = true };
                var parent = new FloatingActionMenuController(parentPopup);
                var child = new FloatingActionMenuController(childPopup);
                var submenuRebuildCount = 0;
                parent.ConnectChildController(
                    child,
                    (_, _) => submenuRebuildCount++,
                    () => { });
                parent.UpdateSide(testCase.Side);
                parent.UpdateSubMenuSide(testCase.Side);
                parent.Rebuild([
                    new FloatingActionMenuController.ActionRowItem(new Border(), () => { })
                ]);

                child.Rebuild([
                    new FloatingActionMenuController.ActionRowItem(new Border(), () => { })
                ]);
                parent.ActivateNavigation(0);
                parent.HandleChildHover(child, 0);
                Assert.True(parent.IsNavigationActive);
                Assert.True(child.IsNavigationActive);

                Assert.True(parent.TryHandleMenuKey(
                    testCase.Key,
                    ctrlOverride: testCase.Ctrl,
                    altOverride: false,
                    shiftOverride: false,
                    out _));

                Assert.Null(parent.ActiveChildController);
                Assert.False(child.IsNavigationActive);
                Assert.True(parent.IsNavigationActive);
                Assert.Equal(0, submenuRebuildCount);

                Assert.True(parent.TryHandleMenuKey(
                    testCase.Key,
                    ctrlOverride: testCase.Ctrl,
                    altOverride: false,
                    shiftOverride: false,
                    out _));
                Assert.False(parent.IsNavigationActive);
            }
        });
    }

    [Fact]
    public void Controller_MouseActivatedChild_CtrlHlMovesThreeItemsVertically()
    {
        RunInSta(() =>
        {
            var parentPopup = new WpfPopup { IsOpen = true };
            var childPopup = new WpfPopup { IsOpen = true };
            var parent = new FloatingActionMenuController(parentPopup);
            var child = new FloatingActionMenuController(childPopup);
            parent.ConnectChildController(child, (_, _) => { }, () => { });
            parent.Rebuild([
                new FloatingActionMenuController.ActionRowItem(new Border(), () => { })
            ]);

            child.Rebuild(Enumerable.Range(0, 7)
                .Select(_ => new FloatingActionMenuController.ActionRowItem(
                    new Border(),
                    () => { })));
            parent.ActivateNavigation(0);
            parent.HandleChildHover(child, 3);

            Assert.True(parent.TryHandleMenuKey(
                Win32.VK_H,
                ctrlOverride: true,
                altOverride: false,
                shiftOverride: false,
                out _));
            Assert.Equal(0, child.SelectedIndex);
            Assert.True(child.IsNavigationActive);

            Assert.True(parent.TryHandleMenuKey(
                Win32.VK_L,
                ctrlOverride: true,
                altOverride: false,
                shiftOverride: false,
                out _));
            Assert.Equal(3, child.SelectedIndex);
            Assert.True(child.IsNavigationActive);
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
