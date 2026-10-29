using System.IO;

namespace ClipboardX.Tests;

public sealed class PopupKeyboardHookOwnershipStructureTests
{
    [Fact]
    public void DownstreamConsumption_IsNotRecordedAsClipboardXOwnership()
    {
        var source = ReadSource("PopupWindow.KeyboardHook.cs");

        Assert.Contains("_keyboardHookForwardCount == forwardCountBeforeHandling", source);
        Assert.Contains("ForwardKeyboardEvent", source);
    }

    [Fact]
    public void AltCleanup_DoesNotManufactureCtrlTap()
    {
        var source = ReadSource("PopupWindow.KeyboardHook.Helpers.cs");
        var start = source.IndexOf("InjectHotkeyAltKeyUpCleanup", StringComparison.Ordinal);
        var end = source.IndexOf("#if CLIPX_FILEJUMP", start, StringComparison.Ordinal);

        Assert.True(start >= 0 && end > start);
        var methodRegion = source[start..end];
        Assert.DoesNotContain("VK_CONTROL", methodRegion);
        Assert.Contains("Win32.SendInput(1, [altUp]", methodRegion);
    }

    [Fact]
    public void OpeningClipboardPanel_ReinstallsHookToClaimNewestInputOwnership()
    {
        var visibilitySource = ReadSource("PopupWindow.PopupVisibility.Toggle.cs");
        var lifecycleSource = ReadSource("PopupWindow.KeyboardHook.Lifecycle.cs");

        var beginPending = visibilitySource.IndexOf(
            "BeginPendingPanelInput(PanelInputOwner.Clipboard)",
            StringComparison.Ordinal);
        var reclaimHook = visibilitySource.IndexOf(
            "ReinstallKeyboardHookForPanelInput();",
            beginPending,
            StringComparison.Ordinal);
        var showCore = visibilitySource.IndexOf(
            "ShowPopupCore(pendingInputTicket, presentationTrace);",
            reclaimHook,
            StringComparison.Ordinal);

        Assert.True(beginPending >= 0 && reclaimHook > beginPending && showCore > reclaimHook);
        Assert.Contains("private void ReinstallKeyboardHookForPanelInput()", lifecycleSource);
        Assert.Contains("UninstallKeyboardHook();\n        InstallKeyboardHook();", lifecycleSource);
    }

    private static string ReadSource(string fileName) =>
        File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Presentation", "Popup", fileName))
            .ReplaceLineEndings("\n");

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
