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
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private const int HotkeyId = 9001;
    private const int HotkeyJumpLastFolderId = 9002;
    private const int HotkeyExplorerCopyToId = 9003;
    private const int HotkeyExplorerMoveToId = 9004;
    private const int HotkeyExplorerQuickFindId = 9005;
    private static readonly bool EnableExternalClipboardProviderForAltV = true;

    private readonly List<ClipboardEntry> _allItems = new();
    private readonly BulkObservableCollection<ClipboardEntry> _displayItems = new();
    private readonly ClipboardManager.Services.ClipboardSourceTracker _sourceTracker = new();

    /// <summary>FIFO/LIFO 下：多选 Enter 入队、新复制可自动入队；出队后条目不占批量角标，回到底部列表排序。</summary>
    private readonly BatchPasteQueueController _batchQueue = new();
    private readonly BatchPasteModeController _batchPasteMode = new();
#if CLIPX_CLIPBOARD
    private AltVClipboardProvider.Session? _batchQueueProviderSession;
    private readonly BatchPasteCompletionController _batchPasteCompletion = new();
    /// <summary>序列化「队列队首 → 剪贴板」写入，避免与监控钩交错或多路 TryPush 争用 OpenClipboard。</summary>
    private readonly SemaphoreSlim _queueClipboardPushLock = new(1, 1);
#endif
    private readonly SelectionCursorController _selectionCursor = new();
    private ClipboardEntry? _keyboardPointFocusEntry;
    private ClipboardEntry? _selectionOutlineFocusEntry;
    private readonly CyclicMenuNavigator<(Border Row, Action Activate)> _batchMenuNav = new();

    private IntPtr _hwnd;
    private IntPtr _targetWindow;
    private IntPtr _keyboardHook;
    private long _keyboardHookForwardCount;
    private IntPtr _mouseHook;
    private IntPtr _winEventHook;
    private IntPtr _winEventHookFocus;

    /// <summary>
    /// WH_KEYBOARD_LL / WH_MOUSE_LL 回调由 user32 保存函数指针；Unhook 后仍可能再触发一两次。
    /// 若此时实例字段上的委托已被置 null，CLR 可能已回收闭环委托，导致「callback on garbage collected delegate」崩溃。
    /// 使用进程内长期存活的静态委托 + 当前拥有者指针，避免 lpfn 被回收。
    /// </summary>
    private static readonly Win32.LowLevelKeyboardProc s_popupKeyboardHookThunk = StaticKeyboardHookProc;
    private static readonly Win32.LowLevelMouseProc s_popupMouseHookThunk = StaticMouseHookProc;
    private static IntPtr s_popupKeyboardHookForNext;
    private static PopupWindow? s_popupKeyboardHookOwner;
    private static IntPtr s_popupMouseHookForNext;
    private static PopupWindow? s_popupMouseHookOwner;

    /// <summary>「点击对话框自动跳转首条路径」专用鼠标钩，与剪贴板弹窗钩分离以便弹窗关闭后仍可监听。</summary>
    private static readonly Win32.LowLevelMouseProc s_fileJumpAutoMouseThunk = StaticFileJumpAutoMouseProc;
    private static IntPtr s_fileJumpAutoMouseHookForNext;
    private static PopupWindow? s_fileJumpAutoMouseOwner;

#if CLIPX_FILEJUMP
    /// <summary>在系统「确定/保存/打开」等主按钮上点击时记录当前文件夹；与弹窗、首点自动跳转钩独立。</summary>
    private static readonly Win32.LowLevelMouseProc s_fileJumpPersistMouseThunk = StaticFileJumpPersistMouseProc;
    private static IntPtr s_fileJumpPersistMouseHookForNext;
    private static PopupWindow? s_fileJumpPersistMouseOwner;
#endif

    /// <summary>SetWinEventHook 同样会把托管委托交给系统；须用静态委托避免 Unhook 后晚到回调撞上已回收的实例委托。</summary>
    private static readonly Win32.WinEventDelegate s_popupWinEventThunk = StaticWinEventProc;
    private static PopupWindow? s_popupWinEventOwner;

    private readonly ClipboardWriteEchoTracker _clipboardWrite = new();
    /// <summary>自写回波时间窗（ms）：序列号未变 + 时间窗内即视为自写。</summary>
    private const int SelfWriteEchoWindowMs = 500;
    /// <summary>粘贴流程及连续段保持状态，用于阻止监控回波和 FIFO 插队。</summary>
    private readonly PasteExecutionTracker _pasteExecution = new();
    private volatile bool _isPopupOpening;
    private volatile bool _isPopupVisible;
    private readonly SearchEditorState _searchEditor = new();
    private string _searchText => _searchEditor.Text;
    private int _searchCaretIndex => _searchEditor.CaretIndex;
    private int _searchSelectionAnchor => _searchEditor.SelectionAnchor;
    private readonly SearchRefreshController _searchRefresh = new();
    private bool _searchColdArchives = true;

    /// <summary>列表内 <see cref="SearchHighlightTextBlock"/> 绑定用：当前搜索词（Trim），随 <see cref="UpdateSearchUI"/> 更新。</summary>
    public static readonly DependencyProperty HighlightSearchQueryProperty = DependencyProperty.Register(
        nameof(HighlightSearchQuery),
        typeof(string),
        typeof(PopupWindow),
        new PropertyMetadata(""));

    public string HighlightSearchQuery
    {
        get => (string)GetValue(HighlightSearchQueryProperty);
        set => SetValue(HighlightSearchQueryProperty, value ?? "");
    }

    private EntryType? _typeFilter;
    private bool _quickPhraseOnly;
    private ClipboardEntry? _contextEntry;
    private readonly MenuAltGestureTracker _menuAltGesture = new();
    /// <summary>
    /// 含 Alt 的全局热键（如 Alt+`）打开面板后焦点仍在宿主（VS Code）；若用户先松 Alt，KeyUp 会进入宿主并抢走菜单焦点。
    /// 在短时内在本钩子中吞掉「热键收尾」的 Alt 松开；此期间不启动菜单 Alt 手势，避免与自动重复 Down 冲突。
    /// </summary>
    private readonly HotkeyChordCleanupTracker _hotkeyChordCleanup = new();
    /// <summary>与 WM_HOTKEY 并行时防抖，避免 TogglePopup 连切两次。</summary>
    private readonly PopupToggleDebounceGate _popupToggleDebounce = new();
    /// <summary>Win+V 被本程序拦截后，吞掉后续 Win KeyUp 以防止开始菜单弹出。</summary>
    private bool _winVIntercepted;
    private readonly CyclicMenuNavigator<(Border Row, Action Activate)> _contextMenuNav = new();
    private readonly FloatingPopupNativeBoundary _floatingPopupBoundary = new();
    /// <summary>
    /// 右侧条目操作面板默认只跟随当前焦点项展示；显式按 Alt/右键后才进入菜单键盘导航，
    /// 避免常驻面板截走列表的上下移动和搜索输入。
    /// </summary>
    private volatile bool _isContextMenuNavigationActive;
    /// <summary>当前标为「待二次 Del 删除」的条目，与 <see cref="ClipboardEntry.IsPendingDelete"/> 同步。</summary>
    private ClipboardEntry? _pendingDeleteEntry;

    private int _pageSize = 8;
    private HotkeyBinding _panelPageScrollUpHotkey = new(Win32.MOD_CONTROL, 0xBD);
    private HotkeyBinding _panelPageScrollDownHotkey = new(Win32.MOD_CONTROL, 0xBB);
    private HotkeyBinding _starToggleHotkey = new(Win32.MOD_CONTROL, 0x44);
    private int _firstVisibleIndex;

    private HotkeyBinding _clipboardPopupHotkey;
    private int _maxItems;
    private string _popupPosition = "Caret";
    private double _popupOpacity = 1.0;
    private bool _hideOnSameAppClick = true;
    private bool _popupPinned;
    private uint _passthroughModifierLatch;
    private readonly ConsumedKeyReleaseTracker _consumedKeyReleases = new();
    private readonly PendingPanelInputOwner _pendingPanelInput = new();
    private PendingPanelInputTicket? _pendingFileJumpInputTicket;
    private long _pendingPanelInputForegroundHwnd;
    private string _panelModifierKey = "Ctrl";
    private bool _isDragging;
    private bool _userHasResized;
    private bool _isResizing;
    private Win32.POINT _dragLastPt;
    /// <summary>鼠标钩拖动节流及 Shell/DWM 位置漂移校正状态。</summary>
    private readonly PopupDragPositionTracker _dragPosition = new();
    private bool _clickReceivedByPopup;
    private int _pendingPhysX, _pendingPhysY;
    private readonly PopupPositionMutationGuard _positionMutation = new();
    /// <summary>自绘 caret 应用（Word/Office/Chromium）冷启动定位失败时的物理坐标兜底。</summary>
    private readonly PopupCaretPositionCache _caretPositionCache = new();
    private List<QuickPasteEntry> _quickPastes = new();
    private ClipboardHistoryStore _historyStore = new();
    private ImageOcrQueue? _imageOcrQueue = null;
    private AppSettings? _appSettings;
    private readonly ForegroundEventCoalescer _foregroundEvents = new();
#if CLIPX_FILEJUMP
    private volatile bool _isSystemExplorerForeground;
#endif
    private readonly RecentFileDialogTracker _recentFileDialog = new();
    private const int FileDialogAliveWindowMs = 2000;

    #region agent log
    private int _agentDbgDragMoveLogCount;
    private int _agentDbgH17WpcSkipLogCount;
    private int _agentDbgH20LogCount;
    private int _agentDbgCachedPrimarySeamX = int.MinValue;
    private int _agentDbgH21MismatchLogCount;

    /// <summary>历史调试入口；统一转到异步诊断日志，避免同步写项目根目录造成 UI 抖动。</summary>
    private static void AgentDbgLog(string hypothesisId, string location, string message, object? data = null)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                hypothesisId,
                location,
                message,
                data
            });
            ClipboardDiagnosticsLog.Write($"agent {payload}");
        }
        catch { /* 调试日志失败不影响主流程 */ }
    }
    #endregion

    /// <summary>文件对话框跳转：2 秒内第二次 Ctrl+G 直接跳默认项（与列表预选一致）。</summary>
    private const int FileJumpDoubleTapMs = 2000;

    private readonly FileJumpDoubleTapTracker _fileJumpDoubleTap = new();
    private FileDialogJumpPickerWindow? _activeFileJumpPicker;
    private FileDialogJumpPickerWindow? _activeTargetFolderPicker;
    private readonly SequentialPanelInputStack _sequentialPanelInputStack = new();
    private readonly FileJumpPickerLifetimeSession _fileJumpPickerLifetime = new();
    private readonly FileJumpPickerOpenCoordinator _fileJumpPickerOpen;

    /// <summary>
    /// Explorer 键入筛选的低级键盘钩会在原 Explorer 仍为前台时运行。
    /// 其他 ClipboardX 面板采用 NOACTIVATE 时，不能只靠前台 HWND 判断互斥；
    /// 因此提供一个只读、无 WPF 跨线程访问的快速门控。
    /// </summary>
    // IsPending intentionally includes the coordinator's Active state, so it is
    // another signal for the same Ctrl+G parent—not an independent panel. Both
    // signals must be suppressed together while Quick Find owns the next stack level.
    private bool HasBlockingFileJumpPanelForExplorerQuickFind =>
        !_sequentialPanelInputStack.IsCovered(PanelInputOwner.FileJump)
        && (_pendingPanelInput.CurrentTarget == PanelInputOwner.FileJump
            || Volatile.Read(ref _activeFileJumpPicker) != null
            || _isFileJumpRequestPending
            || _fileJumpPickerOpen.IsPending);

    internal bool HasActivePanelForExplorerQuickFind =>
        (_pendingPanelInput.IsActive
            && _pendingPanelInput.CurrentTarget != PanelInputOwner.FileJump)
        || _isPopupOpening
        || _isPopupVisible
        || HasBlockingFileJumpPanelForExplorerQuickFind
        || Volatile.Read(ref _activeTargetFolderPicker) != null
        || Environment.TickCount64 < Volatile.Read(ref _explorerTransferIntentUntilTick);

    private FileDialogJumpPickerWindow? ActiveInputFileJumpPicker =>
        _activeTargetFolderPicker ?? _activeFileJumpPicker;
    private volatile bool _isFileJumpRequestPending;
    private long _explorerTransferIntentUntilTick;
    private readonly FileJumpOneShotTimer _fileJumpAutoOpenDelay = new();
    private readonly FileJumpCandidateCollectionCoordinator _fileJumpCandidateCollection;
    private readonly FileJumpAutoOpenRetryTracker _fileJumpAutoOpenRetry = new();
    private HotkeyBinding _fileJumpHotkey;
    private HotkeyBinding _explorerQuickFindHotkey;
    private bool _explorerQuickFindHotkeyRegistered;
    private HotkeyBinding _explorerCopyToHotkey;
    private HotkeyBinding _explorerMoveToHotkey;

    private IntPtr _fileJumpAutoMouseHook;
#if CLIPX_FILEJUMP
    private IntPtr _fileJumpPersistMouseHook;
#endif
    /// <summary>自动跳转/自动弹窗的已武装目标与单次完成标记。</summary>
    private readonly FileJumpAutoInteractionTracker _fileJumpAutoInteraction = new();

    /// <summary>「切回对话框自动同步路径」采集代数，递增后过时结果丢弃。</summary>
    private readonly LatestOperationTracker _fileJumpAutoSyncCollect = new();
    /// <summary>分层等待调度代数：新一次前台切换后旧定时器结果丢弃。</summary>
    private readonly LatestOperationTracker _fileJumpAutoSyncSchedule = new();
    /// <summary>对话框路径快照分层等待调度代数。</summary>
    private readonly LatestOperationTracker _dialogSnapshotSchedule = new();
    private readonly FileJumpSnapshotDebounceTracker _fileJumpSnapshotDebounce = new();
    /// <summary>最近一次离开外部文件管理器时记录到的窗口与路径；用于切回文件对话框时优先同步。</summary>
    private readonly RecentExternalFolderTracker _recentExternalFolder = new();
    private readonly FileJumpExternalFolderResolver _fileJumpExternalFolderResolver = new();
    /// <summary>
    /// 前台切换只投递最新一组窗口，实际 Shell COM / UIA 路径解析由单个后台 STA worker 串行完成。
    /// 不能在 WPF Dispatcher 上直接解析：Shell 缓存过期或 Explorer 忙时一次调用可阻塞数秒。
    /// </summary>
    private readonly FileJumpFolderResolveQueue _fileJumpFolderResolveQueue = new();
    /// <summary>Picker 打开时在后台 STA 串行解析 Explorer 路径并协调轮询生命周期。</summary>
    private readonly ExplorerPathPollCoordinator _explorerPathPollCoordinator;
    /// <summary>只提供 Explorer 导航事件提示；权威路径与可靠性仍由轮询协调器负责。</summary>
    private readonly IExplorerNavigationHintSource _explorerNavigationHints;
    private readonly FileJumpNavigationSuppressionTracker _fileJumpNavigationSuppression = new();

    public event Action? SettingsRequested;

    /// <summary>
    /// 呼出剪贴板面板时前台为开始菜单/搜索等 Shell；Win11 等系统可能将此类界面置于普通应用 HWND_TOPMOST 之上，
    /// 用户态无法可靠置顶，订阅方可提示用户先按 Esc 关闭 Shell。
    /// </summary>
    public event Action? ShellForegroundMayOccludePopup;

    /// <summary>批量模式（普通 / LIFO / FIFO）切换后通知，用于托盘图标等。</summary>
    public event EventHandler? BatchPasteModeChanged;

    private volatile bool _isPhraseEditPopupOpen;
    private volatile bool _isTextEntryEditPopupOpen;
    private volatile bool _isBatchMenuPopupOpen;
    private volatile bool _isContextPopupOpen;

    private readonly EntryPreviewImageNavigator _entryPreviewImageNavigator = new();
}
