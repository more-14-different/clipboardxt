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
using System.Windows.Threading;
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
    private readonly SearchEditorState _fileTagEditor = new();
    private IReadOnlyList<string> _availableFileTags = [];
    private IReadOnlyList<string> _fileTagEditPaths = [];
    private TagMutationKind _fileTagMutationKind = TagMutationKind.Set;
    private volatile bool _isFileTagEditorOpen;
    private readonly SelectionCursorController _selectionCursor = new();
    private QuickFindResultItem? _selectionOutlineFocusItem;
    private QuickFindResultItem? _hitFocusItem;
    private QuickFindResultItem? _hoverFocusItem;
    private bool _isExplicitPathPickerMode;
    private string _currentFolderPath = "";
    private FloatingActionMenuController? _actionMenuController;
    private DispatcherOperation? _pendingAuxiliaryPopupSync;
    private PanelPresentationTrace? _presentationTrace;
    private bool _isPresentationWarmUp;
    internal FloatingActionMenuController ActionMenuController =>
        ResultActionMenuView?.Controller ?? (_actionMenuController ??= new(ResultActionPopup));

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
        FileTagEditBox.AttachEditor(_fileTagEditor);
        FileTagEditBox.AlwaysVisible = true;
        FileTagEditBox.ClearResultCount();
        FileTagEditBox.SearchTextChanged += (_, _) => RefreshFileTagSuggestions();
        UpdatePrimaryHints(null);
        Loaded += (_, _) => CacheBrushes();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                DismissTransientPopups();
            else if (!_isPresentationWarmUp)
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

    internal void BeginPresentationTrace(PanelPresentationTrace trace) =>
        _presentationTrace = trace;

    internal event Action<IReadOnlyList<string>, PanelPathTextFormat>? PathPasteRequested;
    internal event Action<IReadOnlyList<string>, PanelPathTextFormat>? PathCopyRequested;
    public event Action<IReadOnlyList<string>>? ItemDefaultOpenRequested;
    public event Action<IReadOnlyList<string>>? ItemAdministratorOpenRequested;
    public event Action<IReadOnlyList<string>>? ItemRevealRequested;
    public event Action<IReadOnlyList<string>>? OpenGhosttyRequested;
    public event Action<IReadOnlyList<string>>? OpenGhosttyAdminRequested;
    public event Action<IReadOnlyList<string>>? OpenWindowsTerminalRequested;
    public event Action<IReadOnlyList<string>>? OpenWindowsTerminalAdminRequested;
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
    internal event Action<IReadOnlyList<string>, TagMutationKind, string, string?>? FileTagsChangedRequested;
    internal event Action<ShellFileTransferOperation, IReadOnlyList<string>>? FileTransferRequested;
    internal event Action<ExplorerQuickFindItemAction, IReadOnlyList<string>>? ItemActionRequested;
    public event Action<int>? FilterModeChanged;
    public event Action<int>? LocationFilterModeChanged;
    public event Action<int>? ItemTypeFilterModeChanged;

    internal void DismissTransientPopups()
    {
        ResultActionMenuView.DismissMenuTree();
        QuickFindShortcutHelpPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;
        CancelFileTagEdit();
    }

    internal void SetFilterMode(int mode) =>
        QuickFindFilterTabs.SelectedIndex = Math.Clamp(mode, 0, 3);

    internal void SetLocationFilterMode(int mode) =>
        QuickFindLocationFilterTabs.SelectedIndex = Math.Clamp(mode, 0, 2);

    internal void SetItemTypeFilterMode(int mode) =>
        QuickFindItemTypeFilterTabs.SelectedIndex = Math.Clamp(mode, 0, 2);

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

    private void QuickFindLocationFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        LocationFilterModeChanged?.Invoke(QuickFindLocationFilterTabs.SelectedIndex);
    }

    private void QuickFindItemTypeFilterTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ItemTypeFilterModeChanged?.Invoke(QuickFindItemTypeFilterTabs.SelectedIndex);
    }

    internal void UpdatePrimaryHints(AppSettings? settings)
    {
        var copyKey = settings?.ExplorerCopyToHotkeyDisplayName ?? "Ctrl+Alt+D";
        var moveKey = settings?.ExplorerMoveToHotkeyDisplayName ?? "Ctrl+Alt+M";
        var favoriteKey = settings?.FileJumpFavoriteHotkeyDisplayName ?? "Ctrl+D";
        var removeRecentKey = settings?.FileJumpRemoveRecentHotkeyDisplayName ?? "Delete";
        var primaryHints = new List<PanelHintItem>
        {
            new PanelHintItem("输入", "筛选", "筛选当前路径，并按需补充全盘结果。", PanelHintTone.Search),
            new PanelHintItem(
                "Ctrl+Enter",
                _isExplicitPathPickerMode ? "粘贴带引号路径" : "复制带引号路径",
                _isExplicitPathPickerMode
                    ? "把带双引号的完整路径和文件名粘贴回打开面板前的原窗口。"
                    : "复制带双引号的完整路径和文件名。",
                PanelHintTone.Transfer),
            new PanelHintItem("Enter / Click", "普通打开", "使用系统默认方式以普通权限打开当前项。", PanelHintTone.Action),
            new PanelHintItem("Alt+Shift+Enter", "管理员打开", "以管理员身份打开当前选中的文件或文件夹。", PanelHintTone.Action),
            new PanelHintItem("Alt+Enter", "资源管理器定位", "打开所在文件夹并选中当前项。", PanelHintTone.Action),
        };
        if (_isExplicitPathPickerMode)
        {
            primaryHints.Add(new PanelHintItem("Alt+V", "粘贴完整路径", "粘贴不带引号的完整路径和文件名。", PanelHintTone.Transfer));
        }
        else
        {
            primaryHints.Add(new PanelHintItem("Alt+C", "复制完整路径", "复制不带引号的完整路径和文件名。", PanelHintTone.Transfer));
        }
        if (!_isExplicitPathPickerMode)
        {
            primaryHints.Add(new PanelHintItem(
                $"{copyKey} / {moveKey}",
                "复制 / 移动",
                "将完整选区送入目标目录面板。",
                PanelHintTone.Transfer));
        }

        var moveHint = new PanelHintItem(
            "↑↓ / Ctrl+HJKL / Shift",
            "选择",
            "向上或向下移动当前选择；按住 Shift 扩展多选。",
            PanelHintTone.Navigation);
        var edgeHint = new PanelHintItem(
            "Home / End",
            "首尾",
            "无搜索时移动到列表首项或末项；搜索时移动文本光标。",
            PanelHintTone.Navigation);
        var pageHint = new PanelHintItem(
            "PgUp / PgDn",
            "翻页",
            "列表向上或向下翻页。",
            PanelHintTone.Navigation);
        var numberHint = new PanelHintItem(
            "Ctrl+1～9",
            "数字直达",
            "直接执行当前可见列表第 1～9 项。",
            PanelHintTone.Action);
        var filterHint = new PanelHintItem(
            "Tab / Alt+1…4",
            "范围标签",
            "Tab 前进、Shift+Tab 后退；Alt+数字直接选择全部、收藏、常用或标签。",
            PanelHintTone.Filter);
        var locationFilterHint = new PanelHintItem(
            "Alt+Shift+1…3",
            "位置标签",
            "选择全部、当前文件夹直属项目或来自全盘补充的其他文件夹结果。",
            PanelHintTone.Filter);
        var itemTypeFilterHint = new PanelHintItem(
            "Ctrl+Alt+1…3",
            "类型标签",
            "选择全部项目、文件或文件夹。",
            PanelHintTone.Filter);
        var caretHint = new PanelHintItem(
            "←→ / Ctrl+←→",
            "搜索光标",
            "按字符或词段移动搜索光标；配合 Shift 可扩展选区。",
            PanelHintTone.Search);
        var editHint = new PanelHintItem(
            "Ctrl+A/C/X/V/Z/Y",
            "编辑搜索",
            "全选、复制、剪切、粘贴、撤销或重做搜索文本。",
            PanelHintTone.Search);
        var wordDeleteHint = new PanelHintItem(
            "Ctrl+Backspace/Delete",
            "按词删除",
            "删除搜索光标前方或后方的一个词段。",
            PanelHintTone.Search);
        var copyItemsHint = new PanelHintItem(
            "Ctrl+Shift+C",
            "复制文件",
            "将所选文件或文件夹复制到 ClipboardX 剪贴板。",
            PanelHintTone.Transfer);
        var transferHint = new PanelHintItem(
            $"{copyKey} / {moveKey}",
            "复制 / 移动",
            "将完整选区送入目标目录面板。",
            PanelHintTone.Transfer);
        var favoriteHint = new PanelHintItem(
            favoriteKey,
            "收藏",
            "收藏或取消收藏当前条目；多选时批量切换。",
            PanelHintTone.Manage);
        var removeRecentHint = new PanelHintItem(
            removeRecentKey,
            "移除常用",
            "从常用结果中移除当前条目；不会删除磁盘内容。",
            PanelHintTone.Manage);
        var detailsHint = new PanelHintItem(
            "F1",
            "详情",
            "显示当前条目的标签、类型和完整路径。",
            PanelHintTone.Filter);
        var fileTagHint = new PanelHintItem(
            "F2",
            "项目标签",
            "为所选文件或文件夹新增、修改或移除可搜索标签；多个标签使用逗号分隔。",
            PanelHintTone.Manage);
        var menuHint = new PanelHintItem(
            "Right Click",
            "操作菜单",
            "打开路径、文件流转、收藏和常用记录操作菜单。",
            PanelHintTone.Manage);
        var escapeHint = new PanelHintItem(
            "Esc",
            "返回 / 关闭",
            "按层级关闭操作菜单或详情、清空搜索，最后关闭面板。",
            PanelHintTone.Exit);
        var subtitle = _isExplicitPathPickerMode
            ? "把路径送回原窗口，也可直接打开或进行文件流转。"
            : "打开筛选结果，也可复制路径或进行文件流转。";

        QuickFindPrimaryHints.ItemsSource = primaryHints;
        QuickFindFooterHints.ItemsSource = new[]
        {
            moveHint,
            filterHint,
            locationFilterHint,
            itemTypeFilterHint,
            copyItemsHint,
            favoriteHint,
            fileTagHint,
            detailsHint,
            escapeHint,
        };
        QuickFindShortcutHelpSubtitle.Text = subtitle;
        QuickFindShortcutHelpSections.ItemsSource = new[]
        {
            new PanelHintSection(
                "★",
                "核心操作",
                subtitle,
                primaryHints.Append(numberHint).ToArray(),
                PanelHintTone.Action),
            new PanelHintSection(
                "↕",
                "选择与浏览",
                "在列表与搜索文本中快速定位。",
                new[] { moveHint, edgeHint, pageHint, caretHint },
                PanelHintTone.Navigation),
            new PanelHintSection(
                "⌕",
                "筛选与编辑",
                "缩小结果范围，并编辑搜索条件或查看当前项详情。",
                new[] { filterHint, locationFilterHint, itemTypeFilterHint, editHint, wordDeleteHint, detailsHint },
                PanelHintTone.Filter),
            new PanelHintSection(
                "⇄",
                "文件流转",
                "复制文件对象，或把完整选区送到另一个目录。",
                new[] { copyItemsHint, transferHint },
                PanelHintTone.Transfer),
            new PanelHintSection(
                "✦",
                "收藏与管理",
                "整理收藏、常用结果和更多条目操作。",
                new[] { favoriteHint, fileTagHint, removeRecentHint, menuHint },
                PanelHintTone.Manage),
            new PanelHintSection(
                "×",
                "退出与恢复",
                "Esc 会优先撤销当前层级，再关闭面板。",
                new[] { escapeHint },
                PanelHintTone.Exit),
        };
    }

    private void QuickFindShortcutHelpMore_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var shouldOpen = !QuickFindShortcutHelpPopup.IsOpen;
        _actionMenuController?.DeactivateNavigation();
        ResultActionPopup.IsOpen = false;
        ResultDetailsPopup.IsOpen = false;
        CancelFileTagEdit();
        QuickFindShortcutHelpPopup.IsOpen = shouldOpen;
    }
}
