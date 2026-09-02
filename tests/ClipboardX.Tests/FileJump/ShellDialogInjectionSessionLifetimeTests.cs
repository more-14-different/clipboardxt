using System.Runtime.InteropServices;
using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests.FileJump;

public sealed class ShellDialogInjectionSessionLifetimeTests
{
    [Fact]
    public void Dispose_ReleasesSessionOwnedModuleReference()
    {
        var dllPath = Path.Combine(AppContext.BaseDirectory, "ClipboardXShellNavigate.dll");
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
