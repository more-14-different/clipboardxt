using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using ClipboardManager.Models;

namespace ClipboardManager;

public partial class PopupWindow : FloatingOverlayWindowBase
{
    public PopupWindow()
    {
        InitializeComponent();
        SearchBox.AttachEditor(_searchEditor);
        SearchBox.SearchTextChanged += (sender, text) =>
        {
            SetCurrentValue(HighlightSearchQueryProperty, text.Trim());
            RefreshFilterForSearchInput();
        };
        FileJumpPickerOpenCoordinator? pickerOpen = null;
        pickerOpen = new FileJumpPickerOpenCoordinator(new FileJumpOneShotTimer(), action =>
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                pickerOpen?.Stop();
                return;
            }

            try
            {
                Dispatcher.BeginInvoke(action, DispatcherPriority.Input);
            }
            catch (TaskCanceledException) when (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                pickerOpen?.Stop();
            }
            catch (InvalidOperationException) when (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                pickerOpen?.Stop();
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "Picker open UI post failed: " + ex);
                throw;
            }
        });
        _fileJumpPickerOpen = pickerOpen;
        _fileJumpCandidateCollection = new FileJumpCandidateCollectionCoordinator((phase, action) =>
        {
            try
            {
                var priority = phase == FileJumpCandidateCollectionPhase.Initial
                    ? DispatcherPriority.Input
                    : DispatcherPriority.Normal;
                Dispatcher.BeginInvoke(action, priority);
            }
            catch (TaskCanceledException) when (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                // A dispatcher can reject a late post during normal shutdown.
            }
            catch (InvalidOperationException) when (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            {
                // A dispatcher can reject a late post during normal shutdown.
            }
            catch (Exception ex)
            {
                ShellNavigateLog.Write("filejump", "Candidate collection UI post recovered: " + ex);
            }
        });
        _explorerPathPollCoordinator = new ExplorerPathPollCoordinator(
            new FileJumpRepeatingTimer(),
            new ExplorerPathReadWorker(),
            CanMonitorExplorerPath,
            static hwnd => FileManagerPathCollector.TryGetFolderForWindow(hwnd, fresh: true),
            action => Dispatcher.BeginInvoke(action, DispatcherPriority.Normal),
            OnExplorerPathChanged,
            LogExplorerPathPollTelemetry);
        _explorerNavigationHints = new ExplorerNavigationWinEventHintSource(
            action => Dispatcher.BeginInvoke(action, DispatcherPriority.Background));
        ItemsList.ItemsSource = _displayItems;
        ItemsList.SelectionChanged += ItemsList_SelectionChanged;

        PhraseEditPopup.Opened += (s, e) => _isPhraseEditPopupOpen = true;
        PhraseEditPopup.Closed += (s, e) => { _isPhraseEditPopupOpen = false; QueueContextMenuFollow(); };
        TextEntryEditPopup.Opened += (s, e) => _isTextEntryEditPopupOpen = true;
        TextEntryEditPopup.Closed += (s, e) => { _isTextEntryEditPopupOpen = false; QueueContextMenuFollow(); };
        BatchMenuPopup.Opened += (s, e) => _isBatchMenuPopupOpen = true;
        BatchMenuPopup.Closed += (s, e) => { _isBatchMenuPopupOpen = false; QueueContextMenuFollow(); };
        ContextMenuView.BindPopup(ContextPopup);
        ContextPopup.Opened += (s, e) => _isContextPopupOpen = true;
        ContextPopup.Closed += (s, e) => { _isContextPopupOpen = false; ContextMenuController.DeactivateNavigation(); };

        foreach (var popup in new[]
                 {
                     ShortcutHelpPopup,
                     EntryPreviewPopup,
                     ContextPopup,
                     BatchMenuPopup,
                     PhraseEditPopup,
                     TextEntryEditPopup
                 })
        {
            popup.Opened += (_, _) => _floatingPopupBoundary.Register(popup);
            popup.Closed += (_, _) => _floatingPopupBoundary.Unregister(popup);
        }
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        _clickReceivedByPopup = true;
        base.OnPreviewMouseDown(e);
    }


}
