using ClipboardManager.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

/// <summary>文件对话框跳转：检索、方向键、主键+数字、收藏，交互对齐主剪贴板面板。</summary>
public partial class FileDialogJumpPickerWindow : FloatingOverlayWindowBase
{
    public FileDialogJumpPickerWindow(
        IReadOnlyList<FileJumpCandidate> collectorItems,
        int preferSelectedIndex,
        int mouseScreenX,
        int mouseScreenY,
        AppSettings settings,
        IntPtr fileDialogOwnerHwnd,
        bool autoForegroundStickyMode = false,
        IntPtr standaloneTargetHwnd = default,
        Func<string, IntPtr, Task>? standalonePasteCallback = null,
        Func<string, Task>? dialogCopyCallback = null,
        TargetFolderPickerPurpose purpose = TargetFolderPickerPurpose.Navigate,
        Func<IReadOnlyList<string>, Task>? targetFolderCallback = null,
        bool isPresentationWarmUp = false)
    {
        _fileDialogOwnerHwnd = fileDialogOwnerHwnd;
        _mouseScreenX = mouseScreenX;
        _mouseScreenY = mouseScreenY;
        _settings = settings;
        _autoForegroundStickyMode = autoForegroundStickyMode;
        _isPresentationWarmUp = isPresentationWarmUp;
        _isStandaloneMode = standaloneTargetHwnd != IntPtr.Zero || purpose != TargetFolderPickerPurpose.Navigate;
        AutoApplyNoActivateStyle = _isStandaloneMode;
        _standaloneTargetHwnd = standaloneTargetHwnd;
        _standalonePasteCallback = standalonePasteCallback;
        _dialogCopyCallback = dialogCopyCallback;
        _purpose = purpose;
        _targetFolderCallback = targetFolderCallback;
        _ownerFocusHwndBeforePickerActivation = CaptureOwnerFocusBeforePickerActivation(fileDialogOwnerHwnd);
        // 自动弹出模式强制贴对话框；其他模式服从用户的跟随设置。
        _dockBesideDialog = fileDialogOwnerHwnd != IntPtr.Zero
                            && (autoForegroundStickyMode
                                || settings.FileJumpPickerOpenWhenDialogForeground
                                || FileJumpPickerFollowModes.IsDialog(settings.FileJumpPickerFollowMode));
        _collectorSnapshot = collectorItems.ToList();
        _dialogNavigationCoordinator = new FileJumpDialogNavigationCoordinator(
            new FileJumpDialogNavigationWorker(),
            action =>
            {
                _ = Dispatcher.BeginInvoke(action, System.Windows.Threading.DispatcherPriority.Normal);
            });
        _externalRefreshCoordinator = new FileJumpExternalRefreshCoordinator(
            new FileJumpOneShotTimer(),
            () => IsLoaded,
            () => _dockOwnerMoveActive,
            action =>
            {
                _ = Dispatcher.BeginInvoke(action, System.Windows.Threading.DispatcherPriority.ContextIdle);
            },
            request => ApplyExternalRefreshNow(request.Candidates, request.PreferredPath));

        InitializeComponent();
        JumpActionMenuView.BindPopup(JumpActionPopup, _auxiliaryPopupBoundary);
        SearchBox.AttachEditor(_searchEditor);
        SearchBox.SearchTextChanged += (sender, text) =>
        {
            _hasSearchText = _searchEditor.HasText;
            SetCurrentValue(HighlightSearchQueryProperty, text.Trim());
            ScheduleSearchRefresh();
        };
        ItemsList.SelectionMode = CanUseMultipleSelection
            ? System.Windows.Controls.SelectionMode.Extended
            : System.Windows.Controls.SelectionMode.Single;
        if (IsTargetFolderMode)
        {
            Title = purpose.WindowTitle();
            FileJumpHeaderText.Text = purpose.ActionLabel();
        }
        var rememberedState = settings.ShouldRememberFileJumpPanelOperationState(OperationStateKind)
            ? settings.PanelOperationStates.GetFileJump(OperationStateKind)
            : null;
        if (rememberedState != null)
        {
            _searchEditor.Restore(
                rememberedState.Text,
                rememberedState.CaretIndex,
                rememberedState.SelectionAnchor);
            _hasSearchText = _searchEditor.HasText;
            if (Enum.IsDefined(typeof(FileJumpPickerFilterMode), rememberedState.FilterMode))
                _filterMode = (FileJumpPickerFilterMode)rememberedState.FilterMode;
        }
        UpdateFilterModeUi();
        Width = settings.FileJumpPickerWidth;
        MaxHeight = settings.FileJumpPickerMaxHeight;
        if (settings.FileJumpPickerHeight > 0)
        {
            _userHasResized = true;
            SizeToContent = SizeToContent.Manual;
            Height = settings.FileJumpPickerHeight;
        }
        Opacity = 0;
        ItemsList.ItemsSource = _displayRows;

        string? preferPath = null;
        if (preferSelectedIndex >= 0 && preferSelectedIndex < _collectorSnapshot.Count)
            preferPath = _collectorSnapshot[preferSelectedIndex].Path;

        BuildMasterList();

        var restoredPath = rememberedState?.SelectedKey;
        if (!string.IsNullOrEmpty(restoredPath)
            && !_masterRows.Any(row =>
                string.Equals(row.Path, restoredPath, StringComparison.OrdinalIgnoreCase)))
        {
            restoredPath = null;
        }

        // 优先采纳本次探测/传入的候选目标（如当前前台资源管理器或全局首个收藏）；无明确候选时才回退至历史记忆路径。
        var pathToSelect = !string.IsNullOrEmpty(preferPath) ? preferPath : restoredPath;
        RefreshFilter(preferPath: pathToSelect);

        Closed += FileDialogJumpPickerWindow_Closed;
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                DismissTransientPopups();
        };
        Activated += FileDialogJumpPickerWindow_Activated;
        SizeChanged += FileDialogJumpPickerWindow_SizeChanged;
        SourceInitialized += FileDialogJumpPickerWindow_SourceInitialized;
        ContentRendered += FileDialogJumpPickerWindow_ContentRendered;
        UpdateSearchChrome();
        UpdateFooterHints();
    }
}
