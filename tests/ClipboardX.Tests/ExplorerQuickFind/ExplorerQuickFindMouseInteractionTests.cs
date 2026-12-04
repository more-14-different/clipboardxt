using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Controls;
using System.Windows.Input;
using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindMouseInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hover_PreservesSelection_ThenKeyboardTakesBackFocus(bool multiSelect)
    {
        RunInSta(() =>
        {
            var window = new ExplorerQuickFindWindow();
            var items = Enumerable.Range(0, 3).Select(i => new QuickFindResultItem
            {
                FullPath = $@"C:\work\item{i}.txt",
                FileName = $"item{i}.txt",
            }).ToArray();
            window.ResultsList.ItemsSource = items;
            window.ResultsList.SelectedItem = items[0];
            if (multiSelect) window.ResultsList.SelectedItems.Add(items[1]);
            var selection = window.ResultsList.SelectedItems.Cast<object>().ToArray();
            var handler = typeof(ExplorerQuickFindWindow).GetMethod(
                "ResultsListItem_MouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!;
            handler.Invoke(window, new object[]
            {
                new ListBoxItem { DataContext = items[2] },
                new MouseEventArgs(Mouse.PrimaryDevice, 0),
            });

            Assert.Equal(items[2].FullPath, window.GetSelectedFullPath());
            Assert.Equal(selection, window.ResultsList.SelectedItems.Cast<object>().ToArray());

            // Home must reclaim focus even when the first row is already selected
            // and WPF does not raise SelectionChanged.
            window.MoveSelectionToEnd(last: false);
            Assert.Equal(items[0].FullPath, window.GetSelectedFullPath());
            window.MoveSelection(1);
            Assert.Equal(items[1].FullPath, window.GetSelectedFullPath());
        });
    }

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
