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

            // 按向右方向键进入二级菜单：
            // 依据需求(d)：当左右方向键从一级菜单划至二级菜单时，为节省按键，直接跳过默认 item，选中其下一个 item (index 1)！
            Assert.True(l1Controller.TryHandleMenuKey(Win32.VK_RIGHT, out _));
            Assert.True(l2Controller.IsNavigationActive);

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
