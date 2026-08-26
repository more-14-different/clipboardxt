using System.Runtime.InteropServices;

namespace ClipboardManager;

internal static class DesktopShellViewProvider
{
    private const int CsidlDesktop = 0;
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    internal static bool TryOpen(out DesktopShellViewLease? lease)
    {
        lease = null;
        object? shellWindowsObject = null;
        object? serviceProviderObject = null;
        object? shellBrowserObject = null;
        try
        {
            shellWindowsObject = new ExplorerShellWindows();
            var shellWindows = (IExplorerShellWindows)shellWindowsObject;
            object location = CsidlDesktop;
            object locationRoot = new object();
            serviceProviderObject = shellWindows.FindWindowSW(
                ref location,
                ref locationRoot,
                SwcDesktop,
                out _,
                SwfoNeedDispatch);

            var serviceProvider = (IExplorerServiceProvider)serviceProviderObject;
            var service = SidTopLevelBrowser;
            var browserInterface = typeof(IExplorerShellBrowser).GUID;
            shellBrowserObject = serviceProvider.QueryService(ref service, ref browserInterface);
            var shellBrowser = (IExplorerShellBrowser)shellBrowserObject;
            var view = shellBrowser.QueryActiveShellView();
            lease = new DesktopShellViewLease(view);
            return true;
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write(
                $"Explorer desktop view lookup failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            Release(shellBrowserObject);
            Release(serviceProviderObject);
            Release(shellWindowsObject);
        }
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            try { Marshal.FinalReleaseComObject(value); } catch { }
    }

    [ComImport]
    [Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class ExplorerShellWindows;

    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IExplorerShellWindows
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
    private interface IExplorerServiceProvider
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object QueryService(ref Guid service, ref Guid interfaceId);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExplorerShellBrowser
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

        IExplorerShellView QueryActiveShellView();
    }
}

internal sealed class DesktopShellViewLease : IDisposable
{
    private IExplorerShellView? _view;

    internal DesktopShellViewLease(IExplorerShellView view)
    {
        _view = view;
    }

    internal int GetSelection(out IExplorerShellItemArray? selection)
    {
        var view = _view ?? throw new ObjectDisposedException(nameof(DesktopShellViewLease));
        return ((IExplorerFolderView2)view).GetSelection(false, out selection);
    }

    internal int GetItemCount(uint aspectOfView, out int itemCount)
    {
        var view = _view ?? throw new ObjectDisposedException(nameof(DesktopShellViewLease));
        return ((IExplorerFolderView)view).ItemCount(aspectOfView, out itemCount);
    }

    internal object GetItemObject(uint aspectOfView, Guid interfaceId)
    {
        var view = _view ?? throw new ObjectDisposedException(nameof(DesktopShellViewLease));
        return view.GetItemObject(aspectOfView, ref interfaceId);
    }

    public void Dispose()
    {
        var view = Interlocked.Exchange(ref _view, null);
        if (view != null && Marshal.IsComObject(view))
            try { Marshal.FinalReleaseComObject(view); } catch { }
    }
}

[ComImport]
[Guid("000214E3-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IExplorerShellView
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
[Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IExplorerFolderView
{
    void VTableGap01();
    void VTableGap02();
    void VTableGap03();
    void VTableGap04();

    [PreserveSig]
    int ItemCount(uint aspectOfView, out int itemCount);
}

[ComImport]
[Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IExplorerFolderView2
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
    void VTableGap13();
    void VTableGap14();
    void VTableGap15();
    void VTableGap16();
    void VTableGap17();
    void VTableGap18();
    void VTableGap19();
    void VTableGap20();
    void VTableGap21();
    void VTableGap22();
    void VTableGap23();
    void VTableGap24();
    void VTableGap25();
    void VTableGap26();
    void VTableGap27();
    void VTableGap28();
    void VTableGap29();

    [PreserveSig]
    int GetSelection(
        [MarshalAs(UnmanagedType.Bool)] bool noneImpliesFolder,
        [MarshalAs(UnmanagedType.Interface)] out IExplorerShellItemArray? selection);
}

[ComImport]
[Guid("B63EA76D-1F85-456F-A19C-48159EFA858B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IExplorerShellItemArray
{
    void VTableGap01();
    void VTableGap02();
    void VTableGap03();
    void VTableGap04();

    [PreserveSig]
    int GetCount(out uint itemCount);

    [PreserveSig]
    int GetItemAt(
        uint index,
        [MarshalAs(UnmanagedType.Interface)] out IExplorerShellItem? shellItem);
}

[ComImport]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IExplorerShellItem
{
    void VTableGap01();
    void VTableGap02();

    [PreserveSig]
    int GetDisplayName(uint displayNameType, out IntPtr name);
}
