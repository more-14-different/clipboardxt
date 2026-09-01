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
    public void LowLevelKeyboardHook_DoesNotInferOwnershipFromDownstreamResult()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");

        Assert.DoesNotContain("TrackConsumedKeyDown", hookSource);
        Assert.Contains("var downstreamResult = PassThrough();", hookSource);
        Assert.Contains("if (downstreamResult != IntPtr.Zero)", hookSource);
        Assert.Contains("forwardKeyUpToNextHook: true", hookSource);
    }

    [Fact]
    public void ActiveSession_ClaimsVerticalNavigationBeforeDownstreamHooks()
    {
        var hookSource = ReadControllerPartialSource("ExplorerQuickFindController.Hooks.cs");
        var exclusiveNavigation = hookSource.IndexOf(
            "&& kb.vkCode is Win32.VK_UP or Win32.VK_DOWN)",
            StringComparison.Ordinal);
        var downstreamFirstRefusal = hookSource.IndexOf(
            "var downstreamResult = PassThrough();",
            StringComparison.Ordinal);

        Assert.True(exclusiveNavigation >= 0);
        Assert.True(downstreamFirstRefusal > exclusiveNavigation);
        Assert.Contains(
            "ProcessSessionKey(kb.vkCode, shift));\n            return SuppressPhysicalKeyDown(kb.vkCode);",
            hookSource);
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
