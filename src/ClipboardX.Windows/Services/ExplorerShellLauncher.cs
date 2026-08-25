using System.Runtime.InteropServices;

namespace ClipboardManager.Services;

/// <summary>
/// 让桌面 Explorer 代为启动进程。调用方提升时，子进程仍继承桌面 Explorer
/// 的普通权限令牌，适合访问普通权限 Explorer 的 Shell 自动化对象。
/// </summary>
internal static class ExplorerShellLauncher
{
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private const uint SvgioBackground = 0;
    private const int SwHide = 0;
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    internal static bool TryExecute(
        string executable,
        string arguments,
        string workingDirectory,
        bool hidden = true)
    {
        try
        {
            var folderView = GetDesktopFolderView();
            var shellDispatch = (IShellDispatch2)folderView.Application;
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
    }

    /// <summary>取得由桌面 Explorer 进程承载的桌面文件夹视图自动化对象。</summary>
    internal static bool TryGetDesktopFolderView(out object? folderView)
    {
        try
        {
            folderView = GetDesktopFolderView();
            return true;
        }
        catch (Exception ex)
        {
            folderView = null;
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop view lookup failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static IShellFolderViewDual GetDesktopFolderView()
    {
        var shellWindows = (IShellWindows)(object)new ShellWindows();
        object location = CsidlDesktop;
        object unused = new object();
        var provider = (IServiceProvider)shellWindows.FindWindowSW(
            ref location,
            ref unused,
            SwcDesktop,
            out _,
            SwfoNeedDispatch);

        var service = SidTopLevelBrowser;
        var browserInterface = typeof(IShellBrowser).GUID;
        var browser = (IShellBrowser)provider.QueryService(ref service, ref browserInterface);
        var view = browser.QueryActiveShellView();
        var dispatchInterface = typeof(IDispatch).GUID;
        return (IShellFolderViewDual)view.GetItemObject(
            SvgioBackground,
            ref dispatchInterface);
    }

    [ComImport]
    [Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class ShellWindows;

    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellWindows
    {
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW(
            [MarshalAs(UnmanagedType.Struct)] ref object location,
            [MarshalAs(UnmanagedType.Struct)] ref object locationRoot,
            int shellWindowClass,
            out int hwnd,
            int options);
    }

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object QueryService(ref Guid service, ref Guid interfaceId);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void VTableGap01();
        void VTableGap02();
        void VTableGap03();
        void VTableGap04();
        void VTableGap05();
        void VTableGap06();
        void VTableGap07();
        void VTableGap08();
        void VTableGap09();
        void VTableGap10();
        void VTableGap11();
        void VTableGap12();
        IShellView QueryActiveShellView();
    }

    [ComImport]
    [Guid("000214E3-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        void VTableGap01();
        void VTableGap02();
        void VTableGap03();
        void VTableGap04();
        void VTableGap05();
        void VTableGap06();
        void VTableGap07();
        void VTableGap08();
        void VTableGap09();
        void VTableGap10();
        void VTableGap11();
        void VTableGap12();

        [return: MarshalAs(UnmanagedType.Interface)]
        object GetItemObject(uint aspectOfView, ref Guid interfaceId);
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
}
