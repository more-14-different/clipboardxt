using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClipboardManager;

/// <summary>
/// Tracks the native root windows created by WPF <see cref="Popup"/> instances.
/// A Popup is not a native child of the Window that owns its visual placement,
/// so HWND-based outside-click hooks must include these roots explicitly.
/// </summary>
internal sealed class FloatingPopupNativeBoundary
{
    private readonly Dictionary<Popup, IntPtr> _registeredRoots = [];
    private IntPtr[] _rootSnapshot = [];

    internal void Register(Popup? popup)
    {
        if (popup == null || TryGetRootWindow(popup) is not { } root)
            return;

        _registeredRoots[popup] = root;
        PublishSnapshot();
    }

    internal void Unregister(Popup? popup)
    {
        if (popup == null || !_registeredRoots.Remove(popup))
            return;

        PublishSnapshot();
    }

    internal void Clear()
    {
        _registeredRoots.Clear();
        Volatile.Write(ref _rootSnapshot, []);
    }

    internal bool ContainsWindow(IntPtr candidateWindow)
    {
        if (candidateWindow == IntPtr.Zero)
            return false;

        var root = Win32.GetAncestor(candidateWindow, Win32.GA_ROOT);
        return ContainsRoot(root == IntPtr.Zero ? candidateWindow : root);
    }

    internal bool ContainsPopup(Popup? popup) =>
        popup != null && _registeredRoots.ContainsKey(popup);

    internal bool ContainsRoot(IntPtr candidateRoot) =>
        ContainsRoot(Volatile.Read(ref _rootSnapshot), candidateRoot);

    internal static bool ContainsRoot(IReadOnlyList<IntPtr> registeredRoots, IntPtr candidateRoot)
    {
        if (candidateRoot == IntPtr.Zero)
            return false;

        for (var index = 0; index < registeredRoots.Count; index++)
        {
            if (registeredRoots[index] == candidateRoot)
                return true;
        }

        return false;
    }

    private void PublishSnapshot() =>
        Volatile.Write(ref _rootSnapshot, _registeredRoots.Values.Distinct().ToArray());

    private static IntPtr? TryGetRootWindow(Popup popup)
    {
        if (!popup.IsOpen || popup.Child is not Visual child)
            return null;

        var hwnd = (PresentationSource.FromVisual(child) as HwndSource)?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero)
            return null;

        var root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
        return root == IntPtr.Zero ? hwnd : root;
    }
}
