using System.IO;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindHookLifecycleStructureTests
{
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
    public void LowLevelKeyboardHook_ReadsEventDrivenForegroundSnapshot()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var contextSource = ReadControllerPartialSource("ExplorerQuickFindController.ForegroundContext.cs");

        Assert.Contains("ReadForegroundContext()", hookSource);
        Assert.DoesNotContain("Win32.GetForegroundWindow", hookSource);
        Assert.DoesNotContain("TryFindExplorerCabinetFrame", hookSource);
        Assert.DoesNotContain("QuickCheckFocusNotEditBox", hookSource);
        Assert.Contains("EVENT_SYSTEM_FOREGROUND", ReadControllerSource());
        Assert.Contains("EVENT_OBJECT_FOCUS", ReadControllerSource());
        Assert.Contains("TryFindExplorerCabinetFrame", contextSource);
        Assert.Contains("QuickCheckFocusNotEditBox", contextSource);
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
            "ProcessSessionKey(kb.vkCode, shift));\n            return SuppressPhysicalKeyDown(kb.vkCode);",
            sessionHandler);
        Assert.Contains("_dispatcher.BeginInvoke(() => AppendChar(ch));", sessionHandler);
    }

    [Fact]
    public void SequentialParentLease_RoutesTypingBeforeForegroundSnapshotFallback()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var sequentialRoute = hookSource.IndexOf(
            "if (_sessionActive && sequentialParentLease != null)",
            StringComparison.Ordinal);
        var foregroundFallback = hookSource.IndexOf(
            "if (foreground.IsOwnProcess)",
            StringComparison.Ordinal);

        Assert.True(sequentialRoute >= 0);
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

    private static string ReadControllerSource() =>
        File.ReadAllText(ControllerPath()).ReplaceLineEndings("\n");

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
