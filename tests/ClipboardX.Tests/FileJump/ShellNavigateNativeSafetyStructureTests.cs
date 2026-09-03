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
        Assert.Contains("g_navHookCtx.doneEvent = nullptr", source);
        Assert.Contains("g_readHookCtx.doneEvent = nullptr", source);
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
