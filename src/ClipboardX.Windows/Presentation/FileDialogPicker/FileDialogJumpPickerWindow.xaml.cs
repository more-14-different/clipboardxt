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
        : this(
            settings,
            standaloneTargetHwnd != IntPtr.Zero
            || purpose != TargetFolderPickerPurpose.Navigate)
    {
        BindSession(
            collectorItems,
            preferSelectedIndex,
            mouseScreenX,
            mouseScreenY,
            fileDialogOwnerHwnd,
            autoForegroundStickyMode,
            standaloneTargetHwnd,
            standalonePasteCallback,
            dialogCopyCallback,
            purpose,
            targetFolderCallback,
            isPresentationWarmUp);
    }

    private FileDialogJumpPickerWindow(AppSettings settings, bool noActivateShell)
    {
        _settings = settings;
        AutoApplyNoActivateStyle = noActivateShell;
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
        _fullRowTemplate = (DataTemplate)ItemsList.FindResource("FileJumpFullRowTemplate");
        JumpActionMenuView.BindPopup(JumpActionPopup, _auxiliaryPopupBoundary);
        SearchBox.AttachEditor(_searchEditor);
        SearchBox.SearchTextChanged += (sender, text) =>
        {
            _hasSearchText = _searchEditor.HasText;
            SetCurrentValue(HighlightSearchQueryProperty, text.Trim());
            ScheduleSearchRefresh();
        };
        Opacity = 0;
        ItemsList.ItemsSource = _displayRows;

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
    }

    internal static FileDialogJumpPickerWindow CreateUnboundShell(
        AppSettings settings,
        bool noActivateShell) =>
        new(settings, noActivateShell);

    internal bool WarmUpUnboundShell()
    {
        if (_sessionBound || _nativeShellWarmed)
            return false;

        var previousShowActivated = ShowActivated;
        var previousOpacity = Opacity;
        try
        {
            _isPresentationWarmUp = true;
            ShowActivated = false;
            Opacity = 0;
            Show();
            UpdateLayout();
            Hide();
            _nativeShellWarmed = true;
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"filejump.perf resident_shell_native_warmup_failed " +
                $"noActivate={AutoApplyNoActivateStyle} error={ex.GetType().Name}:{ex.Message}");
            return false;
        }
        finally
        {
            if (IsVisible)
            {
                try { Hide(); } catch { }
            }
            Opacity = previousOpacity;
            ShowActivated = previousShowActivated;
            _isPresentationWarmUp = false;
        }
    }

    internal void BindSession(
        IReadOnlyList<FileJumpCandidate> collectorItems,
        int preferSelectedIndex,
        int mouseScreenX,
        int mouseScreenY,
        IntPtr fileDialogOwnerHwnd,
        bool autoForegroundStickyMode = false,
        IntPtr standaloneTargetHwnd = default,
        Func<string, IntPtr, Task>? standalonePasteCallback = null,
        Func<string, Task>? dialogCopyCallback = null,
        TargetFolderPickerPurpose purpose = TargetFolderPickerPurpose.Navigate,
        Func<IReadOnlyList<string>, Task>? targetFolderCallback = null,
        bool isPresentationWarmUp = false)
    {
        if (_sessionBound)
            throw new InvalidOperationException("A File Jump shell can only be bound once.");

        var isStandaloneMode = standaloneTargetHwnd != IntPtr.Zero
                               || purpose != TargetFolderPickerPurpose.Navigate;
        if (AutoApplyNoActivateStyle != isStandaloneMode)
            throw new InvalidOperationException("The pooled File Jump shell has an incompatible activation style.");

        _sessionBound = true;
        _presentationStartedTick = Environment.TickCount64;
        _loadedTick = _presentationStartedTick;
        _fileDialogOwnerHwnd = fileDialogOwnerHwnd;
        _mouseScreenX = mouseScreenX;
        _mouseScreenY = mouseScreenY;
        _autoForegroundStickyMode = autoForegroundStickyMode;
        _isPresentationWarmUp = isPresentationWarmUp;
        _isStandaloneMode = isStandaloneMode;
        _standaloneTargetHwnd = standaloneTargetHwnd;
        _standalonePasteCallback = standalonePasteCallback;
        _dialogCopyCallback = dialogCopyCallback;
        _purpose = purpose;
        _targetFolderCallback = targetFolderCallback;
        _deferredPresentationVisualsRestored = false;
        _deferInitialActionPanel = true;
        _ownerFocusHwndBeforePickerActivation = CaptureOwnerFocusBeforePickerActivation(fileDialogOwnerHwnd);
        // 自动弹出模式强制贴对话框；其他模式服从用户的跟随设置。
        _dockBesideDialog = fileDialogOwnerHwnd != IntPtr.Zero
                            && (autoForegroundStickyMode
                                || _settings.FileJumpPickerOpenWhenDialogForeground
                                || FileJumpPickerFollowModes.IsDialog(_settings.FileJumpPickerFollowMode));
        _collectorSnapshot.Clear();
        _collectorSnapshot.AddRange(collectorItems);
        ItemsList.SelectionMode = CanUseMultipleSelection
            ? System.Windows.Controls.SelectionMode.Extended
            : System.Windows.Controls.SelectionMode.Single;
        Title = purpose.WindowTitle();
        FileJumpHeaderText.Text = purpose.ActionLabel();
        var rememberedState = _settings.ShouldRememberFileJumpPanelOperationState(OperationStateKind)
            ? _settings.PanelOperationStates.GetFileJump(OperationStateKind)
            : null;
        _searchEditor.Restore("", 0, -1);
        _hasSearchText = false;
        _filterMode = FileJumpPickerFilterMode.All;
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
        Width = _settings.FileJumpPickerWidth;
        MaxHeight = _settings.FileJumpPickerMaxHeight;
        if (_settings.FileJumpPickerHeight > 0)
        {
            _userHasResized = true;
            SizeToContent = SizeToContent.Manual;
            Height = _settings.FileJumpPickerHeight;
        }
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
        UpdateSearchChrome();
        UpdateFooterHints();

        if (_hwnd != IntPtr.Zero)
            InitializeBoundNativeSession();

        // The resident shell already has a composed native surface and an
        // initial physical position. Let Show expose it immediately; the first
        // real Rendering callback still refines size-dependent placement and
        // opens auxiliary panels.
        if (_nativeShellWarmed)
            Opacity = 1;
    }

    internal void BeginPresentationTrace(PanelPresentationTrace trace)
    {
        _presentationTrace = trace;
        trace.ObserveFirstRendering(this, CompleteFirstPresentationRendering);
    }

    internal void MarkPresentationStage(string stage, string? detail = null) =>
        _presentationTrace?.Mark(stage, detail);
}
