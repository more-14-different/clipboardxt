using ClipboardManager.Services;
using System.Runtime.InteropServices;

namespace ClipboardManager;

internal sealed class DesktopShellSelectionSourceProvider : IDesktopShellSelectionSourceProvider
{
    private const uint SelectionAspect = 1;

    public bool TryOpen(out IDesktopShellSelectionSource? selection)
    {
        selection = null;
        if (!DesktopShellViewProvider.TryOpen(out var desktopView) || desktopView == null)
            return false;

        using (desktopView)
        {
            IExplorerShellItemArray? items = null;
            try
            {
                var result = desktopView.GetSelection(out items);
                var itemCountResult = -1;
                var selectedItemCount = -1;
                if (result < 0)
                    itemCountResult = desktopView.GetItemCount(SelectionAspect, out selectedItemCount);

                if (DesktopShellSelectionResultPolicy.IsAuthoritativeEmpty(
                        result,
                        itemCountResult,
                        selectedItemCount))
                {
                    Release(items);
                    selection = EmptyDesktopShellSelectionSource.Instance;
                    return true;
                }
                if (result < 0)
                {
                    Release(items);
                    ClipboardDiagnosticsLog.Write(
                        $"Explorer desktop GetSelection failed hresult=0x{result:X8}");
                    return false;
                }
                if (items == null)
                {
                    ClipboardDiagnosticsLog.Write(
                        "Explorer desktop GetSelection returned no item array");
                    return false;
                }

                result = items.GetCount(out var count);
                if (result < 0)
                {
                    Release(items);
                    ClipboardDiagnosticsLog.Write(
                        $"Explorer desktop selection GetCount failed hresult=0x{result:X8}");
                    return false;
                }

                selection = new ComDesktopShellSelectionSource(items, checked((int)count));
                items = null;
                return true;
            }
            catch (Exception ex)
            {
                ClipboardDiagnosticsLog.Write(
                    $"Explorer desktop native selection source failed: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
            finally
            {
                Release(items);
            }
        }
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            try { Marshal.FinalReleaseComObject(value); } catch { }
    }

    private sealed class EmptyDesktopShellSelectionSource : IDesktopShellSelectionSource
    {
        internal static readonly EmptyDesktopShellSelectionSource Instance = new();

        public int Count => 0;

        public string? GetFileSystemPath(int index) => throw new ArgumentOutOfRangeException(nameof(index));

        public void Dispose() { }
    }

    private sealed class ComDesktopShellSelectionSource(
        IExplorerShellItemArray items,
        int count) : IDesktopShellSelectionSource
    {
        private const uint FileSystemPathDisplayName = 0x80058000;
        private IExplorerShellItemArray? _items = items;

        public int Count => count;

        public string? GetFileSystemPath(int index)
        {
            if ((uint)index >= (uint)count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var itemArray = _items ?? throw new ObjectDisposedException(nameof(ComDesktopShellSelectionSource));
            IExplorerShellItem? item = null;
            IntPtr name = IntPtr.Zero;
            try
            {
                var result = itemArray.GetItemAt((uint)index, out item);
                if (result < 0 || item == null) return null;

                result = item.GetDisplayName(FileSystemPathDisplayName, out name);
                return result < 0 || name == IntPtr.Zero
                    ? null
                    : Marshal.PtrToStringUni(name);
            }
            finally
            {
                if (name != IntPtr.Zero) Marshal.FreeCoTaskMem(name);
                Release(item);
            }
        }

        public void Dispose()
        {
            var itemArray = Interlocked.Exchange(ref _items, null);
            Release(itemArray);
        }
    }
}
