using ClipboardManager.Models;
using ClipboardManager.Services;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private const int PageSize = 8;

    private static readonly Win32.LowLevelKeyboardProc s_jumpPickerKbThunk = StaticJumpPickerKeyboardHook;
    private static readonly Win32.LowLevelMouseProc s_jumpPickerMouseThunk = StaticJumpPickerMouseHook;
    private static readonly Win32.WinEventDelegate s_jumpPickerWinEventThunk = StaticJumpPickerWinEventProc;
    private static readonly Win32.WinEventDelegate s_jumpPickerDockWinEventThunk = StaticJumpPickerDockWinEventProc;
    private static readonly Win32.WinEventDelegate s_jumpPickerOwnerDestroyThunk = StaticJumpPickerOwnerDestroyProc;
    private static readonly FileJumpCommitIntentResolver s_commitIntentResolver = new();
    private static IntPtr s_jumpPickerKbHookForNext;
    private static FileDialogJumpPickerWindow? s_jumpPickerKbOwner;
    private static IntPtr s_jumpPickerMouseHookForNext;
    private static FileDialogJumpPickerWindow? s_jumpPickerMouseOwner;
    private static FileDialogJumpPickerWindow? s_jumpPickerWinEventOwner;
    private static FileDialogJumpPickerWindow? s_jumpPickerDockWinEventOwner;
    private static FileDialogJumpPickerWindow? s_jumpPickerOwnerDestroyOwner;

    private IntPtr _fileDialogOwnerHwnd;
    private int _mouseScreenX;
    private int _mouseScreenY;
    private readonly AppSettings _settings;
    private bool _dockBesideDialog;
    private bool _autoForegroundStickyMode;
    private bool _isPresentationWarmUp;
    private readonly List<FileJumpCandidate> _collectorSnapshot = [];
    private bool _isStandaloneMode;
    private IntPtr _standaloneTargetHwnd;
    private Func<string, IntPtr, Task>? _standalonePasteCallback;
    private Func<string, Task>? _dialogCopyCallback;
    private TargetFolderPickerPurpose _purpose;
    private Func<IReadOnlyList<string>, Task>? _targetFolderCallback;
    private IntPtr _ownerFocusHwndBeforePickerActivation;
    private readonly FileJumpDialogNavigationCoordinator _dialogNavigationCoordinator;
    private readonly FileJumpExternalRefreshCoordinator _externalRefreshCoordinator;
    private long _presentationStartedTick = Environment.TickCount64;
    private bool _sessionBound;
    private bool _nativeShellWarmed;
    private bool _nativeSessionInitialized;
    private readonly DataTemplate _fullRowTemplate;
    private bool _deferredPresentationVisualsRestored;
    private bool _deferInitialActionPanel;
    private PanelPresentationTrace? _presentationTrace;
    private readonly FloatingPopupNativeBoundary _auxiliaryPopupBoundary = new();
    private FloatingActionMenuController? _jumpActionMenuController;
    internal FloatingActionMenuController JumpActionMenuController =>
        JumpActionMenuView?.Controller ?? (_jumpActionMenuController ??= new(JumpActionPopup));

    private IntPtr _jumpKeyboardHook;
    private readonly ConsumedKeyReleaseTracker _consumedKeyReleases = new();
    // Set only for the duration of a low-level callback after this visible
    // panel has passed all overlay and foreground ownership gates.
    private bool _jumpHookOwnsCurrentKey;
    private bool _restoreOwnerFocusOnClose;
    private bool _suppressJumpHook;
    private volatile bool _suppressJumpHookForClipboardPopup;
    private volatile bool _suppressJumpHookForExternalLauncher;
    private volatile bool _suppressJumpHookForExplorerQuickFind;
    private volatile bool _suppressJumpHookForTargetFolderPicker;
    private bool _isOurSetWindowPosForPicker;
    private bool _lockJumpPickerNomove;
    private IntPtr _jumpPickerMouseHook;
    private bool _clickReceivedByJumpPicker;
    private bool _suppressDismissForSubDialog;
    private volatile bool _suppressDismissForClipboardPopup;
    private volatile bool _suppressDismissForExternalLauncher;
    private volatile bool _suppressDismissForExplorerQuickFind;
    private volatile bool _suppressDismissForTargetFolderPicker;
    private volatile bool _isPickerReadyForMouseHook;
    private IntPtr _jumpPickerWinEventHook;
    private IntPtr _ownerDestroyHook;

    private DispatcherTimer? _dockFollowTimer;
    private IntPtr _dockOwnerMoveSizeHook;
    private IntPtr _dockOwnerLocationHook;
    private bool _dockOwnerMoveActive;
    private int _dockPopupPhysWidth;
    private int _dockPopupPhysHeight;
    private int _lastDockOwnerLeft = int.MinValue;
    private int _lastDockOwnerTop = int.MinValue;
    private int _lastDockOwnerRight = int.MinValue;
    private int _lastDockOwnerBottom = int.MinValue;
    private int _lastDockActualWidth = int.MinValue;
    private int _lastDockActualHeight = int.MinValue;
    private int _lastAppliedPhysX = int.MinValue;
    private int _lastAppliedPhysY = int.MinValue;
    private DispatcherTimer? _focusRetryTimer;
    private DispatcherTimer? _searchRefreshTimer;
    private int _focusRetryCount;
    private int _perfDockFollowSlowLogCount;
    private int _perfFocusSlowLogCount;
    private int _pendingPhysX;
    private int _pendingPhysY;
    private bool _snappedPhysicalOnce;

    private readonly SearchEditorState _searchEditor = new();
    private readonly SelectionCursorController _selectionCursor = new();
    private FileJumpPickerRow? _selectionOutlineFocusRow;
    private FileJumpPickerRow? _hitFocusRow;
    private FileJumpPickerRow? _hoverFocusRow;
    private string _searchText => _searchEditor.Text;
    private int _searchCaretIndex => _searchEditor.CaretIndex;
    private int _searchSelectionAnchor => _searchEditor.SelectionAnchor;
    private volatile bool _hasSearchText;
    private long _loadedTick;

    private FileJumpPickerFilterMode _filterMode = FileJumpPickerFilterMode.All;
    private int _firstVisibleIndex;
    private readonly List<FileJumpPickerRow> _masterRows = [];
    private readonly BulkObservableCollection<FileJumpPickerRow> _displayRows = [];
    private readonly List<string> _everythingFolderPaths = [];
    private string _everythingPathsValidForQuery = "";
    private int _everythingQueryGen;
    private CancellationTokenSource? _everythingQueryCts;

    public string? SelectedPath { get; private set; }
    public IntPtr OwnerDialogHwnd => _fileDialogOwnerHwnd;
    public bool IsAutoForegroundStickyMode => _autoForegroundStickyMode;
    internal IntPtr NativeHandle => _hwnd;
    internal bool IsTargetFolderMode => _purpose != TargetFolderPickerPurpose.Navigate;
    internal FileJumpPanelOperationKind OperationStateKind => IsTargetFolderMode
        ? FileJumpPanelOperationKind.TargetFolder
        : _autoForegroundStickyMode
            ? FileJumpPanelOperationKind.Automatic
            : FileJumpPanelOperationKind.Manual;
    internal bool CanReceiveSearchPaste => IsLoaded && IsVisible;
    internal bool CanRequestFileTransfer => !IsTargetFolderMode;
    internal bool CanUseMultipleSelection => true;
    internal event Action<ShellFileTransferOperation, IReadOnlyList<string>>? FileTransferRequested;
    internal event Action<string, IntPtr>? ExplorerQuickFindRequested;

    internal IntPtr InteractionTargetHwnd =>
        _standaloneTargetHwnd != IntPtr.Zero && Win32.IsWindow(_standaloneTargetHwnd)
            ? _standaloneTargetHwnd
            : _fileDialogOwnerHwnd != IntPtr.Zero && Win32.IsWindow(_fileDialogOwnerHwnd)
                ? _fileDialogOwnerHwnd
                : Win32.GetForegroundWindow();

    internal void SetClipboardPopupInteraction(bool active)
    {
        _suppressJumpHookForClipboardPopup = active;
        _suppressDismissForClipboardPopup = active;
    }

    internal void SetExternalLauncherInteraction(bool active)
    {
        _suppressJumpHookForExternalLauncher = active;
        _suppressDismissForExternalLauncher = active;
    }

    internal void SetExplorerQuickFindInteraction(bool active)
    {
        _suppressJumpHookForExplorerQuickFind = active;
        _suppressDismissForExplorerQuickFind = active;
    }

    internal bool CanOwnSequentialChildInput() => KeyboardHookShouldObserveForeground();

    internal void SetTargetFolderPickerInteraction(bool active)
    {
        _suppressJumpHookForTargetFolderPicker = active;
        _suppressDismissForTargetFolderPicker = active;
        if (active)
        {
            // FileDialogJumpPickerWindow uses process-wide static native-hook owners.
            // A nested target picker must own them exclusively while the Ctrl+G
            // window remains visible underneath.
            UninstallKeyboardHook();
            UninstallJumpPickerOutsideHooks();
            return;
        }

        if (!IsLoaded || !IsVisible) return;
        InstallKeyboardHook();
        if (!_autoForegroundStickyMode)
            InstallJumpPickerOutsideHooks();
    }

    private bool IsDismissSuppressed =>
        _suppressDismissForSubDialog
        || _suppressDismissForClipboardPopup
        || _suppressDismissForExternalLauncher
        || _suppressDismissForExplorerQuickFind
        || _suppressDismissForTargetFolderPicker;

    private static void PerfLog(string eventName, long elapsedMs, long thresholdMs, string detail = "")
    {
        if (elapsedMs < thresholdMs) return;
        ClipboardDiagnosticsLog.Write(
            string.IsNullOrEmpty(detail)
                ? $"filejump.perf {eventName} elapsedMs={elapsedMs}"
                : $"filejump.perf {eventName} elapsedMs={elapsedMs} {detail}");
    }
}
