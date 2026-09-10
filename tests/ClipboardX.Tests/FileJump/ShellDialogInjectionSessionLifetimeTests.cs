using System.Runtime.InteropServices;
using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests.FileJump;

internal sealed class NativeShellNavigateFactAttribute : FactAttribute
{
    internal static string DependencyPath => Path.Combine(
        Path.GetDirectoryName(typeof(NativeShellNavigateFactAttribute).Assembly.Location)!,
        "ClipboardXShellNavigate.dll");

    public NativeShellNavigateFactAttribute()
    {
        if (!File.Exists(DependencyPath))
        {
            Skip = $"Native test dependency was not built: {DependencyPath}. " +
                   "Install the Visual Studio C++ workload or run native/ShellNavigate/build.ps1.";
        }
    }
}

public sealed class ShellDialogInjectionSessionLifetimeTests
{
    [NativeShellNavigateFact]
    public void Dispose_ReleasesSessionOwnedModuleReference()
    {
        var dllPath = NativeShellNavigateFactAttribute.DependencyPath;
        Assert.True(File.Exists(dllPath), dllPath);
        Assert.Equal(IntPtr.Zero, GetModuleHandleW("ClipboardXShellNavigate.dll"));
        Assert.True(ShellDialogInjectionSession.TryOpen(
            (uint)Environment.ProcessId,
            out var session));

        Assert.True(session.TryEnsureDllLoaded(
            dllPath,
            "ClipboardXShellNavigate.dll",
            out var remoteBase));
        Assert.NotEqual(IntPtr.Zero, remoteBase);
        Assert.NotEqual(IntPtr.Zero, GetModuleHandleW("ClipboardXShellNavigate.dll"));

        session.Dispose();

        Assert.True(SpinWait.SpinUntil(
            () => GetModuleHandleW("ClipboardXShellNavigate.dll") == IntPtr.Zero,
            TimeSpan.FromSeconds(2)));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string lpModuleName);
}
