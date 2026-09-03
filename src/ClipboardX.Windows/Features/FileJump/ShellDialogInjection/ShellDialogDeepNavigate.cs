using System.IO;
using System.Runtime.InteropServices;

namespace ClipboardManager;

/// <summary>
/// Coordinates native Shell-dialog navigation and current-folder commands. Remote
/// process mechanics live in <see cref="ShellDialogInjectionSession"/> and the
/// native payload contract lives in <see cref="ShellDialogNavigatePayloadCodec"/>.
/// </summary>
internal static class ShellDialogDeepNavigate
{
    private const string NavigateExportName = "ClipboardX_RemoteNavigate";
    private const string ReadFolderExportName = "ClipboardX_RemoteReadCurrentFolder";

    public static bool TryBrowseObjectInject(IntPtr dialogHwnd, string folderPath)
    {
        if (dialogHwnd == IntPtr.Zero)
        {
            ShellNavigateLog.WriteInjector("aborted: dialog HWND zero");
            return false;
        }

        if (!Directory.Exists(folderPath))
        {
            ShellNavigateLog.WriteInjector($"aborted: folder not exists: {folderPath}");
            return false;
        }

        if (!Win32.IsWindow(dialogHwnd))
        {
            ShellNavigateLog.WriteInjector(
                $"aborted: invalid window 0x{dialogHwnd.ToInt64():X}");
            return false;
        }

        Win32.GetWindowThreadProcessId(dialogHwnd, out var processId);
        if (processId == 0)
        {
            ShellNavigateLog.WriteInjector("aborted: pid=0");
            return false;
        }

        if (!ShellDialogInjectionSession.TryOpen(processId, out var session))
            return false;

        using (session)
        {
            if (IsUnsupportedArchitecture(session, processId))
                return false;

            var dllFileName = DllFileName(session.TargetIs64Bit);
            var dllFullPath = Path.Combine(AppContext.BaseDirectory, dllFileName);
            if (!File.Exists(dllFullPath))
            {
                ShellNavigateLog.WriteInjector($"missing DLL: {dllFullPath}");
                return false;
            }

            ShellNavigateLog.WriteInjector(
                $"start pid={processId} hwnd=0x{dialogHwnd.ToInt64():X} "
                + $"dll={dllFileName} cross={session.CrossArchitecture} path={folderPath}");

            if (!session.TryEnsureDllLoaded(dllFullPath, dllFileName, out var remoteBase))
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "EnsureRemoteDllLoaded failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            ShellNavigateLog.WriteInjector($"remote module 0x{remoteBase.ToInt64():X}");

            var remoteFunction = session.ResolveExport(
                remoteBase,
                dllFullPath,
                NavigateExportName);
            if (remoteFunction == IntPtr.Zero && session.CrossArchitecture)
            {
                remoteFunction = session.FindCrossArchitectureExport(
                    remoteBase,
                    $"_{NavigateExportName}@4");
            }

            if (remoteFunction == IntPtr.Zero)
            {
                ShellNavigateLog.WriteInjectorWin32(
                    "GetRemoteExportAddress failed",
                    Marshal.GetLastWin32Error());
                return false;
            }

            ShellNavigateLog.WriteInjector(
                $"remote {NavigateExportName} 0x{remoteFunction.ToInt64():X}");

            var payload = ShellDialogNavigatePayloadCodec.BuildNavigate(
                dialogHwnd,
                Path.GetFullPath(folderPath),
                session.TargetIs64Bit);
            for (var attempt = 0;
                 attempt < ShellDialogNavigateRetryPolicy.DelaysMilliseconds.Count;
                 attempt++)
            {
                var delayMilliseconds =
                    ShellDialogNavigateRetryPolicy.DelaysMilliseconds[attempt];
                if (delayMilliseconds > 0)
                    Thread.Sleep(delayMilliseconds);

                if (!session.TryInvoke(
                        remoteFunction,
                        payload,
                        timeoutMilliseconds: 8000,
                        readBack: false,
                        out var exitCode,
                        out _))
                    return false;

                if (exitCode == 0)
                {
                    ShellNavigateLog.WriteInjector(
                        "remote thread OK (see native lines in same log file)");
                    return true;
                }

                ShellNavigateLog.WriteInjector(
                    $"remote thread attempt={attempt + 1} "
                    + $"exit code={exitCode} (0x{exitCode:X})");
                if (!ShellDialogNavigateRetryPolicy.ShouldRetry(exitCode, attempt))
                    return false;
            }

            return false;
        }
    }

    /// <summary>
    /// Uses the injected native bridge to read the current Shell folder without
    /// relying on UI Automation or CDM messages.
    /// </summary>
    public static bool TryReadCurrentFolderInject(IntPtr dialogHwnd, out string folder)
    {
        folder = "";
        if (dialogHwnd == IntPtr.Zero || !Win32.IsWindow(dialogHwnd))
            return false;

        Win32.GetWindowThreadProcessId(dialogHwnd, out var processId);
        if (processId == 0)
            return false;

        if (!ShellDialogInjectionSession.TryOpen(processId, out var session))
            return false;

        using (session)
        {
            if (!Environment.Is64BitProcess && session.TargetIs64Bit)
                return false;

            var dllFileName = DllFileName(session.TargetIs64Bit);
            var dllFullPath = Path.Combine(AppContext.BaseDirectory, dllFileName);
            if (!File.Exists(dllFullPath))
                return false;

            if (!session.TryEnsureDllLoaded(dllFullPath, dllFileName, out var remoteBase))
                return false;

            var remoteFunction = session.ResolveExport(
                remoteBase,
                dllFullPath,
                ReadFolderExportName);
            if (remoteFunction == IntPtr.Zero)
                return false;

            var payload = ShellDialogNavigatePayloadCodec.BuildRead(
                dialogHwnd,
                session.TargetIs64Bit);
            if (!session.TryInvoke(
                    remoteFunction,
                    payload,
                    timeoutMilliseconds: 10000,
                    readBack: true,
                    out var exitCode,
                    out var returnedPayload)
                || exitCode != 0
                || returnedPayload is null)
                return false;

            return ShellDialogNavigatePayloadCodec.TryDecodeReadFolder(
                returnedPayload,
                session.TargetIs64Bit,
                out folder);
        }
    }

    private static bool IsUnsupportedArchitecture(
        ShellDialogInjectionSession session,
        uint processId)
    {
        if (Environment.Is64BitProcess || !session.TargetIs64Bit)
            return false;

        ShellNavigateLog.WriteInjector(
            $"32→64 injection not supported (ClipboardX x86, target pid={processId} x64)");
        return true;
    }

    private static string DllFileName(bool targetIs64Bit) => targetIs64Bit
        ? "ClipboardXShellNavigate.dll"
        : "ClipboardXShellNavigate32.dll";
}
