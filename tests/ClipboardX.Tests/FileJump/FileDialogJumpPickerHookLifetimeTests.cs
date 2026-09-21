using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileDialogJumpPickerHookLifetimeTests
{
    [Fact]
    public void OwnedKeyboardHookFailure_DoesNotPassPhysicalKeyToUnderlyingWindow()
    {
        var source = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker",
                "FileDialogJumpPickerWindow.Hooks.Keyboard.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains(
            "return owner.HandleOwnedKeyboardHookFailure(nCode, wParam, lParam);",
            source);
        Assert.Contains("if (nCode < 0 || !_jumpHookOwnsCurrentKey)", source);
        Assert.Contains("return SuppressPhysicalKeyDown(kb.vkCode);", source);
    }

    [Fact]
    public void TryClaimOwnerDestroyHook_OnlyFirstMatchingCallbackClaimsHandle()
    {
        var callbackHook = new IntPtr(1234);
        var registeredHook = callbackHook;

        Assert.True(FileDialogJumpPickerWindow.TryClaimOwnerDestroyHook(
            ref registeredHook,
            callbackHook));
        Assert.Equal(IntPtr.Zero, registeredHook);
        Assert.False(FileDialogJumpPickerWindow.TryClaimOwnerDestroyHook(
            ref registeredHook,
            callbackHook));
    }

    [Fact]
    public void TryClaimOwnerDestroyHook_DoesNotClearNewerRegistration()
    {
        var staleCallbackHook = new IntPtr(1234);
        var currentHook = new IntPtr(5678);
        var registeredHook = currentHook;

        Assert.False(FileDialogJumpPickerWindow.TryClaimOwnerDestroyHook(
            ref registeredHook,
            staleCallbackHook));
        Assert.Equal(currentHook, registeredHook);
    }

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
