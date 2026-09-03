using System.IO;

namespace ClipboardX.Tests;

public sealed class ShellNavigateNativeSafetyStructureTests
{
    [Fact]
    public void NativeHookNavigation_DoesNotBlockOrReleaseBorrowedInterface()
    {
        var source = ReadNativeSource();
        var navigateFunction = SliceFunction(source, "static HRESULT NavigateViaShellBrowser(");

        Assert.DoesNotContain("Sleep(", navigateFunction);
        Assert.DoesNotContain("pUnk->Release()", source);
    }

    [Fact]
    public void NativeHooks_SerializeAndDisarmEventPointers()
    {
        var source = ReadNativeSource();

        Assert.Contains("AcquireHookOp", source);
        Assert.Contains("ReleaseHookOp", source);
        Assert.Contains("ClearHookEvent(&operation->context.doneEvent)", source);
    }

    [Fact]
    public void NativeCallbacks_UseMessageBoundPerAttemptContexts()
    {
        var source = ReadNativeSource();
        var navigateCallback = SliceFunction(source, "static LRESULT CALLBACK ClipboardX_GetMsgProc(");
        var readCallback = SliceFunction(source, "static LRESULT CALLBACK ClipboardX_GetMsgProc_Read(");
        var navigateOperation = SliceFunction(source, "static HRESULT NavigateOnDialogUiThread(");
        var readOperation = SliceFunction(source, "static HRESULT ReadOnDialogUiThread(");
        var navigateTimeout = SliceFunction(navigateOperation, "if (w != WAIT_OBJECT_0)");
        var readTimeout = SliceFunction(readOperation, "if (w != WAIT_OBJECT_0)");

        Assert.DoesNotContain("g_navHookCtx", source);
        Assert.DoesNotContain("g_readHookCtx", source);
        Assert.Contains("reinterpret_cast<NavigateHookOperation*>(message->wParam)", navigateCallback);
        Assert.Contains("reinterpret_cast<ReadHookOperation*>(message->wParam)", readCallback);
        Assert.Contains("wp != PM_REMOVE", navigateCallback);
        Assert.Contains("wp != PM_REMOVE", readCallback);
        Assert.Contains("reinterpret_cast<WPARAM>(operation)", navigateOperation);
        Assert.Contains("reinterpret_cast<WPARAM>(operation)", readOperation);
        Assert.DoesNotContain("CloseHandle(ev)", navigateTimeout);
        Assert.DoesNotContain("HeapFree", navigateTimeout);
        Assert.DoesNotContain("CloseHandle(ev)", readTimeout);
        Assert.DoesNotContain("HeapFree", readTimeout);
    }

    [Fact]
    public void NativeCallbacks_AtomicallyLoadAndClearTimeoutEventSlots()
    {
        var source = ReadNativeSource();
        var navigateCallback = SliceFunction(source, "static LRESULT CALLBACK ClipboardX_GetMsgProc(");
        var readCallback = SliceFunction(source, "static LRESULT CALLBACK ClipboardX_GetMsgProc_Read(");

        Assert.Contains("LoadHookEvent(&operation->context.doneEvent)", navigateCallback);
        Assert.Contains("LoadHookEvent(&operation->context.doneEvent)", readCallback);
        Assert.Contains("ClearHookEvent(&operation->context.doneEvent)", source);
        Assert.DoesNotContain("if (operation->context.doneEvent)", source);
    }

    [Fact]
    public void NativeOperationMessages_AreRegisteredInsteadOfUsingHostWmAppIds()
    {
        var source = ReadNativeSource();

        Assert.DoesNotContain("WM_APP +", source);
        Assert.Contains("RegisterWindowMessageW", source);
        Assert.Contains("GetNavigateHookMessage()", source);
        Assert.Contains("GetReadHookMessage()", source);
    }

    private static string ReadNativeSource() =>
        File.ReadAllText(Path.Combine(
                FindRepositoryRoot(), "native", "ShellNavigate", "ClipboardXShellNavigate.cpp"))
            .ReplaceLineEndings("\n");

    private static string SliceFunction(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Function signature not found: {signature}");

        var bodyStart = source.IndexOf('{', start);
        Assert.True(bodyStart >= 0, $"Function body not found: {signature}");

        var depth = 0;
        for (var index = bodyStart; index < source.Length; index++)
        {
            switch (source[index])
            {
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                        return source[start..(index + 1)];
                    break;
            }
        }

        throw new Xunit.Sdk.XunitException($"Function closing brace not found: {signature}");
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
