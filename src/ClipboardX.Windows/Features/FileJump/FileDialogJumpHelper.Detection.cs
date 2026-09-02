using System.IO;
using System.Text;

namespace ClipboardManager;

internal enum FileDialogKind
{
    None,
    /// <summary>#32770 + Shell 视图，或未检出子类型时的通用处理（地址栏）。</summary>
    ShellDefViewOrGeneral,
    /// <summary>DirectUIHWND + ToolbarWindow32 + Edit（较新通用对话框）。</summary>
    GeneralDirectUi,
    /// <summary>SysListView32 + ToolbarWindow32 + Edit（如部分旧式宿主）。</summary>
    SysListView,
    /// <summary>WPS 办公组件（wps/et/wpp 等）自带的「打开文件 / 另存为」等非 #32770 对话框。</summary>
    WpsCustom,
}

internal sealed class FileDialogClassSummary
{
    private bool _hasDirectUi;
    private bool _hasList;
    private bool _hasToolbar;
    private bool _hasEdit;
    private bool _hasShellDefView;

    /// <summary>
    /// Records one window class and returns whether enumeration still needs to continue.
    /// GeneralDirectUi is the highest-priority class-based result, so it is safe to stop once complete.
    /// </summary>
    internal bool Observe(string className)
    {
        if (className.Contains("DirectUIHWND", StringComparison.Ordinal))
            _hasDirectUi = true;
        if (string.Equals(className, "SysListView32", StringComparison.OrdinalIgnoreCase))
            _hasList = true;
        if (string.Equals(className, "ToolbarWindow32", StringComparison.OrdinalIgnoreCase))
            _hasToolbar = true;
        if (string.Equals(className, "Edit", StringComparison.OrdinalIgnoreCase))
            _hasEdit = true;
        if (string.Equals(className, "SHELLDLL_DefView", StringComparison.Ordinal))
            _hasShellDefView = true;

        return Classify() != FileDialogKind.GeneralDirectUi;
    }

    internal FileDialogKind Classify()
    {
        if (_hasDirectUi && _hasToolbar && _hasEdit)
            return FileDialogKind.GeneralDirectUi;
        if (_hasList && _hasToolbar && _hasEdit)
            return FileDialogKind.SysListView;
        if (_hasShellDefView)
            return FileDialogKind.ShellDefViewOrGeneral;
        return FileDialogKind.None;
    }
}

/// <summary>识别文件对话框类型，对齐 QuickSwitch 的 SysListView / DirectUI 启发式。</summary>
internal static partial class FileDialogJumpHelper
{
    private static readonly FileDialogClassificationPolicy ClassificationPolicy = new();
    private static readonly FileDialogWindowResolver WindowResolver = new(IsLikelyFileDialog);

    public static FileDialogKind ClassifyFileDialog(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd)) return FileDialogKind.None;
        var title = Win32.GetWindowText(hwnd);
        if (ClassificationPolicy.IsKnownNonFileDialogTitle(title)) return FileDialogKind.None;

        // WPS 不使用系统公共 #32770 对话框，须在类名判断之前识别。
        if (IsWpsSuiteFileDialog(hwnd))
            return FileDialogKind.WpsCustom;

        if (!Win32.GetWindowClassName(hwnd).Equals("#32770", StringComparison.Ordinal))
            return FileDialogKind.None;

        // Internet Download Manager 主界面为 #32770 + Explorer 风格子控件，易误判为公共对话框，
        // 且会触发下方整树 Class 收集导致明显卡顿。无 owner 的顶层且标题不像打开/保存时视为其主壳，不参与跳转。
        if (TryGetExeBaseNameLower(hwnd, out var idmExe)
            && idmExe == "idman"
            && ClassificationPolicy.ShouldExcludeIdmMainWindow(
                idmExe,
                Win32.GetWindow(hwnd, Win32.GW_OWNER) != IntPtr.Zero,
                title))
        {
            return FileDialogKind.None;
        }

        var descendantKind = CollectDescendantClassSummary(hwnd).Classify();
        if (descendantKind != FileDialogKind.None) return descendantKind;
        if (ClassificationPolicy.IsFileDialogTitle(title)) return FileDialogKind.ShellDefViewOrGeneral;
        return FileDialogKind.None;
    }

    public static bool IsLikelyFileDialog(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd)) return false;
        if (ClassificationPolicy.IsKnownNonFileDialogTitle(Win32.GetWindowText(hwnd))) return false;
        if (ClassifyFileDialog(hwnd) != FileDialogKind.None) return true;
        return CustomFileDialogStore.FindMatchingRule(hwnd) != null;
    }

    /// <summary>
    /// Applies the stricter title requirement used only by foreground-triggered
    /// passive picker opening. Keep this separate from <see cref="IsLikelyFileDialog"/>
    /// so an explicit Ctrl+G remains usable for untitled/custom dialogs.
    /// </summary>
    public static bool IsEligibleForPassivePicker(IntPtr hwnd) =>
        hwnd != IntPtr.Zero
        && Win32.IsWindow(hwnd)
        && ClassificationPolicy.IsEligibleForPassivePicker(Win32.GetWindowText(hwnd));

    /// <summary>
    /// 部分宿主（如微信）将键盘焦点落在对话框内子控件上时，<see cref="Win32.GetForegroundWindow"/> 可能返回子 HWND，
    /// 而 <see cref="ClassifyFileDialog"/> 只对 #32770 等顶层成立。沿 GetParent 链上溯直至找到可对 <see cref="IsLikelyFileDialog"/> 成立的窗口。
    /// </summary>
    public static IntPtr ResolveFileDialogHwndFromWindowOrAncestor(IntPtr start)
        => WindowResolver.Resolve(start);

    /// <summary>
    /// 仅做轻量判断（沿父链比类名、看 <see cref="Win32.GetLastActivePopup"/>），供高频焦点钩过滤；
    /// 不做 <see cref="ClassifyFileDialog"/>，避免在全局焦点事件上整树枚举子控件。
    /// </summary>
    public static bool QuickMayBeUnderFileDialog(IntPtr hwnd)
        => WindowResolver.QuickMayBeUnderFileDialog(hwnd);

    /// <summary>进程主模块基名（小写，无扩展名），用于识别 WPS 套件。</summary>
    private static bool TryGetExeBaseNameLower(IntPtr hwnd, out string name)
    {
        name = "";
        Win32.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return false;
        var h = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return false;
        try
        {
            var sb = new StringBuilder(1024);
            if (Win32.GetModuleFileNameEx(h, IntPtr.Zero, sb, sb.Capacity) == 0)
                return false;
            name = Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant();
            return name.Length > 0;
        }
        finally
        {
            Win32.CloseHandle(h);
        }
    }

    private static bool IsWpsSuiteFileDialog(IntPtr hwnd)
    {
        if (!TryGetExeBaseNameLower(hwnd, out var exe)
            || !ClassificationPolicy.IsWpsSuiteExecutable(exe))
        {
            return false;
        }

        var className = Win32.GetWindowClassName(hwnd);
        var title = Win32.GetWindowText(hwnd);
        return ClassificationPolicy.IsWpsSuiteFileDialog(
            exe,
            className,
            title,
            () => Win32.GetWindow(hwnd, Win32.GW_OWNER) != IntPtr.Zero,
            () => HasFileDialogishDescendant(hwnd),
            () => GetWpsWindowShape(hwnd));
    }

    private static bool HasFileDialogishDescendant(IntPtr root)
    {
        var found = false;
        var nodeCount = 0;
        const int maxNodes = 500;
        Win32.EnumChildWindows(root, (child, _) =>
        {
            if (++nodeCount > maxNodes)
                return false;

            var className = Win32.GetWindowClassName(child);
            found = className.Contains("Edit", StringComparison.OrdinalIgnoreCase)
                    || className.Contains("ComboBox", StringComparison.OrdinalIgnoreCase)
                    || className.Equals("SHELLDLL_DefView", StringComparison.Ordinal)
                    || className.Equals("SysListView32", StringComparison.OrdinalIgnoreCase)
                    || className.Contains("DirectUIHWND", StringComparison.Ordinal)
                    || className.Equals("ToolbarWindow32", StringComparison.OrdinalIgnoreCase);
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    private static WpsWindowShape GetWpsWindowShape(IntPtr hwnd)
    {
        if (!Win32.GetWindowRect(hwnd, out var rectangle))
            return default;

        return new WpsWindowShape(
            Win32.IsWindowVisible(hwnd),
            Win32.IsWindowEnabled(hwnd),
            rectangle.Right - rectangle.Left,
            rectangle.Bottom - rectangle.Top);
    }

    private static FileDialogClassSummary CollectDescendantClassSummary(IntPtr root)
    {
        var summary = new FileDialogClassSummary();
        var nodeCount = 0;
        const int maxNodes = 500;

        bool ObserveWindow(IntPtr hwnd)
        {
            if (++nodeCount > maxNodes)
                return false;
            return summary.Observe(Win32.GetWindowClassName(hwnd));
        }

        if (ObserveWindow(root))
        {
            // EnumChildWindows already walks all descendants. Recursing from every callback repeats
            // whole subtrees and previously blocked the WPF dispatcher for seconds on large dialogs.
            Win32.EnumChildWindows(root, (child, _) =>
            {
                return ObserveWindow(child);
            }, IntPtr.Zero);
        }

        return summary;
    }

    internal static bool IsKnownNonFileDialogTitle(string title) =>
        ClassificationPolicy.IsKnownNonFileDialogTitle(title);
}
