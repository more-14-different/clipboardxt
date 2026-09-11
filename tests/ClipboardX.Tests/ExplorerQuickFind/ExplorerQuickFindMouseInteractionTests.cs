using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Controls;
using System.Windows.Input;
using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindMouseInteractionTests
{
    [Fact]
    public void PlainClick_ExplicitPathPickerRequestsSameDefaultOpenAsEnter()
    {
        RunInSta(() =>
        {
            var window = new ExplorerQuickFindWindow();
            window.SetExplicitPathPickerMode(true);
            var result = new QuickFindResultItem
            {
                FullPath = @"C:\work\item.txt",
                FileName = "item.txt",
                RelativePath = "item.txt",
            };
            window.ResultsList.ItemsSource = new[] { result };
            window.ResultsList.SelectedItem = result;

            IReadOnlyList<string>? defaultOpenedPaths = null;
            window.ItemDefaultOpenRequested += paths => defaultOpenedPaths = paths;

            var row = new ListBoxItem { DataContext = result };
            var mouseArgs = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Mouse.PreviewMouseUpEvent,
                Source = row,
            };
            var handler = typeof(ExplorerQuickFindWindow).GetMethod(
                "ResultsList_OnPreviewMouseLeftButtonUp",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(handler);
            handler.Invoke(window, new object[] { window.ResultsList, mouseArgs });

            Assert.Equal(new[] { result.FullPath }, defaultOpenedPaths);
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
