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
