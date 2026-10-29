using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ClipboardManager;
using WpfPopup = System.Windows.Controls.Primitives.Popup;

namespace ClipboardX.Tests.Navigation;

public sealed class FloatingActionMenuControllerTests
{
    [Fact]
    public void NavigationSelection_UsesActiveSelectionStateOnlyWhileMenuIsActive()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var firstRow = new Border();
            var secondRow = new Border();

            controller.Rebuild([
                (firstRow, () => { }),
                (secondRow, () => { })
            ]);
            popup.IsOpen = true;

            Assert.True(controller.ActivateNavigation(0));
            Assert.True(FloatingActionMenuView.GetIsActiveSelection(firstRow));
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(secondRow));

            controller.MoveHighlight(1);
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(firstRow));
            Assert.True(FloatingActionMenuView.GetIsActiveSelection(secondRow));

            controller.DeactivateNavigation();
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(firstRow));
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(secondRow));
        });
    }

    [Fact]
    public void DirectionHelpers_ReflectConfiguredPopupSide()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);

            // Default is Right
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            Assert.True(controller.IsKeyMovingTowardMenu(Win32.VK_RIGHT));
            Assert.False(controller.IsKeyMovingTowardMenu(Win32.VK_LEFT));
            Assert.True(controller.IsKeyMovingTowardMain(Win32.VK_LEFT));
            Assert.False(controller.IsKeyMovingTowardMain(Win32.VK_RIGHT));

            // Change to Left
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            Assert.True(controller.IsKeyMovingTowardMenu(Win32.VK_LEFT));
            Assert.False(controller.IsKeyMovingTowardMenu(Win32.VK_RIGHT));
            Assert.True(controller.IsKeyMovingTowardMain(Win32.VK_RIGHT));
            Assert.False(controller.IsKeyMovingTowardMain(Win32.VK_LEFT));
        });
    }

    [Fact]
    public void CanActivateFromMain_RespectsOpenStateItemsAndSearchEditor()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var border = new Border();
            controller.Rebuild([(border, () => { })]);
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            // When popup is closed, cannot activate
            popup.IsOpen = false;
            Assert.False(controller.CanActivateFromMain(Win32.VK_RIGHT, null));

            // Open popup
            popup.IsOpen = true;
            // Wrong direction (Left when menu is on Right) -> false
            Assert.False(controller.CanActivateFromMain(Win32.VK_LEFT, null));
            // Correct direction (Right) with empty or null editor -> true
            Assert.True(controller.CanActivateFromMain(Win32.VK_RIGHT, null));

            var editor = new SearchEditorState();
            Assert.True(controller.CanActivateFromMain(Win32.VK_RIGHT, editor));

            // With text "abc", caret at 0 -> not at right boundary
            editor.Insert('a');
            editor.Insert('b');
            editor.Insert('c');
            editor.MoveCaret(1, extendSelection: false);
            Assert.False(controller.CanActivateFromMain(Win32.VK_RIGHT, editor));

            // Move caret to end (index 3) -> can activate right
            editor.MoveCaret(3, extendSelection: false);
            Assert.True(controller.CanActivateFromMain(Win32.VK_RIGHT, editor));

            // With selection active -> cannot activate (arrow should collapse selection)
            editor.MoveCaret(1, extendSelection: true);
            Assert.False(controller.CanActivateFromMain(Win32.VK_RIGHT, editor));
        });
    }

    [Fact]
    public void HookThreadPredicates_DoNotReadPopupDependencyProperties()
    {
        FloatingActionMenuController? controller = null;
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            controller = new FloatingActionMenuController(popup);
            controller.Rebuild([(new Border(), () => { })]);
        });

        Assert.NotNull(controller);
        var exception = Record.Exception(() =>
        {
            Assert.False(controller.CanActivateFromMain(Win32.VK_RIGHT, null));
            Assert.False(controller.CanActivateFromMainDirect(
                FloatingItemPopupPlacementCalculator.PopupSide.Right));
        });

        Assert.Null(exception);
    }

    [Fact]
    public void TryHandleMenuKey_NavigatesExecutesAndDeactivates()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var executedFirst = false;
            var executedSecond = false;
            var border1 = new Border();
            var border2 = new Border();

            controller.Rebuild([
                (border1, () => executedFirst = true),
                (border2, () => executedSecond = true),
            ]);
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            popup.IsOpen = true;

            // Inactive initially
            Assert.False(controller.TryHandleMenuKey(Win32.VK_RETURN, out _));

            // Activate
            Assert.True(controller.ActivateNavigation(0));
            Assert.True(controller.IsNavigationActive);

            // Down arrow moves selection to second item
            Assert.True(controller.TryHandleMenuKey(Win32.VK_DOWN, out _));

            // Return executes second item
            Assert.True(controller.TryHandleMenuKey(Win32.VK_RETURN, out _));
            Assert.True(executedSecond);
            Assert.False(executedFirst);

            // Left arrow (opposite direction of Right menu) exits back to main panel
            Assert.True(controller.TryHandleMenuKey(Win32.VK_LEFT, out _));
            Assert.False(controller.IsNavigationActive);

            // Reactivate and test Escape
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);
            Assert.True(controller.TryHandleMenuKey(Win32.VK_ESCAPE, out _));
            Assert.False(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void ResolveMovementSide_ResolvesOnlyArrowsAndCtrlUO()
    {
        // Unmodified arrow keys
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left,
            FloatingActionMenuController.ResolveMovementSide(Win32.VK_LEFT, ctrl: false, alt: false, shift: false));
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right,
            FloatingActionMenuController.ResolveMovementSide(Win32.VK_RIGHT, ctrl: false, alt: false, shift: false));

        // Ctrl + U / O
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Left,
            FloatingActionMenuController.ResolveMovementSide(Win32.VK_U, ctrl: true, alt: false, shift: false));
        Assert.Equal(FloatingItemPopupPlacementCalculator.PopupSide.Right,
            FloatingActionMenuController.ResolveMovementSide(Win32.VK_O, ctrl: true, alt: false, shift: false));

        // Ctrl + H / L belong to vertical item navigation, not cross-level movement.
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(
            Win32.VK_H, ctrl: true, alt: false, shift: false));
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(
            Win32.VK_L, ctrl: true, alt: false, shift: false));

        // Arrow keys with modifiers are ignored
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(Win32.VK_LEFT, ctrl: true, alt: false, shift: false));
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(Win32.VK_RIGHT, ctrl: false, alt: true, shift: false));

        // Ctrl+U/O with Alt or Shift are ignored
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(Win32.VK_U, ctrl: true, alt: true, shift: false));
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(Win32.VK_O, ctrl: true, alt: false, shift: true));

        // Other keys with Ctrl are ignored
        Assert.Null(FloatingActionMenuController.ResolveMovementSide(Win32.VK_A, ctrl: true, alt: false, shift: false));
    }

    [Fact]
    public void TryHandleMenuKey_CtrlHjklUsesMainPanelVerticalDeltas()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            controller.Rebuild([
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { })
            ]);
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            controller.ActivateNavigation(3);

            Assert.True(controller.TryHandleMenuKey(
                Win32.VK_H, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.Equal(0, controller.SelectedIndex);

            Assert.True(controller.TryHandleMenuKey(
                Win32.VK_J, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.Equal(1, controller.SelectedIndex);

            Assert.True(controller.TryHandleMenuKey(
                Win32.VK_K, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.Equal(0, controller.SelectedIndex);

            Assert.True(controller.TryHandleMenuKey(
                Win32.VK_L, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.Equal(3, controller.SelectedIndex);
            Assert.True(controller.IsNavigationActive);
        });
    }

    [Fact]
    public void MouseHoveredFirstLevelItem_PreviewsWithoutTakingKeyboardNavigation()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            controller.Rebuild([
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { })
            ]);
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);

            controller.HandleItemHover(4);

            Assert.False(controller.IsNavigationActive);
            Assert.Equal(4, controller.SelectedIndex);
        });
    }

    [Fact]
    public void MouseHoveredFirstLevelItem_MovesCursorWhenNavigationWasExplicitlyActivated()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            controller.Rebuild([
                (new Border(), () => { }),
                (new Border(), () => { }),
                (new Border(), () => { })
            ]);

            controller.ActivateNavigation(0);
            controller.HandleItemHover(2);

            Assert.True(controller.IsNavigationActive);
            Assert.Equal(2, controller.SelectedIndex);
        });
    }

    [Fact]
    public void Rebuild_AlreadyHoveredCachedRow_RestoresPassivePreviewAndSubMenu()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var childPopup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var child = new FloatingActionMenuController(childPopup);
            Border? shownForRow = null;
            controller.ConnectChildController(
                child,
                (row, _) => shownForRow = row,
                () => shownForRow = null);

            var firstRow = new Border();
            var hoveredRow = new Border();
            controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(firstRow, () => { }),
                new FloatingActionMenuController.ActionRowItem(
                    hoveredRow,
                    () => { },
                    [new FloatingActionItem("child", "Child")])
            ], row => ReferenceEquals(row, hoveredRow));

            Assert.False(controller.IsNavigationActive);
            Assert.Equal(1, controller.SelectedIndex);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(hoveredRow));
            Assert.Same(hoveredRow, shownForRow);
        });
    }

    [Fact]
    public void Rebuild_SameHoveredCachedRowTwice_KeepsPassivePreviewAndSubMenu()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            var child = new FloatingActionMenuController(new WpfPopup());
            Border? shownForRow = null;
            var showCount = 0;
            controller.ConnectChildController(
                child,
                (row, _) =>
                {
                    shownForRow = row;
                    showCount++;
                },
                () => shownForRow = null);

            var hoveredRow = new Border();
            var items = new[]
            {
                new FloatingActionMenuController.ActionRowItem(
                    hoveredRow,
                    () => { },
                    [new FloatingActionItem("child", "Child")])
            };
            bool IsHovered(Border row) => ReferenceEquals(row, hoveredRow);

            controller.Rebuild(items, IsHovered);

            Assert.False(controller.IsNavigationActive);
            Assert.Equal(0, controller.SelectedIndex);
            Assert.True(controller.IsSubMenuOpen);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(hoveredRow));
            Assert.Same(hoveredRow, shownForRow);
            Assert.Equal(1, showCount);

            controller.Rebuild(items, IsHovered);

            Assert.False(controller.IsNavigationActive);
            Assert.Equal(0, controller.SelectedIndex);
            Assert.True(controller.IsSubMenuOpen);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(hoveredRow));
            Assert.Same(hoveredRow, shownForRow);
            Assert.Equal(2, showCount);
        });
    }

    [Fact]
    public void Rebuild_HoveredRowThenNoHover_ClearsPassivePreviewAndSubMenu()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            var child = new FloatingActionMenuController(new WpfPopup());
            Border? shownForRow = null;
            var closeCount = 0;
            controller.ConnectChildController(
                child,
                (row, _) => shownForRow = row,
                () =>
                {
                    shownForRow = null;
                    closeCount++;
                });

            var hoveredRow = new Border();
            var items = new[]
            {
                new FloatingActionMenuController.ActionRowItem(
                    hoveredRow,
                    () => { },
                    [new FloatingActionItem("child", "Child")])
            };

            controller.Rebuild(items, row => ReferenceEquals(row, hoveredRow));

            Assert.False(controller.IsNavigationActive);
            Assert.True(controller.IsSubMenuOpen);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(hoveredRow));
            Assert.Same(hoveredRow, shownForRow);

            controller.Rebuild(items, _ => false);

            Assert.False(controller.IsNavigationActive);
            Assert.False(controller.IsSubMenuOpen);
            Assert.False(FloatingActionMenuView.GetIsSelectionPreview(hoveredRow));
            Assert.Null(shownForRow);
            Assert.Equal(1, closeCount);
        });
    }

    [Fact]
    public void Rebuild_AlreadyHoveredCachedRow_MovesExplicitKeyboardSelection()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            var firstRow = new Border();
            var hoveredRow = new Border();
            var items = new[]
            {
                new FloatingActionMenuController.ActionRowItem(firstRow, () => { }),
                new FloatingActionMenuController.ActionRowItem(hoveredRow, () => { })
            };

            controller.Rebuild(items);
            controller.ActivateNavigation(0);
            controller.Rebuild(items, row => ReferenceEquals(row, hoveredRow));

            Assert.True(controller.IsNavigationActive);
            Assert.Equal(1, controller.SelectedIndex);
            Assert.False(FloatingActionMenuView.GetIsActiveSelection(firstRow));
            Assert.True(FloatingActionMenuView.GetIsActiveSelection(hoveredRow));
        });
    }

    [Fact]
    public void Rebuild_MultipleHoveredRows_UsesFirstEnabledNavigationRow()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            var firstHoveredRow = new Border();
            var secondHoveredRow = new Border();
            controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(firstHoveredRow, () => { }),
                new FloatingActionMenuController.ActionRowItem(secondHoveredRow, () => { })
            ], row => ReferenceEquals(row, firstHoveredRow)
                      || ReferenceEquals(row, secondHoveredRow));

            Assert.Equal(0, controller.SelectedIndex);
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(firstHoveredRow));
            Assert.False(FloatingActionMenuView.GetIsSelectionPreview(secondHoveredRow));
        });
    }

    [Fact]
    public void Rebuild_DisabledHoveredRow_IsIgnoredForEnabledHoveredRow()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup { IsOpen = true };
            var controller = new FloatingActionMenuController(popup);
            var disabledHoveredRow = new Border { IsEnabled = false };
            var enabledHoveredRow = new Border();
            controller.Rebuild([
                new FloatingActionMenuController.ActionRowItem(disabledHoveredRow, () => { }),
                new FloatingActionMenuController.ActionRowItem(enabledHoveredRow, () => { })
            ], row => ReferenceEquals(row, disabledHoveredRow)
                      || ReferenceEquals(row, enabledHoveredRow));

            Assert.Equal(0, controller.SelectedIndex);
            Assert.False(FloatingActionMenuView.GetIsSelectionPreview(disabledHoveredRow));
            Assert.True(FloatingActionMenuView.GetIsSelectionPreview(enabledHoveredRow));
        });
    }

    [Fact]
    public void CanActivateFromMainDirect_BypassesSearchEditorCaret()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var border = new Border();
            controller.Rebuild([(border, () => { })]);
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);

            // Closed popup cannot activate
            popup.IsOpen = false;
            Assert.False(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));

            popup.IsOpen = true;
            // Matches Left side directly
            Assert.True(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));
            // Does not match Right side
            Assert.False(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Right));

            // Switch to Right side
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            Assert.False(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Left));
            Assert.True(controller.CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide.Right));
        });
    }

    [Fact]
    public void TryHandleMenuKey_CtrlUO_ExitsToMainPanelSymmetrically()
    {
        RunInSta(() =>
        {
            var popup = new WpfPopup();
            var controller = new FloatingActionMenuController(popup);
            var border = new Border();
            controller.Rebuild([(border, () => { })]);
            popup.IsOpen = true;

            // Scenario 1: Menu on Right -> Ctrl+U (Left) exits toward Main
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Right);
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // Ctrl+O (Right, not toward main and no submenu) stays active
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsNavigationActive);

            // Ctrl+U (Left, toward main) deactivates navigation
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);

            // Scenario 2: Menu on Left -> Ctrl+O (Right) exits toward Main
            controller.UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide.Left);
            controller.ActivateNavigation(0);
            Assert.True(controller.IsNavigationActive);

            // Ctrl+U (Left, not toward main and no submenu) stays active
            Assert.True(controller.TryHandleMenuKey(Win32.VK_U, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.True(controller.IsNavigationActive);

            // Ctrl+O (Right, toward main) deactivates navigation
            Assert.True(controller.TryHandleMenuKey(Win32.VK_O, ctrlOverride: true, altOverride: false, shiftOverride: false, out _));
            Assert.False(controller.IsNavigationActive);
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
