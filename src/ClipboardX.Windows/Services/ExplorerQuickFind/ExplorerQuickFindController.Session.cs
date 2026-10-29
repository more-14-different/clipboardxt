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

public sealed partial class ExplorerQuickFindController : IDisposable
{
    private void CloseDetailsOrEndSession()
    {
        if (_window?.CloseDetailsPopupIfOpen() == true)
            return;
        EndSession();
    }

    internal void OpenScopedFolder(
        string folder,
        IntPtr interactionTarget,
        SequentialPanelInputLease? sequentialParentLease = null,
        IntPtr sequentialParentWindow = default,
        string? initialText = null,
        bool deferFolderValidation = false)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(
                () => OpenScopedFolder(
                    folder,
                    interactionTarget,
                    sequentialParentLease,
                    sequentialParentWindow,
                    initialText,
                    deferFolderValidation));
            return;
        }
        var presentationTrace = new PanelPresentationTrace("quickfind", "scoped");
        if (!_settings.ExplorerEverythingQuickFindEnabled)
        {
            sequentialParentLease?.Dispose();
            return;
        }

        string normalized;
        try
        {
            normalized = Path.GetFullPath(folder.Trim());
        }
        catch
        {
            normalized = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }
        ResetSessionState();
        Interlocked.Exchange(
            ref _sequentialParentWindow,
            sequentialParentWindow.ToInt64());
        Volatile.Write(ref _sequentialParentLease, sequentialParentLease);
        _sessionFolderPath = normalized;
        _sessionFolderDisplay = normalized;
        _explicitSessionHostRoot = interactionTarget != IntPtr.Zero && Win32.IsWindow(interactionTarget)
            ? Win32.GetAncestor(interactionTarget, Win32.GA_ROOT)
            : IntPtr.Zero;
        _explicitSessionInteractionTarget = interactionTarget != IntPtr.Zero && Win32.IsWindow(interactionTarget)
            ? interactionTarget
            : _explicitSessionHostRoot;
        _isExplicitSession = true;
        _sessionIsDesktop = false;
        _sessionFolderResolving = true;

        var operationStateKind = ExplorerQuickFindPanelOperationKind.Hotkey;
        var rememberedState = _settings.ShouldRememberExplorerQuickFindPanelOperationState(operationStateKind)
            ? _settings.PanelOperationStates.GetExplorerQuickFind(operationStateKind)
            : ExplorerQuickFindOperationState.DefaultFor(operationStateKind);
        var rememberedQuery = rememberedState.Query;
        _itemFilter = (ExplorerQuickFindFilterMode)Math.Clamp(rememberedState.FilterMode, 0, 3);
        _locationFilter = (ExplorerQuickFindLocationFilterMode)Math.Clamp(rememberedState.LocationFilterMode, 0, 2);
        _itemTypeFilter = (ExplorerQuickFindItemTypeFilterMode)Math.Clamp(rememberedState.ItemTypeFilterMode, 0, 2);
        _searchEditor.Restore(rememberedQuery, rememberedQuery.Length, -1);
        if (!string.IsNullOrEmpty(initialText))
            _searchEditor.InsertPastedText(initialText);

        // Publish the fully initialized scoped session to the hook thread only
        // after its host, lease, editor and folder state are all ready.
        _session = true;
        Volatile.Write(ref _sessionInitializationDeadlineTick, 0);
        _sessionActive = true;

        if (!ReinstallKeyboardHookForSessionInput())
        {
            ResetSessionState();
            _window?.Hide();
            return;
        }

        EnsureWindow(presentationTrace);
        _window!.SetExplicitPathPickerMode(true);
        _window.SetCurrentFolderPath(_sessionFolderPath);
        _window!.SetFilterMode((int)_itemFilter);
        _window.SetLocationFilterMode((int)_locationFilter);
        _window.SetItemTypeFilterMode((int)_itemTypeFilter);
        _window.SetQueryText(_sessionFolderDisplay, _typing, TypingHighlightNeedle(_typing));
        _window.PositionNearCursor();
        _window.SetResults([], deferFolderValidation ? "正在读取当前位置…" : "正在验证文件夹…",
            highlightNeedle: TypingHighlightNeedle(_typing));
        if (!deferFolderValidation)
        {
            var validationToken = Interlocked.Increment(ref _explicitScopeResolutionGeneration);
            _ = ValidateScopedFolderAsync(validationToken, normalized);
        }
        LogDiag($"快捷键/文件夹面板启动会话 folder={_sessionFolderPath} host=0x{_explicitSessionHostRoot:X}");
    }

    internal long OpenResolvingScopedFolder(IntPtr interactionTarget)
    {
        var fallback = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        OpenScopedFolder(fallback, interactionTarget, deferFolderValidation: true);
        if (!_session || !_isExplicitSession)
            return 0;

        var token = Interlocked.Increment(ref _explicitScopeResolutionGeneration);
        _sessionFolderResolving = true;
        _sessionFolderDisplay = "正在读取当前位置…";
        _queryGen++;
        _queryCts?.Cancel();
        _queryCts = null;
        _window?.SetCurrentFolderPath("");
        _window?.SetQueryText(_sessionFolderDisplay, _typing, TypingHighlightNeedle(_typing));
        _window?.SetResults([], "正在读取当前位置…", highlightNeedle: TypingHighlightNeedle(_typing));
        return token;
    }

    private async Task ValidateScopedFolderAsync(long token, string requestedFolder)
    {
        var resolved = await Task.Run(() =>
        {
            if (Directory.Exists(requestedFolder))
                return requestedFolder;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Directory.Exists(desktop) ? desktop : "";
        });

        if (token != Volatile.Read(ref _explicitScopeResolutionGeneration)
            || !_session
            || !_isExplicitSession)
        {
            return;
        }

        if (string.IsNullOrEmpty(resolved))
        {
            _sessionFolderResolving = false;
            _window?.SetResults([], "文件夹不可用", highlightNeedle: TypingHighlightNeedle(_typing));
            return;
        }

        _sessionFolderPath = resolved;
        _sessionFolderDisplay = resolved;
        _sessionFolderResolving = false;
        _window?.SetCurrentFolderPath(resolved);
        _window?.SetQueryText(resolved, _typing, TypingHighlightNeedle(_typing));
        ScheduleQuery();
    }

    internal void CompleteResolvingScopedFolder(
        long token,
        string folder,
        IntPtr interactionTarget)
    {
        if (token == 0
            || token != Volatile.Read(ref _explicitScopeResolutionGeneration)
            || !_session
            || !_isExplicitSession)
        {
            return;
        }

        string normalized;
        try { normalized = Path.GetFullPath(folder.Trim()); }
        catch { normalized = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); }

        _sessionFolderPath = normalized;
        _sessionFolderDisplay = normalized;
        _sessionFolderResolving = false;
        if (interactionTarget != IntPtr.Zero && Win32.IsWindow(interactionTarget))
        {
            _explicitSessionHostRoot = Win32.GetAncestor(interactionTarget, Win32.GA_ROOT);
            _explicitSessionInteractionTarget = interactionTarget;
        }
        _window?.SetCurrentFolderPath(normalized);
        _window?.SetQueryText(normalized, _typing, TypingHighlightNeedle(_typing));
        ScheduleQuery();
    }

    private async void BeginSessionAsync(
        IntPtr frame,
        string initialText,
        bool isDesktop,
        long sessionGeneration)
    {
        var presentationTrace = new PanelPresentationTrace("quickfind", "typing");
        // Publish and paint the session before querying Explorer's COM model.
        // A busy Explorer can otherwise make the first frame wait for the full
        // 1.5-second folder-discovery timeout.
        if (sessionGeneration != Volatile.Read(ref _sessionRequestGeneration))
            return;
        if (!_sessionActive
            || _sessionExplorerFrame != frame
            || _hasOtherClipboardXPanel?.Invoke() == true)
        {
            ResetSessionState();
            return;
        }

        _session = true;
        Volatile.Write(ref _sessionInitializationDeadlineTick, 0);
        _explicitSessionHostRoot = IntPtr.Zero;
        _explicitSessionInteractionTarget = IntPtr.Zero;
        _isExplicitSession = false;
        _sessionIsDesktop = isDesktop;
        _sessionExplorerFrame = frame;
        _sessionFolderResolving = !isDesktop;
        _sessionFolderPath = isDesktop
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : "";
        _sessionFolderDisplay = isDesktop ? _sessionFolderPath : "正在读取当前文件夹…";
        var operationStateKind = ExplorerQuickFindPanelOperationKind.Typing;
        var rememberedState = _settings.ShouldRememberExplorerQuickFindPanelOperationState(operationStateKind)
            ? _settings.PanelOperationStates.GetExplorerQuickFind(operationStateKind)
            : ExplorerQuickFindOperationState.DefaultFor(operationStateKind);
        var rememberedQuery = rememberedState.Query;
        _itemFilter = (ExplorerQuickFindFilterMode)Math.Clamp(rememberedState.FilterMode, 0, 3);
        _locationFilter = (ExplorerQuickFindLocationFilterMode)Math.Clamp(rememberedState.LocationFilterMode, 0, 2);
        _itemTypeFilter = (ExplorerQuickFindItemTypeFilterMode)Math.Clamp(rememberedState.ItemTypeFilterMode, 0, 2);
        _searchEditor.Restore(rememberedQuery, rememberedQuery.Length, -1);
        _searchEditor.InsertPastedText(initialText);

        // 消费异步初始化期间缓冲的字符
        if (_pendingChars.Count > 0)
        {
            foreach (var c in _pendingChars)
                _searchEditor.Insert(c);
            _pendingChars.Clear();
        }

        if (!ReinstallKeyboardHookForSessionInput())
        {
            ResetSessionState();
            _window?.Hide();
            return;
        }

        EnsureWindow(presentationTrace);
        _window!.SetExplicitPathPickerMode(false);
        _window.SetCurrentFolderPath(_sessionFolderPath);
        _window.SetFilterMode((int)_itemFilter);
        _window.SetLocationFilterMode((int)_locationFilter);
        _window.SetItemTypeFilterMode((int)_itemTypeFilter);
        _window!.SetQueryText(_sessionFolderDisplay, _typing, TypingHighlightNeedle(_typing));
        _window!.PositionNearExplorer(_sessionExplorerFrame);
        if (_sessionFolderResolving)
            _window.SetResults([], "正在读取当前文件夹…", highlightNeedle: TypingHighlightNeedle(_typing));
        else
            ScheduleQuery();
        LogDiag($"会话已显示 resolving={_sessionFolderResolving} folder={_sessionFolderPath} typing={_typing}");

        if (isDesktop)
        {
            LogDiag($"桌面场景，使用桌面目录 folder={_sessionFolderPath}");
            return;
        }

        string? folder = null;
        try
        {
            folder = await Task.Run(
                    () => FileManagerPathCollector.TryGetExplorerFolderIfForeground(frame))
                .WaitAsync(TimeSpan.FromMilliseconds(1_500));
        }
        catch (TimeoutException)
        {
            // Do not leave the keyboard owned by an initialization task
            // that can be delayed by a busy or hung Explorer COM server.
            LogDiag($"解析 Explorer 路径超时，回退全盘搜索 frame=0x{frame:X}");
        }
        catch { /* fall back to whole-disk search */ }

        // Folder discovery may return after Escape, or after another panel took
        // ownership. Never revive or mutate the superseded session.
        if (sessionGeneration != Volatile.Read(ref _sessionRequestGeneration)
            || !_session
            || !_sessionActive
            || _sessionExplorerFrame != frame
            || _hasOtherClipboardXPanel?.Invoke() == true)
        {
            return;
        }

        if (string.IsNullOrEmpty(folder))
        {
            _sessionFolderPath = "";
            _sessionFolderDisplay = "全盘";
            LogDiag($"非常规文件夹，全盘搜索 frame=0x{frame:X}");
        }
        else
        {
            try { _sessionFolderPath = Path.GetFullPath(folder.Trim()); }
            catch { _sessionFolderPath = folder; }
            _sessionFolderDisplay = _sessionFolderPath;
        }
        _sessionFolderResolving = false;
        _window?.SetCurrentFolderPath(_sessionFolderPath);
        _window?.SetQueryText(_sessionFolderDisplay, _typing, TypingHighlightNeedle(_typing));
        ScheduleQuery();
        LogDiag($"会话目录已解析 folder={_sessionFolderPath} typing={_typing}");
    }

    private async void BeginClipboardPasteSessionAsync(
        IntPtr frame,
        bool isDesktop,
        long sessionGeneration,
        ExplorerQuickFindPasteChord pasteChord)
    {
        var text = await TryReadSystemClipboardTextAsync(requireActiveSession: false);
        if (string.IsNullOrEmpty(text))
        {
            if (sessionGeneration == Volatile.Read(ref _sessionRequestGeneration))
                ResetSessionState();
            var fallback = _pasteFallbackRequested;
            if (fallback != null)
                _ = Task.Run(() => fallback(pasteChord));
            return;
        }

        if (ExplorerQuickFindPasteStartupPolicy.ShouldOpenExplicitPanel(isDesktop))
        {
            OpenScopedFolder(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                frame,
                initialText: text);
            return;
        }

        BeginSessionAsync(frame, text, isDesktop, sessionGeneration);
    }

    private void ProcessSessionKey(uint vk, bool shift = false)
    {
        if (!_session)
        {
            if (_sessionActive && vk is Win32.VK_ESCAPE or Win32.VK_BACK)
            {
                _sessionActive = false;
                _sessionExplorerFrame = IntPtr.Zero;
                _pendingChars.Clear();
            }
            return;
        }

        switch (vk)
        {
            case Win32.VK_ESCAPE:
                CloseDetailsOrEndSession();
                return;

            case Win32.VK_RETURN:
                OpenSelectedWithDefaultApp();
                return;

            case Win32.VK_UP:
                _window?.MoveSelection(-1, extendSelection: shift);
                return;

            case Win32.VK_DOWN:
                _window?.MoveSelection(1, extendSelection: shift);
                return;

            case Win32.VK_LEFT:
                _searchEditor.MoveCaretLeft(byUnit: false, extendSelection: shift);
                _window?.RefreshSearchEditor();
                return;

            case Win32.VK_RIGHT:
                _searchEditor.MoveCaretRight(byUnit: false, extendSelection: shift);
                _window?.RefreshSearchEditor();
                return;

            case 0x21: // Page Up
                _window?.MoveSelectionPage(-1);
                return;

            case 0x22: // Page Down
                _window?.MoveSelectionPage(1);
                return;

            case 0x24: // Home
                _searchEditor.MoveCaret(0, extendSelection: shift);
                _window?.RefreshSearchEditor();
                return;

            case 0x23: // End
                _searchEditor.MoveCaret(_typing.Length, extendSelection: shift);
                _window?.RefreshSearchEditor();
                return;

            case Win32.VK_DELETE:
                if (_searchEditor.DeleteForward(byUnit: false))
                    RefreshAfterSearchTextEdit();
                return;

            case Win32.VK_BACK:
                if (_searchEditor.DeleteBackward(byUnit: false))
                    RefreshAfterSearchTextEdit();
                return;
        }
    }

    private static string? TypingHighlightNeedle(string? typing) =>
        string.IsNullOrWhiteSpace(typing) ? null : typing.Trim();

    private void AppendChar(char ch)
    {
        if (!_session)
        {
            // 异步初始化期间到达的字符先缓冲
            if (_sessionActive)
                _pendingChars.Add(ch);
            return;
        }
        _searchEditor.Insert(ch);
        RefreshAfterSearchTextEdit();
    }

    // ===================== 会话管理 =====================

    private ExplorerQuickFindWindow EnsureWindowCreated()
    {
        if (_window != null) return _window;

        _window = new ExplorerQuickFindWindow(_searchEditor);
        _window.SetFilterMode((int)_itemFilter);
        _window.SetLocationFilterMode((int)_locationFilter);
        _window.SetItemTypeFilterMode((int)_itemTypeFilter);
        _window.UserClosed += OnWindowClosed;
        _window.PathPasteRequested += OnPathPasteRequested;
        _window.PathCopyRequested += OnPathCopyRequested;
        _window.ItemDefaultOpenRequested += OnItemDefaultOpenRequested;
        _window.ItemAdministratorOpenRequested += OnItemAdministratorOpenRequested;
        _window.ItemRevealRequested += OnItemRevealRequested;
        _window.OpenGhosttyRequested += OnOpenGhosttyRequested;
        _window.OpenGhosttyAdminRequested += OnOpenGhosttyAdminRequested;
        _window.OpenWindowsTerminalRequested += OnOpenWindowsTerminalRequested;
        _window.OpenWindowsTerminalAdminRequested += OnOpenWindowsTerminalAdminRequested;
        _window.OpenRioRequested += OnOpenRioRequested;
        _window.OpenRioAdminRequested += OnOpenRioAdminRequested;
        _window.OpenHelixRequested += OnOpenHelixRequested;
        _window.OpenZedRequested += OnOpenZedRequested;
        _window.OpenCodexResumeRequested += OnOpenCodexResumeRequested;
        _window.OpenCodexResumeAdminRequested += OnOpenCodexResumeAdminRequested;
        _window.OpenAgyRequested += OnOpenAgyRequested;
        _window.OpenAgyAdminRequested += OnOpenAgyAdminRequested;
        _window.FavoriteToggleRequested += OnFavoriteToggleRequested;
        _window.RecentRemoveRequested += OnRecentRemoveRequested;
        _window.FileTagsChangedRequested += OnFileTagsChangedRequested;
        _window.FileTransferRequested += OnFileTransferRequested;
        _window.ItemActionRequested += OnItemActionRequested;
        _window.FilterModeChanged += OnFilterModeChanged;
        _window.LocationFilterModeChanged += OnLocationFilterModeChanged;
        _window.ItemTypeFilterModeChanged += OnItemTypeFilterModeChanged;
        return _window;
    }

    private void EnsureWindow(PanelPresentationTrace presentationTrace)
    {
        var reused = _window != null;
        var window = EnsureWindowCreated();
        presentationTrace.Mark(reused ? "window_reused" : "window_constructed");
        window.ApplySettings(_settings);
        window.SetAvailableFileTags(_itemData.Snapshot().AllTags);
        window.BeginPresentationTrace(presentationTrace);
        presentationTrace.ObserveFirstRendering(window);
        if (!window.IsVisible)
        {
            window.Show();
            presentationTrace.Mark("show_returned", $"explicit={_isExplicitSession}");
            LogDiag($"Quick Find Show 返回 elapsedMs={presentationTrace.ElapsedMilliseconds} explicit={_isExplicitSession}");
        }
        else
        {
            presentationTrace.Mark("show_returned", $"explicit={_isExplicitSession} alreadyVisible=true");
        }
    }

    private void ScheduleWindowWarmUp()
    {
        _windowWarmUpOperation?.Abort();
        _windowWarmUpOperation = _dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                _windowWarmUpOperation = null;
                if (!_settings.ExplorerEverythingQuickFindEnabled
                    || _window?.IsVisible == true)
                {
                    return;
                }

                var window = EnsureWindowCreated();
                window.ApplySettings(_settings);
                window.SetAvailableFileTags(_itemData.Snapshot().AllTags);
                window.WarmUpFirstPresentation();
            });
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is ExplorerQuickFindWindow w)
        {
            w.UserClosed -= OnWindowClosed;
            w.PathPasteRequested -= OnPathPasteRequested;
            w.PathCopyRequested -= OnPathCopyRequested;
            w.ItemDefaultOpenRequested -= OnItemDefaultOpenRequested;
            w.ItemAdministratorOpenRequested -= OnItemAdministratorOpenRequested;
            w.ItemRevealRequested -= OnItemRevealRequested;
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
            w.FavoriteToggleRequested -= OnFavoriteToggleRequested;
            w.RecentRemoveRequested -= OnRecentRemoveRequested;
            w.FileTagsChangedRequested -= OnFileTagsChangedRequested;
            w.FileTransferRequested -= OnFileTransferRequested;
            w.ItemActionRequested -= OnItemActionRequested;
            w.FilterModeChanged -= OnFilterModeChanged;
            w.LocationFilterModeChanged -= OnLocationFilterModeChanged;
            w.ItemTypeFilterModeChanged -= OnItemTypeFilterModeChanged;
            if (_window == w)
                _window = null;
        }
        RememberCurrentOperationState();
        ResetSessionState();
    }

    private void OnPathPasteRequested(
        IReadOnlyList<string> paths,
        PanelPathTextFormat format) =>
        PastePaths(paths, format);

    private void OnPathCopyRequested(
        IReadOnlyList<string> paths,
        PanelPathTextFormat format) =>
        _ = CopyPathsAsync(paths, format);

    private void PasteSelectedPaths(PanelPathTextFormat format)
    {
        var paths = _window?.GetSelectedFullPaths();
        if (paths != null && paths.Count > 0)
            PastePaths(paths, format);
    }

    private void PastePaths(IReadOnlyList<string> paths, PanelPathTextFormat format)
    {
        if (!_isExplicitSession || paths == null || paths.Count == 0) return;
        var text = PanelPathTextFormatter.Format(paths, format);
        if (text.Length == 0) return;

        foreach (var path in paths)
            RecordPanelItemUse(path);
        var target = _explicitSessionInteractionTarget;
        EndSession(rememberQuery: false);
        if (_standalonePasteRequested != null && target != IntPtr.Zero)
            _ = _standalonePasteRequested(text, target);
    }

    internal static string FormatQuotedPaths(IEnumerable<string> paths) =>
        PanelPathTextFormatter.Format(paths, PanelPathTextFormat.QuotedFullPath);

    private async Task CopyPathsAsync(
        IReadOnlyList<string> paths,
        PanelPathTextFormat format)
    {
        if (_isExplicitSession || paths.Count == 0) return;
        var text = PanelPathTextFormatter.Format(paths, format);
        if (text.Length == 0) return;
        if (await FastClipboardTextWriter.TrySetAsync(
                _window?.NativeHandle ?? IntPtr.Zero,
                text))
        {
            foreach (var path in paths)
                RecordPanelItemUse(path);
        }
    }

    private void OnItemDefaultOpenRequested(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        OnItemDefaultOpenRequested([path]);
    }

    private void OnItemRevealRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        var frame = _sessionExplorerFrame;
        EndSession(rememberQuery: false);
        _ = Task.Run(() =>
        {
            foreach (var p in paths)
                NavigateAndSelect(frame, p, "Explorer");
        });
    }

    private void OnItemDefaultOpenRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        var frame = _sessionExplorerFrame;
        var inPlaceFolder = ExplorerQuickFindLaunchPolicy.TryGetFolderForInPlaceDefaultOpen(
            _isExplicitSession,
            _sessionIsDesktop,
            paths);
        EndSession(rememberQuery: false);
        _ = Task.Run(() =>
        {
            if (inPlaceFolder != null
                && TryNavigateFolderViaShellCom(frame, inPlaceFolder))
            {
                return;
            }
            foreach (var p in paths)
                OpenWithDefaultApp(p);
        });
    }

    private void OnItemAdministratorOpenRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() =>
        {
            foreach (var p in paths)
                OpenWithDefaultApp(p, elevated: true);
        });
    }

    private void OpenSelectedWithDefaultApp()
    {
        var paths = _window?.GetSelectedFullPaths();
        if (paths != null && paths.Count > 0)
            OnItemDefaultOpenRequested(paths);
    }

    private void OnOpenHelixRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithHelix(paths));
    }

    private void OpenSelectedWithHelix()
    {
        var paths = _window?.GetSelectedFullPaths();
        if (paths != null && paths.Count > 0)
            OnOpenHelixRequested(paths);
    }

    private void OnOpenZedRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithZed(paths));
    }

    private void OpenSelectedWithZed()
    {
        var paths = _window?.GetSelectedFullPaths();
        if (paths != null && paths.Count > 0)
            OnOpenZedRequested(paths);
    }

    private void OnOpenRioRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithRio(paths, elevated: false));
    }

    private void OnOpenGhosttyRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithGhostty(paths, elevated: false));
    }

    private void OnOpenGhosttyAdminRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithGhostty(paths, elevated: true));
    }

    private void OnOpenWindowsTerminalRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithWindowsTerminal(paths, elevated: false));
    }

    private void OnOpenWindowsTerminalAdminRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithWindowsTerminal(paths, elevated: true));
    }

    private void OnOpenRioAdminRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithRio(paths, elevated: true));
    }

    private void OnOpenCodexResumeRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p, projectUse: true);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithCodexResume(paths, elevated: false));
    }

    private void OnOpenCodexResumeAdminRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p, projectUse: true);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithCodexResume(paths, elevated: true));
    }

    private void OnOpenAgyRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p, projectUse: true);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithAgy(paths, elevated: false));
    }

    private void OnOpenAgyAdminRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            RecordPanelItemUse(p, projectUse: true);
        EndSession(rememberQuery: false);
        _ = Task.Run(() => ExternalEditorLauncher.OpenWithAgy(paths, elevated: true));
    }

    private void OpenSelectedWithRio()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenRioRequested(paths);
    }

    private void OpenSelectedWithRioAdmin()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenRioAdminRequested(paths);
    }

    private void OpenSelectedWithCodexResume()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenCodexResumeRequested(paths);
    }

    private void OpenSelectedWithCodexResumeAdmin()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenCodexResumeAdminRequested(paths);
    }

    private void OpenSelectedWithAgy()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenAgyRequested(paths);
    }

    private void OpenSelectedWithAgyAdmin()
    {
        var paths = _window?.GetSelectedFolderPaths();
        if (paths != null && paths.Count > 0)
            OnOpenAgyAdminRequested(paths);
    }

    private void OnFavoriteToggleRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        foreach (var p in paths)
            _itemData.ToggleFavorite(p);
        ScheduleQuery();
    }

    internal ExplorerQuickFavoriteService.StoreResult AddQuickFavorites(IReadOnlyList<string> paths)
    {
        var result = ExplorerQuickFavoriteService.AddToQuickFind(_itemData, paths);
        if (result.Changed && HasVisibleSession)
            ScheduleQuery();
        return result;
    }

    private void RecordPanelItemUse(string path, bool projectUse = false)
    {
        if (projectUse)
            _itemData.RecordProjectUse(path);
        else
            _itemData.RecordUse(path);

        if (Directory.Exists(path))
            _settings.RecordProjectFolderUse(path, "l");
    }

    private void OnRecentRemoveRequested(IReadOnlyList<string> paths)
    {
        if (paths == null || paths.Count == 0) return;
        var any = false;
        foreach (var p in paths)
        {
            if (_itemData.RemoveRecent(p))
                any = true;
        }
        if (any)
            ScheduleQuery();
    }

    private void OnFileTagsChangedRequested(
        IReadOnlyList<string> paths,
        TagMutationKind kind,
        string text,
        string? origin)
    {
        var files = paths.Where(path => !string.IsNullOrWhiteSpace(path) && !Directory.Exists(path)).ToArray();
        if (files.Length > 0
            && _itemData.MutateTags(
                files,
                kind,
                ExplorerQuickFindDataStore.ParseTags(text),
                origin))
        {
            _window?.SetAvailableFileTags(_itemData.Snapshot().AllTags);
            ScheduleQuery();
        }
    }

    private void OnFileTransferRequested(
        ShellFileTransferOperation operation,
        IReadOnlyList<string> paths)
    {
        if (!HasVisibleSession || paths.Count == 0) return;
        _fileTransferRequested?.Invoke(operation, paths);
    }

    private void OnItemActionRequested(
        ExplorerQuickFindItemAction action,
        IReadOnlyList<string> paths)
    {
        if (!HasVisibleSession || paths.Count == 0) return;
        switch (action)
        {
            case ExplorerQuickFindItemAction.CopyToClipboard:
                _ = CopyItemsToClipboardAsync(paths);
                break;
            case ExplorerQuickFindItemAction.CopyToCurrentFolder:
                _ = TransferItemsToCurrentFolderAsync(paths, ShellFileTransferOperation.Copy);
                break;
            case ExplorerQuickFindItemAction.MoveToCurrentFolder:
                _ = TransferItemsToCurrentFolderAsync(paths, ShellFileTransferOperation.Move);
                break;
        }
    }

    private async Task CopyItemsToClipboardAsync(IReadOnlyList<string> paths)
    {
        var sources = ShellFileTransferService.NormalizeSources(paths);
        if (sources.Count == 0) return;

        // Intentionally do not mark this as a ClipboardX self-write. The normal
        // clipboard monitor should ingest CF_HDROP as an EntryType.Files record,
        // making the action immediately available in Ctrl+Alt+V's Files tab.
        var owner = _window?.NativeHandle ?? IntPtr.Zero;
        if (!await FastClipboardFileDropWriter.TrySetAsync(owner, sources))
        {
            LocalizedMessageBox.Show(
                "未能将所选文件或文件夹复制到剪贴板。",
                "ClipboardX",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
            return;
        }

        foreach (var path in sources)
            RecordPanelItemUse(path);
    }

    private async Task TransferItemsToCurrentFolderAsync(
        IReadOnlyList<string> paths,
        ShellFileTransferOperation operation)
    {
        if (_currentFolderTransferActive) return;
        var destination = _sessionFolderPath;
        var sources = ExplorerQuickFindCurrentFolderTransferPlanner.PrepareSources(
            paths,
            destination,
            operation);
        if (sources.Count == 0)
        {
            LocalizedMessageBox.Show(
                operation == ShellFileTransferOperation.Move
                    ? "所选项目已在当前目录中，或无法移动到该目录。"
                    : "没有可复制到当前目录的文件或文件夹。",
                "ClipboardX",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
            return;
        }

        _currentFolderTransferActive = true;
        SetTargetFolderOverlayActive(true);
        try
        {
            var result = await ShellFileTransferService.ExecuteAsync(
                sources,
                destination,
                operation,
                _window?.NativeHandle ?? IntPtr.Zero);
            _itemData.ApplyTransferResult(operation, result);
            if (HasVisibleSession)
                ScheduleQuery();
            if (!result.Succeeded)
            {
                var message = result.Aborted
                    ? operation == ShellFileTransferOperation.Move
                        ? UiLanguage.T("移动操作已取消。")
                        : UiLanguage.T("复制操作已取消。")
                    : string.Format(
                        UiLanguage.T(operation == ShellFileTransferOperation.Move
                            ? "移动操作未完成（错误 {0}）。"
                            : "复制操作未完成（错误 {0}）。"),
                        result.ErrorCode);
                LocalizedMessageBox.Show(
                    message,
                    "ClipboardX",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
            }
        }
        finally
        {
            _currentFolderTransferActive = false;
            SetTargetFolderOverlayActive(false);
        }
    }

    internal void ApplyFileTransferResult(
        ShellFileTransferOperation operation,
        ShellFileTransferResult result)
    {
        _itemData.ApplyTransferResult(operation, result);
        if (_dispatcher.CheckAccess())
            ScheduleQuery();
        else
            _dispatcher.BeginInvoke(ScheduleQuery);
    }

    private void RequestSelectedFileTransfer(ShellFileTransferOperation operation) =>
        _window?.RequestFileTransfer(operation);

    private void OnFilterModeChanged(int mode)
    {
        var next = (ExplorerQuickFindFilterMode)Math.Clamp(mode, 0, 3);
        if (_itemFilter == next) return;
        _itemFilter = next;
        ScheduleQuery();
    }

    private void SetFilterModeFromKeyboard(int mode)
    {
        mode = Math.Clamp(mode, 0, 3);
        if (_window != null)
            _window.SetFilterMode(mode);
        else
            OnFilterModeChanged(mode);
    }

    private void CycleFilterMode(int delta)
    {
        var count = Enum.GetValues<ExplorerQuickFindFilterMode>().Length;
        SetFilterModeFromKeyboard(((int)_itemFilter + delta + count) % count);
    }

    private void OnLocationFilterModeChanged(int mode)
    {
        var next = (ExplorerQuickFindLocationFilterMode)Math.Clamp(mode, 0, 2);
        if (_locationFilter == next) return;
        _locationFilter = next;
        ScheduleQuery();
    }

    private void SetLocationFilterModeFromKeyboard(int mode)
    {
        mode = Math.Clamp(mode, 0, 2);
        if (_window != null)
            _window.SetLocationFilterMode(mode);
        else
            OnLocationFilterModeChanged(mode);
    }

    private void OnItemTypeFilterModeChanged(int mode)
    {
        var next = (ExplorerQuickFindItemTypeFilterMode)Math.Clamp(mode, 0, 2);
        if (_itemTypeFilter == next) return;
        _itemTypeFilter = next;
        ScheduleQuery();
    }

    private void SetItemTypeFilterModeFromKeyboard(int mode)
    {
        mode = Math.Clamp(mode, 0, 2);
        if (_window != null)
            _window.SetItemTypeFilterMode(mode);
        else
            OnItemTypeFilterModeChanged(mode);
    }

    private void SetFilterShortcutFromKeyboard(ExplorerQuickFindFilterShortcut shortcut)
    {
        switch (shortcut.Axis)
        {
            case ExplorerQuickFindFilterAxis.Primary:
                SetFilterModeFromKeyboard(shortcut.Index);
                break;
            case ExplorerQuickFindFilterAxis.Location:
                SetLocationFilterModeFromKeyboard(shortcut.Index);
                break;
            case ExplorerQuickFindFilterAxis.ItemType:
                SetItemTypeFilterModeFromKeyboard(shortcut.Index);
                break;
        }
    }

    private void ToggleSelectedFavorite() =>
        _window?.ExecuteToggleFavorite();

    private void RemoveSelectedRecent() =>
        _window?.ExecuteRemoveRecent();

    private void QuickSelectAndActivate(int index)
    {
        if (!_session || _window == null) return;
        var path = _window.GetFullPathByIndex(index);
        if (string.IsNullOrEmpty(path)) return;
        OnItemDefaultOpenRequested(path);
    }

    private void EndSession() => EndSession(rememberQuery: true);

    private void EndSession(bool rememberQuery)
    {
        var operationStateKind = CurrentOperationStateKind;
        if (rememberQuery)
            RememberCurrentOperationState(operationStateKind);
        else
            _settings.PanelOperationStates.ClearExplorerQuickFind(operationStateKind);
        ResetSessionState(releaseSequentialParent: false);
        if (_window != null)
        {
            _window.DismissTransientPopups();
            _window.Hide();
        }
        ReleaseSequentialParent();
    }

    private ExplorerQuickFindPanelOperationKind CurrentOperationStateKind =>
        _isExplicitSession
            ? ExplorerQuickFindPanelOperationKind.Hotkey
            : ExplorerQuickFindPanelOperationKind.Typing;

    private void RememberCurrentOperationState() =>
        RememberCurrentOperationState(CurrentOperationStateKind);

    private void RememberCurrentOperationState(ExplorerQuickFindPanelOperationKind kind)
    {
        if (_settings.ShouldRememberExplorerQuickFindPanelOperationState(kind))
            _settings.PanelOperationStates.SetExplorerQuickFind(
                kind,
                _typing,
                (int)_itemFilter,
                (int)_locationFilter,
                (int)_itemTypeFilter);
        else
            _settings.PanelOperationStates.ClearExplorerQuickFind(kind);
    }

    private void ResetSessionState(bool releaseSequentialParent = true)
    {
        Interlocked.Increment(ref _sessionRequestGeneration);
        Interlocked.Increment(ref _explicitScopeResolutionGeneration);
        StopVerticalNavigationRepeat();
        _clipboardOverlayActive = false;
        _targetFolderOverlayActive = false;
        _session = false;
        _sessionActive = false;
        Volatile.Write(ref _sessionInitializationDeadlineTick, 0);
        _sessionExplorerFrame = IntPtr.Zero;
        _explicitSessionHostRoot = IntPtr.Zero;
        _explicitSessionInteractionTarget = IntPtr.Zero;
        _isExplicitSession = false;
        _sessionIsDesktop = false;
        _sessionFolderPath = "";
        _sessionFolderDisplay = "";
        _sessionFolderResolving = false;
        _searchEditor.Reset();
        _pendingChars.Clear();
        _modifierLatch = 0;
        _queryGen++;
        _queryCts?.Cancel();
        _queryCts = null;
        if (releaseSequentialParent)
            ReleaseSequentialParent();
    }

    private void ReleaseSequentialParent()
    {
        Interlocked.Exchange(ref _sequentialParentWindow, 0);
        Interlocked.Exchange(ref _sequentialParentLease, null)?.Dispose();
    }

    private void ResetExpiredSessionInitialization(long expiredGeneration)
    {
        if (expiredGeneration != Volatile.Read(ref _sessionRequestGeneration)
            || _sessionActive)
        {
            return;
        }

        ResetSessionState();
    }

    // ===================== Everything 查询 =====================

    private void RefreshAfterSearchTextEdit()
    {
        _window?.SetQueryText(_sessionFolderDisplay, _typing, TypingHighlightNeedle(_typing));
        ScheduleQuery();
    }

    private void ApplySearchEditCommand(SearchEditKeyCommandResolver.Command command)
    {
        switch (command.Kind)
        {
            case SearchEditKeyCommandResolver.CommandKind.MoveBoundary:
                _searchEditor.MoveCaret(command.Value == 0 ? 0 : _typing.Length, command.Shift);
                _window?.RefreshSearchEditor();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Paste:
                _ = PasteSystemClipboardIntoSearchAsync();
                break;
            case SearchEditKeyCommandResolver.CommandKind.SelectAll:
                _searchEditor.SelectAll();
                _window?.RefreshSearchEditor();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Copy:
                if (_searchEditor.TryGetSelection(out _, out _))
                    _ = CopySearchSelectionAsync();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Cut:
                _ = CutSearchSelectionAsync();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Redo:
                if (_searchEditor.Redo()) RefreshAfterSearchTextEdit();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Undo:
                if (_searchEditor.Undo()) RefreshAfterSearchTextEdit();
                break;
            case SearchEditKeyCommandResolver.CommandKind.MoveCaret:
                if (command.Value < 0)
                    _searchEditor.MoveCaretLeft(byUnit: true, command.Shift);
                else
                    _searchEditor.MoveCaretRight(byUnit: true, command.Shift);
                _window?.RefreshSearchEditor();
                break;
            case SearchEditKeyCommandResolver.CommandKind.Delete:
                var changed = command.Value < 0
                    ? _searchEditor.DeleteBackward(byUnit: true)
                    : _searchEditor.DeleteForward(byUnit: true);
                if (changed) RefreshAfterSearchTextEdit();
                break;
        }
    }

    private async Task PasteSystemClipboardIntoSearchAsync()
    {
        var text = await TryReadSystemClipboardTextAsync(requireActiveSession: true);
        if (_searchEditor.InsertPastedText(text))
            RefreshAfterSearchTextEdit();
    }

    private async Task<string?> TryReadSystemClipboardTextAsync(bool requireActiveSession)
    {
        for (var attempt = 0; attempt < 5 && (!requireActiveSession || _sessionActive); attempt++)
        {
            try
            {
                return ClipboardSearchTextReader.TryRead();
            }
            catch (ExternalException)
            {
                if (attempt == 4) return null;
                await Task.Delay(25);
            }
        }

        return null;
    }

    private async Task CopySearchSelectionAsync()
    {
        if (!_searchEditor.TryGetSelection(out var start, out var end)) return;
        await FastClipboardTextWriter.TrySetAsync(
            _window?.NativeHandle ?? IntPtr.Zero,
            _typing[start..end]);
    }

    private async Task CutSearchSelectionAsync()
    {
        if (!_searchEditor.TryGetSelection(out var start, out var end)) return;
        var expected = _searchEditor.Capture();
        if (!await FastClipboardTextWriter.TrySetAsync(
                _window?.NativeHandle ?? IntPtr.Zero,
                _typing[start..end])) return;
        if (_searchEditor.Capture() != expected) return;
        if (_searchEditor.DeleteRange(start, end))
            RefreshAfterSearchTextEdit();
    }
}

