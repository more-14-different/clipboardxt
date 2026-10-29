using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ClipboardManager;
using WpfPopup = System.Windows.Controls.Primitives.Popup;

namespace ClipboardX.Tests.Navigation;

public sealed class FloatingActionMenuPointerReinsertionInteractiveTests
{
    [InteractiveUiFact]
    public void SetItems_ReinsertedCachedRowUnderRealPointer_RestoresPreviewAndSubMenu()
    {
        RunInSta(() =>
        {
            Assert.True(GetCursorPos(out var originalCursor), "Could not read the OS cursor position.");
            var originalForeground = GetForegroundWindow();
            Window? hostWindow = null;
            WpfPopup? popup = null;
            Exception? testError = null;
            var cleanupErrors = new List<Exception>();

            try
            {
                var workArea = SystemParameters.WorkArea;
                var placementTarget = new Border
                {
                    Width = 20,
                    Height = 20,
                    Background = Brushes.Transparent
                };
                hostWindow = new Window
                {
                    Title = "ClipboardX interactive hover-reinsertion test",
                    Width = 420,
                    Height = 180,
                    Left = workArea.Left + Math.Max(40, (workArea.Width - 420) / 2),
                    Top = workArea.Top + Math.Max(40, (workArea.Height - 360) / 2),
                    Content = placementTarget,
                    ShowInTaskbar = false,
                    Topmost = true,
                    WindowStyle = WindowStyle.ToolWindow
                };

                var menu = new FloatingActionMenuView { MinMenuWidth = 280 };
                popup = new WpfPopup
                {
                    AllowsTransparency = true,
                    Placement = PlacementMode.Bottom,
                    PlacementTarget = placementTarget,
                    StaysOpen = true,
                    Child = menu
                };
                menu.BindPopup(popup);

                var items = CreateItems();
                menu.SetItems(items);
                hostWindow.Show();
                hostWindow.Activate();
                popup.IsOpen = true;
                PumpDispatcher();

                var originalRow = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
                var childController = Assert.IsType<FloatingActionMenuController>(
                    menu.Controller?.ChildController);
                var childPopup = childController.MenuPopup;
                Assert.True(originalRow.ActualWidth > 0 && originalRow.ActualHeight > 0);
                var rowCenter = originalRow.PointToScreen(
                    new Point(originalRow.ActualWidth / 2, originalRow.ActualHeight / 2));

                Assert.True(
                    SetCursorPos((int)Math.Round(rowCenter.X), (int)Math.Round(rowCenter.Y)),
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
                Mouse.Synchronize();
                WaitUntil(
                    () => originalRow.IsMouseOver
                          && FloatingActionMenuView.GetIsSelectionPreview(originalRow)
                          && menu.Controller?.IsSubMenuOpen == true
                          && childPopup.IsOpen,
                    "The real OS pointer did not establish the initial hover preview.");
                Assert.True(GetCursorPos(out var cursorBeforeRebuild));

                menu.SetItems(CreateItems());

                var reinsertedRow = Assert.IsType<Border>(menu.ItemsHost.Children[0]);
                Assert.Same(originalRow, reinsertedRow);
                WaitUntil(
                    () => reinsertedRow.IsMouseOver
                          && FloatingActionMenuView.GetIsSelectionPreview(reinsertedRow)
                          && menu.Controller?.IsSubMenuOpen == true
                          && childPopup.IsOpen,
                    "The cached row was reinserted under a stationary pointer without restoring its preview.");
                Assert.Same(childController, menu.Controller!.ChildController);
                Assert.True(GetCursorPos(out var cursorAfterRebuild));
                Assert.Equal(cursorBeforeRebuild.X, cursorAfterRebuild.X);
                Assert.Equal(cursorBeforeRebuild.Y, cursorAfterRebuild.Y);
                Assert.False(menu.Controller!.IsNavigationActive);
                Assert.Equal(0, menu.Controller.SelectedIndex);
            }
            catch (Exception ex)
            {
                testError = ex;
            }
            finally
            {
                TryCleanup(() =>
                {
                    if (popup != null)
                        popup.IsOpen = false;
                }, cleanupErrors);
                TryCleanup(() => hostWindow?.Close(), cleanupErrors);
                TryCleanup(PumpDispatcher, cleanupErrors);
                if (!SetCursorPos(originalCursor.X, originalCursor.Y))
                {
                    cleanupErrors.Add(new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "Could not restore the OS cursor position."));
                }
                if (originalForeground != IntPtr.Zero)
                    SetForegroundWindow(originalForeground);
            }

            if (testError != null)
            {
                if (cleanupErrors.Count > 0)
                {
                    var errors = new List<Exception> { testError };
                    errors.AddRange(cleanupErrors);
                    throw new AggregateException(errors);
                }
                ExceptionDispatchInfo.Capture(testError).Throw();
            }

            if (cleanupErrors.Count > 0)
                throw new AggregateException("Interactive UI cleanup failed.", cleanupErrors);
        });
    }

    private static FloatingActionItem[] CreateItems() =>
    [
        new FloatingActionItem(
            "stable-parent",
            "Stable cached parent",
            subItems:
            [
                new FloatingActionItem("child", "Child action", action: () => { })
            ]),
        new FloatingActionItem("sibling", "Sibling", action: () => { })
    ];

    private static void WaitUntil(Func<bool> predicate, string failureMessage)
    {
        var timeout = Stopwatch.StartNew();
        while (!predicate() && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            PumpDispatcher();
            Thread.Sleep(10);
        }

        Assert.True(predicate(), failureMessage);
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void TryCleanup(Action cleanup, ICollection<Exception> errors)
    {
        try
        {
            cleanup();
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
    }

    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out PointNative point);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PointNative
    {
        public readonly int X;
        public readonly int Y;
    }
}
