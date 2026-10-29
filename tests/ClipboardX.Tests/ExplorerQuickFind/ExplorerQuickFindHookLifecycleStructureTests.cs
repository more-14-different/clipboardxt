using System.IO;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindHookLifecycleStructureTests
{
    [Fact]
    public void FileTagEditorState_IsHookThreadSafeAndDoesNotReadWpfPopupState()
    {
        var root = FindRepositoryRoot();
        var windowSource = File.ReadAllText(Path.Combine(
            root,
            "src",
            "ClipboardX.Windows",
            "Presentation",
            "ExplorerQuickFind",
            "ExplorerQuickFindWindow.FileTags.cs"));
        var stateSource = File.ReadAllText(Path.Combine(
            root,
            "src",
            "ClipboardX.Windows",
            "Presentation",
            "ExplorerQuickFind",
            "ExplorerQuickFindWindow.xaml.cs"));

        Assert.Contains("private volatile bool _isFileTagEditorOpen;", stateSource);
        Assert.Contains("internal bool IsFileTagEditorOpen => _isFileTagEditorOpen;", windowSource);
        Assert.DoesNotContain("IsFileTagEditorOpen => FileTagEditPopup.IsOpen", windowSource);
    }

    [Fact]
    public void ActiveSessionHookFailure_SuppressesOwnedPhysicalKeys()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");

        Assert.Contains("return o.HandleActiveSessionHookFailure(nCode, wParam, lParam);", hookSource);
        Assert.Contains("if (nCode < 0\n            || !_sessionActive", hookSource);
        Assert.Contains(
            "return SuppressPhysicalKeyDown(kb.vkCode, forwardKeyUpToNextHook: true);",
            hookSource);
    }

    [Fact]
    public void LowLevelKeyboardHook_IsInstalledAndRemovedOnDedicatedHookThread()
    {
        var source = ReadControllerSource();

        Assert.Contains("GlobalHookDispatcher.Dispatcher", source);
        Assert.Contains("InvokeOnHookThread(() =>\n        {\n            if (_hook != IntPtr.Zero) return;", source);
        Assert.Contains("InvokeOnHookThread(() =>\n        {\n            if (_hook != IntPtr.Zero\n                && !Win32.UnhookWindowsHookEx(_hook))", source);
        Assert.Contains("Win32.SetWindowsHookEx(", source);
        Assert.Contains("Win32.UnhookWindowsHookEx(_hook)", source);
    }

    [Fact]
    public void EachVisibleSession_ReinstallsHookToClaimNewestInputOwnership()
    {
        var controllerSource = ReadControllerSource();
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");

        Assert.Contains("private bool ReinstallKeyboardHookForSessionInput()", controllerSource);
        Assert.Contains("var replacement = Win32.SetWindowsHookEx(", controllerSource);
        Assert.Contains("Win32.UnhookWindowsHookEx(previous)", controllerSource);

        var scopedStart = sessionSource.IndexOf(
            "internal void OpenScopedFolder(",
            StringComparison.Ordinal);
        var typedStart = sessionSource.IndexOf(
            "private async void BeginSessionAsync(",
            scopedStart,
            StringComparison.Ordinal);
        var processKeyStart = sessionSource.IndexOf(
            "private void ProcessSessionKey(",
            typedStart,
            StringComparison.Ordinal);
        var scopedSession = sessionSource[scopedStart..typedStart];
        var typedSession = sessionSource[typedStart..processKeyStart];

        AssertSessionReclaimsHookBeforeShowing(scopedSession, "_sessionActive = true;");
        AssertSessionReclaimsHookBeforeShowing(typedSession, "_session = true;");
    }

    [Fact]
    public void ScopedFolder_ShowsBeforeAsynchronousDirectoryValidation()
    {
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");
        var scopedStart = sessionSource.IndexOf("internal void OpenScopedFolder(", StringComparison.Ordinal);
        var validationStart = sessionSource.IndexOf(
            "private async Task ValidateScopedFolderAsync(",
            scopedStart,
            StringComparison.Ordinal);
        var scopedSession = sessionSource[scopedStart..validationStart];

        Assert.Contains("EnsureWindow(presentationTrace);", scopedSession);
        Assert.Contains("_ = ValidateScopedFolderAsync(validationToken, normalized);", scopedSession);
        Assert.DoesNotContain("Directory.Exists", scopedSession);
        Assert.Contains("await Task.Run(() =>", sessionSource[validationStart..]);
    }

    [Fact]
    public void ResolvingScopedFolder_CompletesTheVisibleSessionInPlace()
    {
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");
        var completeStart = sessionSource.IndexOf(
            "internal void CompleteResolvingScopedFolder(",
            StringComparison.Ordinal);
        var typedStart = sessionSource.IndexOf(
            "private async void BeginSessionAsync(",
            completeStart,
            StringComparison.Ordinal);
        var completion = sessionSource[completeStart..typedStart];

        Assert.Contains("_sessionFolderPath = normalized;", completion);
        Assert.Contains("_sessionFolderResolving = false;", completion);
        Assert.Contains("ScheduleQuery();", completion);
        Assert.DoesNotContain("OpenScopedFolder(", completion);
        Assert.DoesNotContain("Directory.Exists", completion);
    }

    [Fact]
    public void LowLevelKeyboardHook_ReadsEventDrivenForegroundSnapshot()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var contextSource = ReadControllerPartialSource("ExplorerQuickFindController.ForegroundContext.cs");

        Assert.Contains("ReadForegroundContext()", hookSource);
        Assert.DoesNotContain("Win32.GetForegroundWindow", hookSource);
        Assert.DoesNotContain("TryFindExplorerCabinetFrame", hookSource);
        var startupProbe = hookSource[hookSource.IndexOf(
            "private IntPtr TryStartSessionInHook(", StringComparison.Ordinal)..];
        var liveFocusCheck = startupProbe.IndexOf("if (!QuickCheckFocusNotEditBox(frame))", StringComparison.Ordinal);
        var claimInput = startupProbe.IndexOf("_sessionActive = true;", StringComparison.Ordinal);
        Assert.True(liveFocusCheck >= 0 && claimInput > liveFocusCheck);
        Assert.Contains("EVENT_SYSTEM_FOREGROUND", ReadControllerSource());
        Assert.Contains("EVENT_OBJECT_FOCUS", ReadControllerSource());
        Assert.Contains("TryFindExplorerCabinetFrame", contextSource);
        Assert.Contains("QuickCheckFocusNotEditBox", contextSource);
    }

    [Fact]
    public void RenameProtection_UsesEventDrivenContextAndLeavesTheF2KeyUntouched()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");

        Assert.Contains("kb.vkCode == 0x71 // F2", hookSource);
        Assert.Contains("_lastRenameF2Host", hookSource);
        Assert.Contains("_lastRenameF2Tick", hookSource);
        Assert.Contains("ExplorerQuickFindRenamePolicy.ShouldSuppressStart(", hookSource);
        Assert.DoesNotContain("Win32.GetForegroundWindow", hookSource);
    }

    [Fact]
    public void ActiveSession_AppliesTypingContextPolicyWithExplicitScopeIdentity()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sessionHandlerStart = hookSource.IndexOf(
            "private IntPtr HandleSessionKeyInHook(",
            StringComparison.Ordinal);
        var startupProbeStart = hookSource.IndexOf(
            "private IntPtr TryStartSessionInHook(",
            StringComparison.Ordinal);
        var sessionHandler = hookSource[sessionHandlerStart..startupProbeStart];

        Assert.Contains(
            "ExplorerQuickFindForegroundPolicy.ShouldReleaseActiveSessionForTypingContext(",
            sessionHandler);
        Assert.Contains(
            "isExplicitlyScoped: _explicitSessionHostRoot != IntPtr.Zero",
            sessionHandler);
        Assert.Contains("_dispatcher.BeginInvoke(EndSession);", sessionHandler);
        Assert.Contains("return PassThrough();", sessionHandler);
    }

    [Fact]
    public void OwnProcessForeground_RoutesExplicitSessionBeforeEscapeFallback()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var ownProcessStart = hookSource.IndexOf(
            "if (foreground.IsOwnProcess)",
            StringComparison.Ordinal);
        var activeExternalStart = hookSource.IndexOf(
            "if (_sessionActive)\n            return HandleSessionKeyInHook(foreground, kb);",
            ownProcessStart,
            StringComparison.Ordinal);
        var ownProcessBranch = hookSource[ownProcessStart..activeExternalStart];

        var routePolicy = ownProcessBranch.IndexOf(
            "ExplorerQuickFindForegroundPolicy.ShouldRouteOwnProcessSessionToActiveHandler(",
            StringComparison.Ordinal);
        var escapeFallback = ownProcessBranch.IndexOf(
            "if (_sessionActive && kb.vkCode == Win32.VK_ESCAPE)",
            StringComparison.Ordinal);

        Assert.True(routePolicy >= 0);
        Assert.True(escapeFallback > routePolicy);
        Assert.Contains(
            "isExplicitlyScoped: _explicitSessionHostRoot != IntPtr.Zero",
            ownProcessBranch);
        Assert.Contains(
            "return HandleSessionKeyInHook(foreground, kb);",
            ownProcessBranch);
    }

    [Fact]
    public void StartupTypingProbe_GivesDownstreamHooksFirstRefusal()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var startupProbe = hookSource[hookSource.IndexOf(
            "private IntPtr TryStartSessionInHook(",
            StringComparison.Ordinal)..];

        Assert.DoesNotContain("TrackConsumedKeyDown", hookSource);
        Assert.Contains("var downstreamResult = PassThrough();", startupProbe);
        Assert.Contains("if (downstreamResult != IntPtr.Zero)", startupProbe);
        Assert.Contains("forwardKeyUpToNextHook: true", hookSource);
    }

    [Fact]
    public void ActiveSession_DoesNotOfferOwnedInputToDownstreamHooks()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sessionHandlerStart = hookSource.IndexOf(
            "private IntPtr HandleSessionKeyInHook(",
            StringComparison.Ordinal);
        var startupProbeStart = hookSource.IndexOf(
            "private IntPtr TryStartSessionInHook(",
            StringComparison.Ordinal);
        var sessionHandler = hookSource[sessionHandlerStart..startupProbeStart];

        Assert.DoesNotContain("var downstreamResult = PassThrough();", sessionHandler);
        Assert.DoesNotContain("if (downstreamResult != IntPtr.Zero)", sessionHandler);
        Assert.Contains(
            "BeginVerticalNavigationKeyDown(kb.vkCode, shift));\n            return SuppressPhysicalKeyDown(kb.vkCode);",
            sessionHandler);
        Assert.Contains("_dispatcher.BeginInvoke(() => AppendChar(ch));", sessionHandler);
    }

    [Fact]
    public void ActiveSession_RepeatsOwnedVerticalNavigationUntilMatchingKeyUp()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var repeatSource = ReadControllerPartialSource(
            "ExplorerQuickFindController.NavigationRepeat.cs");
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");

        Assert.Contains(
            "_dispatcher.BeginInvoke(() => EndVerticalNavigationKeyUp(kb.vkCode));",
            hookSource);
        Assert.Contains("new DispatcherTimer(", repeatSource);
        Assert.Contains("SystemParameters.KeyboardDelay", repeatSource);
        Assert.Contains("SystemParameters.KeyboardSpeed", repeatSource);
        Assert.Contains("ProcessSessionKey(", repeatSource);
        Assert.Contains("StopVerticalNavigationRepeat();", sessionSource);
    }

    [Fact]
    public void SequentialParentLease_RoutesTypingBeforeGenericPanelAndForegroundFallbacks()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sequentialRoute = hookSource.IndexOf(
            "if (_sessionActive && sequentialParentLease != null)",
            StringComparison.Ordinal);
        var genericPanelFallback = hookSource.IndexOf(
            "if (_hasOtherClipboardXPanel?.Invoke() == true)",
            StringComparison.Ordinal);
        var foregroundFallback = hookSource.IndexOf(
            "if (foreground.IsOwnProcess)",
            StringComparison.Ordinal);

        Assert.True(sequentialRoute >= 0);
        Assert.True(genericPanelFallback > sequentialRoute);
        Assert.True(foregroundFallback > sequentialRoute);
        Assert.Contains(
            "if (sequentialParentLease.OwnsInput)\n                return HandleSessionKeyInHook(",
            hookSource);
        Assert.Contains(
            "sequentialInputOwnerConfirmed: true",
            hookSource);
        Assert.Contains(
            "if (!sequentialInputOwnerConfirmed && !IsStillTargetExplorer(foreground))",
            hookSource);
    }

    [Fact]
    public void ScopedSession_PublishesActiveFlagAfterLeaseHostAndEditorState()
    {
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");
        var leasePublish = sessionSource.IndexOf(
            "Volatile.Write(ref _sequentialParentLease, sequentialParentLease);",
            StringComparison.Ordinal);
        var editorRestore = sessionSource.IndexOf(
            "_searchEditor.Restore(rememberedQuery, rememberedQuery.Length, -1);",
            StringComparison.Ordinal);
        var activePublish = sessionSource.IndexOf(
            "_sessionActive = true;",
            editorRestore,
            StringComparison.Ordinal);

        Assert.True(leasePublish >= 0);
        Assert.True(editorRestore > leasePublish);
        Assert.True(activePublish > editorRestore);
    }

    [Fact]
    public void CharacterTranslation_ReconcilesHookModifierStateBeforeToUnicode()
    {
        var diagnosticsSource = ReadControllerPartialSource(
            "ExplorerQuickFindController.ContextKeyboardDiagnostics.cs");
        var reconcile = diagnosticsSource.IndexOf(
            "KeyboardCharacterKeyState.ReconcileModifiers(",
            StringComparison.Ordinal);
        var translate = diagnosticsSource.IndexOf(
            "Win32.ToUnicode(",
            StringComparison.Ordinal);

        Assert.True(reconcile >= 0);
        Assert.True(translate > reconcile);
    }

    [Fact]
    public void SessionStartup_BypassesSharedExplorerPathCache()
    {
        var collectorSource = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Features", "FileJump",
                "FileManagerPathCollector.WindowResolution.cs"))
            .ReplaceLineEndings("\n");
        var methodStart = collectorSource.IndexOf(
            "public static string? TryGetExplorerFolderIfForeground(",
            StringComparison.Ordinal);
        Assert.True(methodStart >= 0);
        var method = collectorSource[methodStart..];

        Assert.Contains("ExplorerPathResolveOptions.FreshRead", method);
        Assert.DoesNotContain("ExplorerPathResolveOptions.CachedRead", method);
    }

    [Fact]
    public void EnterAndCtrlEnter_HaveIndependentExplicitAndTypingSessionBehavior()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");

        Assert.Contains("ctrl && !alt && !win && kb.vkCode == Win32.VK_RETURN", hookSource);
        Assert.Contains("if (_isExplicitSession)", hookSource);
        Assert.Contains("() => PasteSelectedPaths(PanelPathTextFormat.QuotedFullPath)", hookSource);
        Assert.Contains("() => _window?.ExecuteCopyPathFormat(PanelPathTextFormat.QuotedFullPath)", hookSource);

        var returnCase = sessionSource.IndexOf("case Win32.VK_RETURN:", StringComparison.Ordinal);
        Assert.True(returnCase >= 0);
        var returnSection = sessionSource[returnCase..(returnCase + 120)];
        Assert.Contains("OpenSelectedWithDefaultApp();", returnSection);
        Assert.DoesNotContain("PasteSelectedPaths", returnSection);
    }

    [Fact]
    public void AltHAndAltZ_RoutesToOpenHelixAndZedRespectively()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");

        Assert.Contains("!ctrl && alt && !win && kb.vkCode == 0x48", hookSource);
        Assert.Contains("_dispatcher.BeginInvoke(OpenSelectedWithHelix);", hookSource);

        Assert.Contains("!ctrl && alt && !win && kb.vkCode == 0x5A", hookSource);
        Assert.Contains("_dispatcher.BeginInvoke(OpenSelectedWithZed);", hookSource);

        Assert.Contains("OpenSelectedWithHelix()", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithHelix(", sessionSource);
        Assert.Contains("OpenSelectedWithZed()", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithZed(", sessionSource);
    }

    [Fact]
    public void CtrlNumberKeys_RouteToDefaultOpenAction()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");

        Assert.Contains("ctrl && !alt && !win && kb.vkCode >= 0x31 && kb.vkCode <= 0x39", hookSource);
        Assert.Contains("_dispatcher.BeginInvoke(() => QuickSelectAndActivate(idx));", hookSource);

        var methodStart = sessionSource.IndexOf("private void QuickSelectAndActivate(int index)", StringComparison.Ordinal);
        Assert.True(methodStart >= 0);
        var method = sessionSource[methodStart..(methodStart + 250)];
        Assert.Contains("OnItemDefaultOpenRequested(path);", method);
        Assert.DoesNotContain("NavigateAndSelect(", method);
    }

    [Fact]
    public void DefaultOpen_ReusesTypingExplorerForSingleFolderButNotDesktop()
    {
        var sessionSource = ReadControllerPartialSource("ExplorerQuickFindController.Session.cs");
        var navigationSource = ReadControllerPartialSource("ExplorerQuickFindController.Navigation.cs");

        Assert.Contains("_sessionIsDesktop = isDesktop;", sessionSource);
        Assert.Contains("TryGetFolderForInPlaceDefaultOpen(", sessionSource);
        Assert.Contains("TryNavigateFolderViaShellCom(frame, inPlaceFolder)", sessionSource);
        Assert.Contains("\"Navigate\"", navigationSource);
    }

    [Fact]
    public void QuickFindPlacement_EnforcesScreenWorkAreaCollisionClamping()
    {
        var placementSource = ReadControllerPartialSource("..\\..\\Presentation\\ExplorerQuickFind\\ExplorerQuickFindWindow.Placement.cs");

        Assert.Contains("ClampDimension(", placementSource);
        Assert.Contains("IsDesktopWindow(", placementSource);
        Assert.Contains("EnsureWithinScreenBounds()", placementSource);
    }

    private static string ReadControllerSource() =>
        File.ReadAllText(ControllerPath()).ReplaceLineEndings("\n");

    private static void AssertSessionReclaimsHookBeforeShowing(
        string source,
        string publicationMarker)
    {
        var publish = source.IndexOf(publicationMarker, StringComparison.Ordinal);
        var reclaim = source.IndexOf(
            "ReinstallKeyboardHookForSessionInput()",
            publish,
            StringComparison.Ordinal);
        var show = source.IndexOf("EnsureWindow(", reclaim, StringComparison.Ordinal);

        Assert.True(publish >= 0 && reclaim > publish && show > reclaim);
    }

    private static string ReadControllerPartialSource(string fileName) =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(ControllerPath())!, fileName))
            .ReplaceLineEndings("\n");

    private static string ControllerPath() => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind",
        "ExplorerQuickFindController.cs");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
