namespace ClipboardManager;

/// <summary>
/// Resolves a window to its containing file dialog using only HWND topology.
/// Full dialog classification remains an injected policy.
/// </summary>
internal sealed class FileDialogWindowResolver
{
    private const int ResolveParentLimit = 64;
    private const int QuickParentLimit = 14;
    private const string CommonDialogClassName = "#32770";

    private readonly Func<IntPtr, bool> _isLikelyFileDialog;
    private readonly Func<IntPtr, bool> _isWindow;
    private readonly Func<IntPtr, IntPtr> _getParent;
    private readonly Func<IntPtr, IntPtr> _getRoot;
    private readonly Func<IntPtr, IntPtr> _getLastActivePopup;
    private readonly Func<IntPtr, string> _getWindowClassName;

    public FileDialogWindowResolver(
        Func<IntPtr, bool> isLikelyFileDialog,
        Func<IntPtr, bool>? isWindow = null,
        Func<IntPtr, IntPtr>? getParent = null,
        Func<IntPtr, IntPtr>? getRoot = null,
        Func<IntPtr, IntPtr>? getLastActivePopup = null,
        Func<IntPtr, string>? getWindowClassName = null)
    {
        _isLikelyFileDialog = isLikelyFileDialog
            ?? throw new ArgumentNullException(nameof(isLikelyFileDialog));
        _isWindow = isWindow ?? Win32.IsWindow;
        _getParent = getParent ?? Win32.GetParent;
        _getRoot = getRoot ?? (static hwnd => Win32.GetAncestor(hwnd, Win32.GA_ROOT));
        _getLastActivePopup = getLastActivePopup ?? Win32.GetLastActivePopup;
        _getWindowClassName = getWindowClassName ?? Win32.GetWindowClassName;
    }

    public IntPtr Resolve(IntPtr start)
    {
        if (start == IntPtr.Zero || !_isWindow(start))
            return IntPtr.Zero;

        var window = start;
        for (var index = 0; index < ResolveParentLimit && window != IntPtr.Zero; index++)
        {
            if (_isLikelyFileDialog(window))
                return window;
            window = _getParent(window);
        }

        var root = _getRoot(start);
        if (root == IntPtr.Zero)
            return IntPtr.Zero;

        if (TryResolvePopup(start, out var popup))
            return popup;
        if (root != start && TryResolvePopup(root, out popup))
            return popup;
        if (root != start && _isLikelyFileDialog(root))
            return root;

        return IntPtr.Zero;
    }

    public bool QuickMayBeUnderFileDialog(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !_isWindow(hwnd))
            return false;

        var window = hwnd;
        for (var index = 0; index < QuickParentLimit && window != IntPtr.Zero; index++)
        {
            if (IsCommonDialogClass(window))
                return true;
            window = _getParent(window);
        }

        var root = _getRoot(hwnd);
        if (root == IntPtr.Zero)
            return false;

        var popup = _getLastActivePopup(root);
        return popup != IntPtr.Zero
               && popup != root
               && _isWindow(popup)
               && IsCommonDialogClass(popup);
    }

    private bool TryResolvePopup(IntPtr owner, out IntPtr popup)
    {
        popup = _getLastActivePopup(owner);
        return popup != IntPtr.Zero
               && popup != owner
               && _isWindow(popup)
               && _isLikelyFileDialog(popup);
    }

    private bool IsCommonDialogClass(IntPtr hwnd) =>
        _getWindowClassName(hwnd).Equals(CommonDialogClassName, StringComparison.Ordinal);
}
