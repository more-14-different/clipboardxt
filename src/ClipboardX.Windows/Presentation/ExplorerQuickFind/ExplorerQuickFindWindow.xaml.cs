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
public partial class ExplorerQuickFindWindow : FloatingOverlayWindowBase
{
    private Brush? _primaryBrush;
    private Brush? _secondaryBrush;
    private Brush? _mutedBrush;
    private Brush? _highlightBrush;
    private AppSettings? _settings;
    private readonly SearchEditorState _searchEditor;
    private readonly SelectionCursorController _selectionCursor = new();
    private QuickFindResultItem? _selectionOutlineFocusItem;
    private QuickFindResultItem? _hitFocusItem;
    private bool _isExplicitPathPickerMode;
    private string _currentFolderPath = "";
    private FloatingActionMenuController? _actionMenuController;
    internal FloatingActionMenuController ActionMenuController =>
        ResultActionMenuView?.Controller ?? (_actionMenuController ??= new(ResultActionPopup));

    private const string DefaultHint = "↑↓ / Ctrl+HJKL 选择 · Shift 扩展多选 · PgUp/PgDn 翻页";

    internal IntPtr NativeHandle => NativeHwnd;

    public ExplorerQuickFindWindow() : this(new SearchEditorState())
    {
    }

    internal ExplorerQuickFindWindow(SearchEditorState searchEditor)
    {
        _searchEditor = searchEditor;
        InitializeComponent();
        ResultActionMenuView.BindPopup(ResultActionPopup);
        SearchBox.AttachEditor(_searchEditor);
        SearchBox.AlwaysVisible = true;
        UpdatePrimaryHints(null);
        Loaded += (_, _) => CacheBrushes();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                DismissTransientPopups();
            else
                QueueAuxiliaryPopupSync();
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
    internal event Action<IReadOnlyList<string>, PanelPathTextFormat>? PathPasteRequested;
    internal event Action<IReadOnlyList<string>, PanelPathTextFormat>? PathCopyRequested;
    public event Action<IReadOnlyList<string>>? ItemDefaultOpenRequested;
    public event Action<IReadOnlyList<string>>? ItemRevealRequested;
    public event Action<IReadOnlyList<string>>? OpenRioRequested;
    public event Action<IReadOnlyList<string>>? OpenRioAdminRequested;
    public event Action<IReadOnlyList<string>>? OpenHelixRequested;
    public event Action<IReadOnlyList<string>>? OpenZedRequested;
    public event Action<IReadOnlyList<string>>? OpenCodexResumeRequested;
    public event Action<IReadOnlyList<string>>? OpenCodexResumeAdminRequested;
    public event Action<IReadOnlyList<string>>? OpenAgyRequested;
    public event Action<IReadOnlyList<string>>? OpenAgyAdminRequested;
    public event Action<IReadOnlyList<string>>? FavoriteToggleRequested;
    public event Action<IReadOnlyList<string>>? RecentRemoveRequested;
    internal event Action<ShellFileTransferOperation, IReadOnlyList<string>>? FileTransferRequested;
    internal event Action<ExplorerQuickFindItemAction, IReadOnlyList<string>>? ItemActionRequested;
    public event Action<int>? FilterModeChanged;

    internal void DismissTransientPopups()
    {
        _actionMenuController?.DeactivateNavigation();
        ResultActionPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;
    }

    internal void SetFilterMode(int mode) =>
        QuickFindFilterTabs.SelectedIndex = Math.Clamp(mode, 0, 2);

    internal void SetExplicitPathPickerMode(bool value)
    {
        _isExplicitPathPickerMode = value;
        UpdatePrimaryHints(_settings);
        QueueAuxiliaryPopupSync();
    }

    internal void SetCurrentFolderPath(string? path)
    {
        _currentFolderPath = path?.Trim() ?? "";
        QueueAuxiliaryPopupSync();
    }

    private void QuickFindFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        FilterModeChanged?.Invoke(QuickFindFilterTabs.SelectedIndex);
    }

    internal void UpdatePrimaryHints(AppSettings? settings)
    {
        var favKey = settings?.FileJumpFavoriteHotkeyDisplayName ?? "Ctrl+D";
        var copyKey = settings?.ExplorerCopyToHotkeyDisplayName ?? "Ctrl+Alt+D";
        var moveKey = settings?.ExplorerMoveToHotkeyDisplayName ?? "Ctrl+Alt+M";
        var primaryAction = _isExplicitPathPickerMode
            ? new PanelHintItem("Enter / Click", "粘贴路径", "把完整路径和文件名粘贴回打开面板前的原窗口。", PanelHintTone.Transfer)
            : new PanelHintItem("Enter / Click", "打开", "使用系统默认方式直接打开当前项。", PanelHintTone.Action);
        var hints = new List<PanelHintItem>
        {
            new PanelHintItem("输入", "筛选", "筛选当前路径，并按需补充全盘结果。", PanelHintTone.Search),
            primaryAction,
        };
        if (_isExplicitPathPickerMode)
        {
            hints.Add(new PanelHintItem("Alt+Enter", "带引号粘贴", "粘贴带双引号的完整路径和文件名。", PanelHintTone.Transfer));
            hints.Add(new PanelHintItem("Ctrl+Enter", "直接打开", "使用系统默认方式直接打开当前项。", PanelHintTone.Action));
        }
        else
        {
            hints.Add(new PanelHintItem("Ctrl+C / Alt+C", "复制路径", "复制完整路径；Alt+C 复制带双引号的完整路径。", PanelHintTone.Transfer));
        }
        hints.AddRange([
            new PanelHintItem("Alt+E", "资源管理器定位", "打开所在文件夹并选中当前项。", PanelHintTone.Action),
            new PanelHintItem(favKey, "收藏", "收藏或取消收藏当前条目；多选时批量切换。", PanelHintTone.Action),
            new PanelHintItem("Alt+H / Z", "Helix / Zed", "使用 Helix 或 Zed 打开当前项。", PanelHintTone.Action),
            new PanelHintItem("Ctrl/Shift+Click", "多选", "切换单项或连续选择多个文件与文件夹。", PanelHintTone.Navigation),
            new PanelHintItem($"{copyKey} / {moveKey}", "复制 / 移动", "将完整选区送入目标目录面板。", PanelHintTone.Transfer),
            new PanelHintItem("Ctrl+1～9", "直达", "直接定位列表前九项。", PanelHintTone.Navigation),
        ]);
        QuickFindPrimaryHints.ItemsSource = hints;
    }
}
