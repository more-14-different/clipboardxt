using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using ClipboardManager.Services;

namespace ClipboardManager;

/// <summary>
/// 资源管理器内打字触发 Everything 当前文件夹上下文检索。
/// 架构约束：WH_KEYBOARD_LL 回调 < 1ms，所有 COM/UIA/UI 操作走 BeginInvoke。
/// </summary>
public sealed partial class ExplorerQuickFindController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly Func<bool>? _hasOtherClipboardXPanel;
    private readonly Action<ShellFileTransferOperation, IReadOnlyList<string>>? _fileTransferRequested;
    private readonly Func<string, IntPtr, Task>? _standalonePasteRequested;
    private readonly Action<ExplorerQuickFindPasteChord>? _pasteFallbackRequested;
    private readonly uint _htmlClipboardFormat;
    private readonly uint _rtfClipboardFormat;
    private readonly ExplorerQuickFindDataStore _itemData;
    private readonly ConsumedKeyReleaseTracker _consumedKeyReleases = new();
    private ExplorerQuickFindForegroundContext _foregroundContext = ExplorerQuickFindForegroundContext.Empty;
    private IntPtr _hook;
    private IntPtr _foregroundWinEventHook;
    private IntPtr _focusWinEventHook;
    private static readonly Win32.LowLevelKeyboardProc Thunk = StaticHookProc;
    private static readonly Win32.WinEventDelegate ForegroundWinEventThunk = StaticForegroundWinEventProc;
    private static ExplorerQuickFindController? s_owner;

    // ---- 会话状态（仅 Dispatcher 线程读写） ----
    private ExplorerQuickFindWindow? _window;
    private bool _session;
    private IntPtr _sessionExplorerFrame;
    private IntPtr _explicitSessionHostRoot;
    private IntPtr _explicitSessionInteractionTarget;
    private volatile bool _isExplicitSession;
    private bool _sessionIsDesktop;
    private string _sessionFolderPath = "";
    private string _sessionFolderDisplay = "";
    private bool _sessionFolderResolving;
    private ExplorerQuickFindFilterMode _itemFilter;
    private ExplorerQuickFindLocationFilterMode _locationFilter;
    private ExplorerQuickFindItemTypeFilterMode _itemTypeFilter;
    private readonly SearchEditorState _searchEditor = new();
    private string _typing => _searchEditor.Text;
    private int _queryGen;
    private CancellationTokenSource? _queryCts;
    private DispatcherOperation? _windowWarmUpOperation;

    // ---- 钩回调线程快速判断用（原子读写） ----
    private volatile bool _sessionActive;
    private volatile bool _clipboardOverlayActive;
    private volatile bool _targetFolderOverlayActive;
    private volatile bool _externalLauncherOverlayActive;
    private SequentialPanelInputLease? _sequentialParentLease;
    private long _sequentialParentWindow;
    private long _panelTriggerSuppressionUntilTick;
    private long _sessionInitializationDeadlineTick;
    private long _sessionRequestGeneration;
    private long _explicitScopeResolutionGeneration;
    private long _lastRenameF2Tick;
    private long _lastRenameF2Host;
    private volatile uint _modifierLatch;
    private bool _currentFolderTransferActive;

    // ---- 异步初始化期间缓冲（BeginSessionAsync 完成前到达的字符） ----
    private readonly List<char> _pendingChars = new();

    public ExplorerQuickFindController(
        Dispatcher dispatcher,
        AppSettings settings,
        Func<bool>? hasOtherClipboardXPanel = null)
        : this(dispatcher, settings, hasOtherClipboardXPanel, null)
    {
    }

    internal ExplorerQuickFindController(
        Dispatcher dispatcher,
        AppSettings settings,
        Func<bool>? hasOtherClipboardXPanel,
        Action<ShellFileTransferOperation, IReadOnlyList<string>>? fileTransferRequested = null,
        Func<string, IntPtr, Task>? standalonePasteRequested = null,
        Action<ExplorerQuickFindPasteChord>? pasteFallbackRequested = null)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _hasOtherClipboardXPanel = hasOtherClipboardXPanel;
        _fileTransferRequested = fileTransferRequested;
        _standalonePasteRequested = standalonePasteRequested;
        _pasteFallbackRequested = pasteFallbackRequested;
        _htmlClipboardFormat = Win32.RegisterClipboardFormat("HTML Format");
        _rtfClipboardFormat = Win32.RegisterClipboardFormat("Rich Text Format");
        _itemData = new ExplorerQuickFindDataStore();
    }

    internal bool HasVisibleSession => _session && _window?.IsVisible == true;

    internal void SetClipboardOverlayActive(bool active)
    {
        _clipboardOverlayActive = active && HasVisibleSession;
        if (_clipboardOverlayActive)
            StopVerticalNavigationRepeat();
    }

    internal void SetTargetFolderOverlayActive(bool active)
    {
        _targetFolderOverlayActive = active && HasVisibleSession;
        if (_targetFolderOverlayActive)
            StopVerticalNavigationRepeat();
    }

    internal void SetExternalLauncherOverlayActive(bool active)
    {
        _externalLauncherOverlayActive = active;
        if (_externalLauncherOverlayActive)
            StopVerticalNavigationRepeat();
    }

    internal bool TryInsertClipboardText(string text)
    {
        if (!_clipboardOverlayActive || !HasVisibleSession || string.IsNullOrEmpty(text))
            return false;
        if (!_searchEditor.InsertPastedText(text))
            return false;
        RefreshAfterSearchTextEdit();
        return true;
    }

    internal bool TryInsertExternalLauncherText(string text)
    {
        if (!_externalLauncherOverlayActive || !HasVisibleSession || string.IsNullOrEmpty(text))
            return false;
        if (!_searchEditor.InsertPastedText(text))
            return false;
        RefreshAfterSearchTextEdit();
        return true;
    }

    internal bool TryQueueTextPasteSession(string text, IntPtr interactionTarget)
    {
        if (!_dispatcher.CheckAccess())
            return false;
        if (!_settings.ExplorerEverythingQuickFindEnabled || string.IsNullOrEmpty(text))
            return false;
        if (_sessionActive || _session)
            return false;

        var foreground = ReadForegroundContext();
        if (!foreground.CanStartSession || !MatchesInteractionTarget(foreground, interactionTarget))
            return false;

        var isDesktop = foreground.IsDesktop;
        var frame = isDesktop ? foreground.ForegroundHwnd : foreground.ExplorerFrame;
        if (!QuickCheckFocusAcceptsTextPaste(frame)
            || ExplorerQuickFindRenamePolicy.ShouldSuppressStart(
                new IntPtr(Interlocked.Read(ref _lastRenameF2Host)),
                Interlocked.Read(ref _lastRenameF2Tick),
                frame,
                Environment.TickCount64))
        {
            return false;
        }

        var sessionGeneration = ClaimSessionInitialization(frame);
        if (ExplorerQuickFindPasteStartupPolicy.ShouldOpenExplicitPanel(isDesktop))
        {
            _dispatcher.BeginInvoke(
                () => OpenScopedFolder(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    interactionTarget,
                    initialText: text),
                DispatcherPriority.ContextIdle);
        }
        else
        {
            _dispatcher.BeginInvoke(
                () => BeginSessionAsync(frame, text, isDesktop, sessionGeneration),
                DispatcherPriority.ContextIdle);
        }
        return true;
    }

    private static bool MatchesInteractionTarget(
        ExplorerQuickFindForegroundContext foreground,
        IntPtr interactionTarget)
    {
        if (interactionTarget == IntPtr.Zero || !Win32.IsWindow(interactionTarget))
            return false;
        var targetRoot = Win32.GetAncestor(interactionTarget, Win32.GA_ROOT);
        if (targetRoot == IntPtr.Zero) targetRoot = interactionTarget;
        return targetRoot == foreground.ForegroundRoot
            || interactionTarget == foreground.ForegroundHwnd;
    }

    private long ClaimSessionInitialization(IntPtr frame)
    {
        var sessionGeneration = Interlocked.Increment(ref _sessionRequestGeneration);
        _sessionActive = true;
        _sessionExplorerFrame = frame;
        Volatile.Write(
            ref _sessionInitializationDeadlineTick,
            Environment.TickCount64 + 2_000);
        return sessionGeneration;
    }

    private bool HasClipboardTextFormat() =>
        Win32.IsClipboardFormatAvailable(Win32.CF_UNICODETEXT)
        || Win32.IsClipboardFormatAvailable(Win32.CF_TEXT)
        || (_htmlClipboardFormat != 0
            && Win32.IsClipboardFormatAvailable(_htmlClipboardFormat))
        || (_rtfClipboardFormat != 0
            && Win32.IsClipboardFormatAvailable(_rtfClipboardFormat));

    public void Start()
    {
        if (!_settings.ExplorerEverythingQuickFindEnabled) return;

        var attempted = false;
        var error = 0;
        InvokeOnHookThread(() =>
        {
            if (_hook != IntPtr.Zero) return;

            attempted = true;
            s_owner = this;
            RefreshForegroundContext(Win32.GetForegroundWindow());
            _foregroundWinEventHook = Win32.SetWinEventHook(
                Win32.EVENT_SYSTEM_FOREGROUND,
                Win32.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                ForegroundWinEventThunk,
                0,
                0,
                Win32.WINEVENT_OUTOFCONTEXT);
            _focusWinEventHook = Win32.SetWinEventHook(
                Win32.EVENT_OBJECT_FOCUS,
                Win32.EVENT_OBJECT_FOCUS,
                IntPtr.Zero,
                ForegroundWinEventThunk,
                0,
                0,
                Win32.WINEVENT_OUTOFCONTEXT);
            if (_foregroundWinEventHook == IntPtr.Zero || _focusWinEventHook == IntPtr.Zero)
            {
                error = Marshal.GetLastWin32Error();
                if (_focusWinEventHook != IntPtr.Zero)
                    Win32.UnhookWinEvent(_focusWinEventHook);
                if (_foregroundWinEventHook != IntPtr.Zero)
                    Win32.UnhookWinEvent(_foregroundWinEventHook);
                _focusWinEventHook = IntPtr.Zero;
                _foregroundWinEventHook = IntPtr.Zero;
                if (s_owner == this) s_owner = null;
                return;
            }
            _hook = Win32.SetWindowsHookEx(
                Win32.WH_KEYBOARD_LL,
                Thunk,
                Win32.GetModuleHandle(null),
                0);
            if (_hook == IntPtr.Zero)
            {
                error = Marshal.GetLastWin32Error();
                if (_focusWinEventHook != IntPtr.Zero)
                    Win32.UnhookWinEvent(_focusWinEventHook);
                if (_foregroundWinEventHook != IntPtr.Zero)
                    Win32.UnhookWinEvent(_foregroundWinEventHook);
                _focusWinEventHook = IntPtr.Zero;
                _foregroundWinEventHook = IntPtr.Zero;
                if (s_owner == this) s_owner = null;
            }
        });

        if (!attempted) return;
        if (error != 0)
        {
            LogDiag($"SetWindowsHookEx(WH_KEYBOARD_LL) 失败，Win32={error}");
            TryAppendLog($"键盘钩安装失败 Win32={error}");
            return;
        }

        LogDiag("SetWindowsHookEx(WH_KEYBOARD_LL) 成功（专用钩子线程）");
        TryAppendLog("键盘钩已安装（专用钩子线程）");
        ScheduleWindowWarmUp();
    }

    /// <summary>
    /// Reclaims the head of the low-level keyboard-hook chain for a newly visible
    /// no-activate Quick Find session. Other keyboard tools can install hooks after
    /// ClipboardX starts; replacing this hook at session publication prevents those
    /// older owners from forwarding arrow keys to the focused window underneath.
    /// </summary>
    private bool ReinstallKeyboardHookForSessionInput()
    {
        var error = 0;
        var unhookError = 0;
        InvokeOnHookThread(() =>
        {
            // Install first so a transient SetWindowsHookEx failure leaves the
            // existing hook in place. This dispatcher owns the hook callbacks,
            // therefore no callback can run between installation and replacement.
            var replacement = Win32.SetWindowsHookEx(
                Win32.WH_KEYBOARD_LL,
                Thunk,
                Win32.GetModuleHandle(null),
                0);
            if (replacement == IntPtr.Zero)
            {
                error = Marshal.GetLastWin32Error();
                return;
            }

            var previous = _hook;
            _hook = replacement;
            if (previous != IntPtr.Zero
                && !Win32.UnhookWindowsHookEx(previous))
            {
                unhookError = Marshal.GetLastWin32Error();
            }
        });

        if (error != 0)
        {
            LogDiag($"Quick Find 会话键盘钩重装失败 Win32={error}");
            TryAppendLog($"会话键盘钩重装失败 Win32={error}");
            return false;
        }

        if (unhookError != 0)
            LogDiag($"Quick Find 旧键盘钩卸载失败 Win32={unhookError}");
        return true;
    }

    public void Dispose()
    {
        _windowWarmUpOperation?.Abort();
        _windowWarmUpOperation = null;
        var unhookError = 0;
        InvokeOnHookThread(() =>
        {
            if (_hook != IntPtr.Zero
                && !Win32.UnhookWindowsHookEx(_hook))
            {
                unhookError = Marshal.GetLastWin32Error();
            }
            if (_focusWinEventHook != IntPtr.Zero)
                Win32.UnhookWinEvent(_focusWinEventHook);
            if (_foregroundWinEventHook != IntPtr.Zero)
                Win32.UnhookWinEvent(_foregroundWinEventHook);
            _hook = IntPtr.Zero;
            _focusWinEventHook = IntPtr.Zero;
            _foregroundWinEventHook = IntPtr.Zero;
            if (s_owner == this) s_owner = null;
        });
        _consumedKeyReleases.Clear();
        Volatile.Write(ref _foregroundContext, ExplorerQuickFindForegroundContext.Empty);

        if (unhookError != 0)
        {
            LogDiag($"UnhookWindowsHookEx(WH_KEYBOARD_LL) 失败，Win32={unhookError}");
            TryAppendLog($"键盘钩卸载失败 Win32={unhookError}");
        }

        _queryCts?.Cancel();

        void Cleanup()
        {
            ResetSessionState();
            if (_window != null)
            {
                var w = _window;
                _window = null;
                w.UserClosed -= OnWindowClosed;
                w.ItemDefaultOpenRequested -= OnItemDefaultOpenRequested;
                w.ItemAdministratorOpenRequested -= OnItemAdministratorOpenRequested;
                w.ItemRevealRequested -= OnItemRevealRequested;
                w.FavoriteToggleRequested -= OnFavoriteToggleRequested;
                w.RecentRemoveRequested -= OnRecentRemoveRequested;
                w.FileTagsChangedRequested -= OnFileTagsChangedRequested;
                w.FileTransferRequested -= OnFileTransferRequested;
                w.ItemActionRequested -= OnItemActionRequested;
                w.OpenGhosttyRequested -= OnOpenGhosttyRequested;
                w.OpenGhosttyAdminRequested -= OnOpenGhosttyAdminRequested;
                w.OpenWindowsTerminalRequested -= OnOpenWindowsTerminalRequested;
                w.OpenWindowsTerminalAdminRequested -= OnOpenWindowsTerminalAdminRequested;
                w.OpenRioRequested -= OnOpenRioRequested;
                w.OpenRioAdminRequested -= OnOpenRioAdminRequested;
                w.OpenHelixRequested -= OnOpenHelixRequested;
                w.OpenZedRequested -= OnOpenZedRequested;
                w.OpenCodexResumeRequested -= OnOpenCodexResumeRequested;
                w.OpenCodexResumeAdminRequested -= OnOpenCodexResumeAdminRequested;
                w.OpenAgyRequested -= OnOpenAgyRequested;
                w.OpenAgyAdminRequested -= OnOpenAgyAdminRequested;
                w.FilterModeChanged -= OnFilterModeChanged;
                try { w.Close(); } catch { }
            }
        }

        if (_dispatcher.CheckAccess())
            Cleanup();
        else
            _dispatcher.Invoke(Cleanup);
    }

    private static void InvokeOnHookThread(Action action)
    {
        var dispatcher = GlobalHookDispatcher.Dispatcher;
        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.Invoke(action);
    }

}
