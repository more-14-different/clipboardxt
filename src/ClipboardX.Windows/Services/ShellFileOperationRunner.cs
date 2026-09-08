using System.IO;
using System.Runtime.InteropServices;

namespace ClipboardManager.Services;

/// <summary>
/// Runs Shell copy/move operations and captures the actual destination of every
/// completed top-level item. The progress sink is required because collision
/// handling can change a destination name after the request is queued.
/// </summary>
internal static class ShellFileOperationRunner
{
    private const uint FofAllowUndo = 0x0040;
    private const uint FofNoConfirmMkdir = 0x0200;
    private const uint SigdnFileSystemPath = 0x80058000;
    private static readonly Guid ShellItemId = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private static readonly Guid FileOperationClassId = new("3AD05575-8857-4850-9277-11B85BDB8E09");

    internal static ShellFileTransferResult Execute(
        IReadOnlyList<string> sources,
        string destination,
        ShellFileTransferOperation operation,
        IntPtr ownerHwnd)
    {
        var completed = new List<ShellFileTransferMapping>();
        IFileOperation? fileOperation = null;
        IShellItem? destinationItem = null;
        var sourceItems = new List<IShellItem>();
        var sinks = new List<TransferProgressSink>();
        try
        {
            var type = Type.GetTypeFromCLSID(FileOperationClassId, throwOnError: true)!;
            fileOperation = (IFileOperation)Activator.CreateInstance(type)!;
            ThrowIfFailed(fileOperation.SetOperationFlags(FofAllowUndo | FofNoConfirmMkdir));
            if (ownerHwnd != IntPtr.Zero)
                ThrowIfFailed(fileOperation.SetOwnerWindow(ownerHwnd));

            destinationItem = CreateShellItem(destination);
            foreach (var source in sources)
            {
                var sourceItem = CreateShellItem(source);
                sourceItems.Add(sourceItem);
                var sink = new TransferProgressSink(source, operation, completed);
                sinks.Add(sink);
                var queueResult = operation == ShellFileTransferOperation.Move
                    ? fileOperation.MoveItem(sourceItem, destinationItem, null, sink)
                    : fileOperation.CopyItem(sourceItem, destinationItem, null, sink);
                ThrowIfFailed(queueResult);
            }

            var performResult = fileOperation.PerformOperations();
            var abortedResult = fileOperation.GetAnyOperationsAborted(out var aborted);
            ThrowIfFailed(abortedResult);
            return new ShellFileTransferResult(
                performResult >= 0 && !aborted,
                aborted,
                performResult,
                sources.Count,
                completed.ToArray());
        }
        catch (COMException ex)
        {
            return new ShellFileTransferResult(
                false,
                false,
                ex.HResult,
                sources.Count,
                completed.ToArray());
        }
        finally
        {
            foreach (var item in sourceItems)
                ReleaseComObject(item);
            ReleaseComObject(destinationItem);
            ReleaseComObject(fileOperation);
            GC.KeepAlive(sinks);
        }
    }

    private static IShellItem CreateShellItem(string path)
    {
        ThrowIfFailed(SHCreateItemFromParsingName(path, IntPtr.Zero, ShellItemId, out var item));
        return item;
    }

    private static string GetFileSystemPath(IShellItem item)
    {
        ThrowIfFailed(item.GetDisplayName(SigdnFileSystemPath, out var pointer));
        try
        {
            return Marshal.PtrToStringUni(pointer) ?? "";
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static void ThrowIfFailed(int result)
    {
        if (result < 0)
            Marshal.ThrowExceptionForHR(result);
    }

    private static void ReleaseComObject(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            Marshal.FinalReleaseComObject(value);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path,
        IntPtr bindContext,
        in Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComVisible(true)]
    private sealed class TransferProgressSink(
        string sourcePath,
        ShellFileTransferOperation operation,
        List<ShellFileTransferMapping> completed) : IFileOperationProgressSink
    {
        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem item, string newName) => 0;
        public int PostRenameItem(uint flags, IShellItem item, string newName, int result, IShellItem? created) => 0;
        public int PreMoveItem(uint flags, IShellItem item, IShellItem destination, string? newName) => 0;

        public int PostMoveItem(
            uint flags,
            IShellItem item,
            IShellItem destination,
            string? newName,
            int result,
            IShellItem? created)
        {
            Record(result, item, created);
            return 0;
        }

        public int PreCopyItem(uint flags, IShellItem item, IShellItem destination, string? newName) => 0;

        public int PostCopyItem(
            uint flags,
            IShellItem item,
            IShellItem destination,
            string? newName,
            int result,
            IShellItem? created)
        {
            Record(result, item, created);
            return 0;
        }

        public int PreDeleteItem(uint flags, IShellItem item) => 0;
        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created) => 0;
        public int PreNewItem(uint flags, IShellItem destination, string newName) => 0;
        public int PostNewItem(uint flags, IShellItem destination, string newName, string templateName, uint attributes, int result, IShellItem? created) => 0;
        public int UpdateProgress(uint workTotal, uint workSoFar) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;

        private void Record(int result, IShellItem item, IShellItem? created)
        {
            if (result < 0 || created == null) return;
            try
            {
                // A per-item sink also receives recursive child callbacks when its
                // queued source is a folder. Only the callback for the queued
                // top-level source represents one selected panel item.
                var completedSourcePath = GetFileSystemPath(item);
                if (!string.Equals(
                        Path.TrimEndingDirectorySeparator(completedSourcePath),
                        Path.TrimEndingDirectorySeparator(sourcePath),
                        StringComparison.OrdinalIgnoreCase))
                    return;

                var destinationPath = GetFileSystemPath(created);
                if (destinationPath.Length == 0) return;
                completed.Add(new ShellFileTransferMapping(sourcePath, destinationPath, operation));
            }
            catch (COMException ex)
            {
                ClipboardDiagnosticsLog.Write($"shell transfer result path unavailable: {ex}");
            }
        }
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr bindContext, in Guid handlerId, in Guid interfaceId, out IntPtr result);
        [PreserveSig] int GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint displayName, out IntPtr name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
        [PreserveSig] int Compare([MarshalAs(UnmanagedType.Interface)] IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        [PreserveSig] int Advise([MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink sink, out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int SetOperationFlags(uint operationFlags);
        [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        [PreserveSig] int SetProgressDialog(IntPtr progressDialog);
        [PreserveSig] int SetProperties(IntPtr propertyChangeArray);
        [PreserveSig] int SetOwnerWindow(IntPtr ownerWindow);
        [PreserveSig] int ApplyPropertiesToItem([MarshalAs(UnmanagedType.Interface)] IShellItem item);
        [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
        [PreserveSig] int RenameItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? sink);
        [PreserveSig] int RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int MoveItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? sink);
        [PreserveSig] int MoveItems(IntPtr items, [MarshalAs(UnmanagedType.Interface)] IShellItem destination);
        [PreserveSig] int CopyItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? copyName, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? sink);
        [PreserveSig] int CopyItems(IntPtr items, [MarshalAs(UnmanagedType.Interface)] IShellItem destination);
        [PreserveSig] int DeleteItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? sink);
        [PreserveSig] int DeleteItems(IntPtr items);
        [PreserveSig] int NewItem([MarshalAs(UnmanagedType.Interface)] IShellItem destination, uint fileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? templateName, [MarshalAs(UnmanagedType.Interface)] IFileOperationProgressSink? sink);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostRenameItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int result, [MarshalAs(UnmanagedType.Interface)] IShellItem? created);
        [PreserveSig] int PreMoveItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);
        [PreserveSig] int PostMoveItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, [MarshalAs(UnmanagedType.Interface)] IShellItem? created);
        [PreserveSig] int PreCopyItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);
        [PreserveSig] int PostCopyItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, [MarshalAs(UnmanagedType.Interface)] IShellItem? created);
        [PreserveSig] int PreDeleteItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem item, int result, [MarshalAs(UnmanagedType.Interface)] IShellItem? created);
        [PreserveSig] int PreNewItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostNewItem(uint flags, [MarshalAs(UnmanagedType.Interface)] IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string templateName, uint attributes, int result, [MarshalAs(UnmanagedType.Interface)] IShellItem? created);
        [PreserveSig] int UpdateProgress(uint workTotal, uint workSoFar);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
