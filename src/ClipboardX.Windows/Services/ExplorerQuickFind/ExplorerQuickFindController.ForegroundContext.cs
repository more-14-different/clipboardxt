using System.Threading;

namespace ClipboardManager;

internal sealed record ExplorerQuickFindForegroundContext(
    IntPtr ForegroundHwnd,
    IntPtr ForegroundRoot,
    IntPtr ExplorerFrame,
    bool IsDesktop,
    bool IsOwnProcess,
    bool AcceptsTyping)
{
    internal static readonly ExplorerQuickFindForegroundContext Empty = new(
        IntPtr.Zero,
        IntPtr.Zero,
        IntPtr.Zero,
        IsDesktop: false,
        IsOwnProcess: false,
        AcceptsTyping: false);

    internal bool CanStartSession =>
        !IsOwnProcess
        && (IsDesktop || ExplorerFrame != IntPtr.Zero)
        && AcceptsTyping;
}

internal static class ExplorerQuickFindForegroundPolicy
{
    internal static bool FocusAcceptsTyping(
        IntPtr focus,
        string className,
        IntPtr caret,
        int left,
        int top,
        int right,
        int bottom)
    {
        // Shell editors can keep focus on a host such as DirectUIHWND.
        // A text caret still means Explorer owns the input, regardless of class.
        if (caret != IntPtr.Zero || (right > left && bottom > top))
            return false;

        // Modern Explorer address/search editors can expose only an XAML
        // input host (InputSiteWindowClass/DesktopChildSiteBridge), with no
        // Win32 Edit or caret. Only known shell browsing controls may start
        // quick find; absence of editor evidence is not sufficient.
        return focus != IntPtr.Zero
            && (className.Equals("DirectUIHWND", StringComparison.OrdinalIgnoreCase)
                || className.Equals("SysListView32", StringComparison.OrdinalIgnoreCase)
                || className.Equals("SysTreeView32", StringComparison.OrdinalIgnoreCase)
                || className.Equals("SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase));
    }

    internal static bool IsSequentialParentForeground(
        ExplorerQuickFindForegroundContext foreground,
        IntPtr sequentialParentWindow) =>
        sequentialParentWindow != IntPtr.Zero
        && foreground.IsOwnProcess
        && foreground.ForegroundRoot == sequentialParentWindow;

    internal static bool ShouldReleaseActiveSessionForTypingContext(
        ExplorerQuickFindForegroundContext foreground,
        bool isExplicitlyScoped,
        bool sequentialInputOwnerConfirmed) =>
        !isExplicitlyScoped
        && !sequentialInputOwnerConfirmed
        && !foreground.IsOwnProcess
        && !foreground.AcceptsTyping;

    internal static bool ShouldRouteOwnProcessSessionToActiveHandler(
        bool sessionActive,
        bool isExplicitlyScoped,
        bool isSequentialParentForeground) =>
        sessionActive
        && (isExplicitlyScoped || isSequentialParentForeground);
}

public sealed partial class ExplorerQuickFindController
{
    private ExplorerQuickFindForegroundContext ReadForegroundContext() =>
        Volatile.Read(ref _foregroundContext);

    private void RefreshForegroundContext(IntPtr foregroundHwnd)
    {
        if (foregroundHwnd == IntPtr.Zero || !Win32.IsWindow(foregroundHwnd))
        {
            Volatile.Write(ref _foregroundContext, ExplorerQuickFindForegroundContext.Empty);
            return;
        }

        Win32.GetWindowThreadProcessId(foregroundHwnd, out var processId);
        var isOwnProcess = processId == Environment.ProcessId;
        var windowClass = Win32.GetWindowClassName(foregroundHwnd);
        var isDesktop = windowClass.Equals("Progman", StringComparison.OrdinalIgnoreCase)
            || windowClass.Equals("WorkerW", StringComparison.OrdinalIgnoreCase);
        var frame = isDesktop || isOwnProcess
            ? IntPtr.Zero
            : FileManagerPathCollector.TryFindExplorerCabinetFrame(foregroundHwnd);
        var root = Win32.GetAncestor(foregroundHwnd, Win32.GA_ROOT);
        var focusHost = isDesktop ? foregroundHwnd : frame;
        var acceptsTyping = focusHost != IntPtr.Zero
            && QuickCheckFocusNotEditBox(focusHost);

        Volatile.Write(
            ref _foregroundContext,
            new ExplorerQuickFindForegroundContext(
                foregroundHwnd,
                root,
                frame,
                isDesktop,
                isOwnProcess,
                acceptsTyping));
    }

    private void RefreshForegroundFocus(IntPtr focusedHwnd)
    {
        var current = ReadForegroundContext();
        if (focusedHwnd == IntPtr.Zero)
            return;

        // Foreground classification can precede Explorer's final child-focus
        // setup, and some shell surfaces omit a later foreground event. A
        // focus event is therefore also a recovery signal for an empty/stale
        // snapshot; this work stays on the WinEvent hook thread, never in the
        // low-level keyboard callback.
        var liveForeground = Win32.GetForegroundWindow();
        if (liveForeground != current.ForegroundHwnd
            || (!current.IsDesktop
                && !current.IsOwnProcess
                && current.ExplorerFrame == IntPtr.Zero))
        {
            RefreshForegroundContext(liveForeground);
            current = ReadForegroundContext();
        }

        if (current.IsDesktop)
        {
            Volatile.Write(
                ref _foregroundContext,
                current with
                {
                    AcceptsTyping = QuickCheckFocusNotEditBox(current.ForegroundHwnd)
                });
            return;
        }

        if (current.ExplorerFrame == IntPtr.Zero)
            return;

        // Focus HWNDs inside Explorer share the frame's root. Avoid the
        // EnumWindows fallback here; foreground classification already found
        // the frame, and focus events only need to refresh editability.
        var focusedRoot = Win32.GetAncestor(focusedHwnd, Win32.GA_ROOT);
        if (focusedRoot != current.ExplorerFrame)
        {
            RefreshForegroundContext(liveForeground);
            return;
        }

        Volatile.Write(
            ref _foregroundContext,
            current with { AcceptsTyping = QuickCheckFocusNotEditBox(current.ExplorerFrame) });
    }

    private static void StaticForegroundWinEventProc(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint eventThread,
        uint eventTime)
    {
        var owner = s_owner;
        if (owner == null) return;
        try
        {
            if (eventType == Win32.EVENT_SYSTEM_FOREGROUND)
                owner.RefreshForegroundContext(hwnd);
            else if (eventType == Win32.EVENT_OBJECT_FOCUS)
                owner.RefreshForegroundFocus(hwnd);
        }
        catch (Exception ex)
        {
            LogDiag($"foreground context event failed: {ex.Message}");
        }
    }
}
