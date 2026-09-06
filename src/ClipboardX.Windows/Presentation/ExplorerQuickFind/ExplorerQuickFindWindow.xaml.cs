using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClipboardManager.Services;
using ClipboardManager.Models;
using Brush = System.Windows.Media.Brush;

namespace ClipboardManager;

/// <summary>
/// 资源管理器上下文中 Everything 筛选结果浮层（不抢焦点；键盘由低级钩下发）。
/// 视觉与「文件对话框跳转」浮层共用 SharedPopupStyles。
/// 窗口采用 Hide/Show 复用，避免每次会话重建开销。
/// </summary>
public partial class ExplorerQuickFindWindow : Window
{
    private Brush? _primaryBrush;
    private Brush? _secondaryBrush;
    private Brush? _mutedBrush;
    private Brush? _highlightBrush;
    private IntPtr _hwnd;
    private bool _userHasResized;
    private AppSettings? _settings;
    private readonly SearchEditorState _searchEditor;
    private SearchEditorMouseController? _searchMouseController;
    private readonly SelectionCursorController _selectionCursor = new();
    private QuickFindResultItem? _selectionOutlineFocusItem;
    private QuickFindResultItem? _hitFocusItem;

    private const string DefaultHint = "↑↓ / Ctrl+HJKL 选择 · Shift 扩展多选 · PgUp/PgDn 翻页";

    public static readonly DependencyProperty HighlightSearchQueryProperty = DependencyProperty.Register(
        nameof(HighlightSearchQuery),
        typeof(string),
        typeof(ExplorerQuickFindWindow),
        new PropertyMetadata(""));

    public string HighlightSearchQuery
    {
        get => (string)GetValue(HighlightSearchQueryProperty);
        set => SetValue(HighlightSearchQueryProperty, value ?? "");
    }

    internal IntPtr NativeHandle => _hwnd;

    public ExplorerQuickFindWindow() : this(new SearchEditorState())
    {
    }

    internal ExplorerQuickFindWindow(SearchEditorState searchEditor)
    {
        _searchEditor = searchEditor;
        InitializeComponent();
        QuickFindPrimaryHints.ItemsSource = new[]
        {
            new PanelHintItem("输入", "筛选", "筛选当前路径，并按需补充全盘结果。", PanelHintTone.Search),
            new PanelHintItem("Enter / Click", "打开", "使用系统默认方式直接打开当前项。", PanelHintTone.Action),
            new PanelHintItem("Ctrl+Enter", "定位", "在资源管理器中定位当前项。", PanelHintTone.Action),
            new PanelHintItem("Alt+H / Z", "Helix / Zed", "使用 Helix 或 Zed 打开当前项。", PanelHintTone.Action),
            new PanelHintItem("Ctrl/Shift+Click", "多选", "切换单项或连续选择多个文件与文件夹。", PanelHintTone.Navigation),
            new PanelHintItem("Ctrl+Alt+D / M", "复制 / 移动", "将完整选区送入目标目录面板。", PanelHintTone.Transfer),
            new PanelHintItem("Ctrl+1～9", "直达", "直接定位列表前九项。", PanelHintTone.Navigation),
        };
        Loaded += (_, _) => CacheBrushes();
        SizeChanged += (_, _) => EnsureWithinScreenBounds();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                DismissTransientPopups();
            else
                QueueAuxiliaryPopupSync();
        };
        SourceInitialized += (_, _) =>
        {
            var helper = new WindowInteropHelper(this);
            helper.EnsureHandle();
            _hwnd = helper.Handle;
            var exStyle = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE,
                new IntPtr(exStyle.ToInt64() | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        };
        Closed += (_, _) =>
        {
            DismissTransientPopups();
            SaveSize();
            UserClosed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? UserClosed;

    /// <summary>用户在列表中点击了某项，携带完整路径。</summary>
    public event Action<string>? ItemActivated;
    public event Action<string>? ItemDefaultOpenRequested;
    public event Action<string>? ItemRevealRequested;
    public event Action<string>? OpenHelixRequested;
    public event Action<string>? OpenZedRequested;
    public event Action<string>? FavoriteToggleRequested;
    public event Action<string>? RecentRemoveRequested;
    internal event Action<ShellFileTransferOperation, IReadOnlyList<string>>? FileTransferRequested;
    public event Action<int>? FilterModeChanged;

    internal void DismissTransientPopups()
    {
        ResultActionPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;
    }

    internal void SetFilterMode(int mode) =>
        QuickFindFilterTabs.SelectedIndex = Math.Clamp(mode, 0, 2);

    private void QuickFindFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        FilterModeChanged?.Invoke(QuickFindFilterTabs.SelectedIndex);
    }
}
