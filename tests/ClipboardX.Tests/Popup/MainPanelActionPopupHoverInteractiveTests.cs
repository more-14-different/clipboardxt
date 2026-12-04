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
using ClipboardX.Tests.Navigation;
using WpfPopup = System.Windows.Controls.Primitives.Popup;

namespace ClipboardX.Tests.Popup;

[Collection(InteractiveUiTestCollection.Name)]
public sealed class MainPanelActionPopupHoverInteractiveTests
{
    [InteractiveUiFact]
    public void RealPointer_CrossingMainRowsMovesWholeActionPopupVertically()
    {
        RunInSta(() =>
        {
            Assert.True(GetCursorPos(out var originalCursor));
            Window? window = null;
            WpfPopup? actionsPopup = null;

            try
            {
                var workArea = SystemParameters.WorkArea;
                var list = new ListBox
                {
                    Background = Brushes.DimGray,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4),
                    ItemsSource = new[] { "row 1", "row 2", "row 3", "row 4" }
                };
                var itemStyle = new Style(typeof(ListBoxItem));
                itemStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty, 44d));
                itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8)));
                list.ItemContainerStyle = itemStyle;

                var host = new Border
                {
                    Width = 360,
                    Height = 210,
                    Background = Brushes.Black,
                    Child = list
                };
                window = new Window
                {
                    Title = "ClipboardX main-panel hover positioning test",
                    Width = 360,
                    Height = 210,
                    Left = workArea.Left + Math.Max(40, (workArea.Width - 700) / 2),
                    Top = workArea.Bottom - 250,
                    Content = host,
                    ShowInTaskbar = false,
                    Topmost = true,
                    WindowStyle = WindowStyle.ToolWindow,
                    ResizeMode = ResizeMode.NoResize
                };
                actionsPopup = new WpfPopup
                {
                    AllowsTransparency = true,
                    StaysOpen = true,
                    Child = new Border
                    {
                        Width = 260,
                        // Keep both anchors in the bottom-aligned region so the
                        // test does not cross the head/tail alignment threshold.
                        Height = 300,
                        Background = Brushes.DarkSlateGray
                    }
                };

                window.Show();
                window.Activate();
                PumpDispatcher();

                var rows = Enumerable.Range(0, 4)
                    .Select(index => Assert.IsType<ListBoxItem>(
                        list.ItemContainerGenerator.ContainerFromIndex(index)))
                    .ToArray();
                foreach (var row in rows)
                {
                    row.MouseEnter += (_, _) => FloatingItemPopupPositioner.PositionAndShow(
                        row,
                        host,
                        actionsPopup,
                        detailsPopup: null,
                        detailsVisible: false,
                        gap: 8);
                }

                MovePointerTo(rows[0]);
                WaitUntil(() => rows[0].IsMouseOver && actionsPopup.IsOpen);
                var firstTop = GetPopupTop(actionsPopup);

                MovePointerTo(rows[2]);
                WaitUntil(() => rows[2].IsMouseOver);
                var secondTop = GetPopupTop(actionsPopup);

                var rowDelta = rows[2].PointToScreen(new Point()).Y
                    - rows[0].PointToScreen(new Point()).Y;
                Assert.InRange(secondTop - firstTop, rowDelta - 2, rowDelta + 2);
            }
            finally
            {
                if (actionsPopup != null)
                    actionsPopup.IsOpen = false;
                window?.Close();
                PumpDispatcher();
                SetCursorPos(originalCursor.X, originalCursor.Y);
            }
        });
    }

    private static void MovePointerTo(FrameworkElement element)
    {
        var center = element.PointToScreen(
            new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        Assert.True(
            SetCursorPos((int)Math.Round(center.X), (int)Math.Round(center.Y)),
            new Win32Exception(Marshal.GetLastWin32Error()).Message);
        Mouse.Synchronize();
    }

    private static double GetPopupTop(WpfPopup popup) =>
        Assert.IsAssignableFrom<Visual>(popup.Child).PointToScreen(new Point(0, 0)).Y;

    private static void WaitUntil(Func<bool> predicate)
    {
        var timeout = Stopwatch.StartNew();
        while (!predicate() && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            PumpDispatcher();
            Thread.Sleep(10);
        }
        Assert.True(predicate());
        PumpDispatcher();
    }

    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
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
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint
    {
        internal readonly int X;
        internal readonly int Y;
    }
}
