using System.Runtime.InteropServices;

namespace ClipboardManager.Services;

/// <summary>
/// 让桌面 Explorer 代为启动进程。调用方提升时，子进程仍继承桌面 Explorer
/// 的普通权限令牌，适合访问普通权限 Explorer 的 Shell 自动化对象。
/// </summary>
internal static class ExplorerShellLauncher
{
    private const uint SvgioBackground = 0;
    private const int SwHide = 0;

    internal static bool TryExecute(
        string executable,
        string arguments,
        string workingDirectory,
        bool hidden = true)
    {
        object? folderView = null;
        object? shellApplication = null;
        try
        {
            if (TryGetDesktopFolderView(out folderView) && folderView != null)
            {
                shellApplication = ((IShellFolderViewDual)folderView).Application;
            }
            else
            {
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType != null)
                {
                    shellApplication = Activator.CreateInstance(shellType);
                }
            }

            if (shellApplication == null)
                return false;

            var shellDispatch = (IShellDispatch2)shellApplication;
            shellDispatch.ShellExecute(
                executable,
                arguments,
                workingDirectory,
                "open",
                hidden ? SwHide : 1);
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"Explorer shell launch failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            Release(shellApplication);
            Release(folderView);
        }
    }

    /// <summary>取得由桌面 Explorer 进程承载的桌面文件夹视图自动化对象。</summary>
    internal static bool TryGetDesktopFolderView(out object? folderView)
    {
        folderView = null;
        DesktopShellViewLease? desktopView = null;
        try
        {
            if (!DesktopShellViewProvider.TryOpen(out desktopView) || desktopView == null)
                return false;

            var dispatchInterface = typeof(IDispatch).GUID;
            folderView = desktopView.GetItemObject(SvgioBackground, dispatchInterface);
            return true;
        }
        catch (Exception ex)
        {
            folderView = null;
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop view lookup failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            desktopView?.Dispose();
        }
    }

    [ComImport]
    [Guid("00020400-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IDispatch;

    [ComImport]
    [Guid("E7A1AF80-4D96-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellFolderViewDual
    {
        object Application { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
    }

    [ComImport]
    [Guid("A4C6892C-3BA9-11D2-9DEA-00C04FB16162")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellDispatch2
    {
        void ShellExecute(
            [MarshalAs(UnmanagedType.BStr)] string file,
            [MarshalAs(UnmanagedType.Struct)] object arguments,
            [MarshalAs(UnmanagedType.Struct)] object directory,
            [MarshalAs(UnmanagedType.Struct)] object operation,
            [MarshalAs(UnmanagedType.Struct)] object show);
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            try { Marshal.FinalReleaseComObject(value); } catch { }
    }
}
