using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ClipboardManager;

public sealed partial class ExplorerQuickFindController : IDisposable
{
    private static bool QuickCheckFocusNotEditBox(IntPtr explorerFrame)
    {
        var foreground = Win32.GetForegroundWindow();
        if (foreground != explorerFrame
            && Win32.GetAncestor(foreground, Win32.GA_ROOT) != explorerFrame)
            return false;

        var gti = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
        // Thread zero reads the actual foreground input queue, including shell
        // editors hosted on a different thread from the Explorer frame.
        if (!Win32.GetGUIThreadInfo(0, ref gti))
            return false;

        var focus = gti.hwndFocus;
        var cls = focus == IntPtr.Zero ? "" : Win32.GetWindowClassName(focus);
        return ExplorerQuickFindForegroundPolicy.FocusAcceptsTyping(
            focus,
            cls,
            gti.hwndCaret,
            gti.rcCaret.Left,
            gti.rcCaret.Top,
            gti.rcCaret.Right,
            gti.rcCaret.Bottom);
    }

    private static bool QuickCheckFocusAcceptsTextPaste(IntPtr explorerFrame)
    {
        var foreground = Win32.GetForegroundWindow();
        if (foreground != explorerFrame
            && Win32.GetAncestor(foreground, Win32.GA_ROOT) != explorerFrame)
        {
            return false;
        }

        var gti = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
        if (!Win32.GetGUIThreadInfo(0, ref gti))
            return false;

        var focus = gti.hwndFocus;
        var className = focus == IntPtr.Zero ? "" : Win32.GetWindowClassName(focus);
        return ExplorerQuickFindPasteStartupPolicy.FocusAcceptsPasteToSearch(
            focus,
            className,
            gti.hwndCaret,
            gti.rcCaret.Left,
            gti.rcCaret.Top,
            gti.rcCaret.Right,
            gti.rcCaret.Bottom);
    }

    /// <summary>会话中快速判断前台是否仍是目标资源管理器。</summary>
    private bool IsStillTargetExplorer(ExplorerQuickFindForegroundContext foreground)
    {
        if (IsSequentialParentForeground(foreground))
            return true;
        if (_explicitSessionHostRoot != IntPtr.Zero)
        {
            return foreground.ForegroundRoot != IntPtr.Zero
                && foreground.ForegroundRoot == _explicitSessionHostRoot;
        }
        if (_sessionExplorerFrame == IntPtr.Zero) return false;
        return foreground.ExplorerFrame == _sessionExplorerFrame
            || (foreground.IsDesktop && foreground.ForegroundHwnd == _sessionExplorerFrame);
    }

    private bool IsSequentialParentForeground(ExplorerQuickFindForegroundContext foreground) =>
        ExplorerQuickFindForegroundPolicy.IsSequentialParentForeground(
            foreground,
            new IntPtr(Interlocked.Read(ref _sequentialParentWindow)));

    // ===================== 键盘状态工具 =====================

    private static void CaptureKeyState(
        bool controlDown,
        bool altDown,
        bool shiftDown,
        bool windowsDown,
        out byte[] keyState)
    {
        keyState = new byte[256];
        Win32.GetKeyboardState(keyState);
        KeyboardCharacterKeyState.ReconcileModifiers(
            keyState,
            controlDown,
            altDown,
            shiftDown,
            windowsDown);
    }

    private static bool TryGetChar(uint vk, uint scan, byte[] keyState, out char ch)
    {
        ch = '\0';
        var sb = new StringBuilder(8);
        var n = Win32.ToUnicode(vk, scan, keyState, sb, sb.Capacity, 0);
        if (n != 1 || sb.Length <= 0) return false;
        ch = sb[0];
        return !char.IsControl(ch);
    }

    // ===================== 错误格式化 =====================

    private static string FormatError(int err)
    {
        if (err == EverythingIpc.LastErrorDllNotFound)
            return "未找到 Everything64.dll。请把 Everything 安装目录下的 DLL 复制到 ClipboardX 同目录，或将该目录加入 PATH。";
        if (err == EverythingIpc.LastErrorInterop)
            return "调用 Everything 接口失败（体系结构或版本不匹配）。";
        return $"Everything 查询失败（错误码 {err}）。请确认 Everything 已运行且权限一致。";
    }

    // ===================== 诊断日志 =====================

    private static bool DiagEnabled =>
#if DEBUG
        true
#else
        string.Equals(Environment.GetEnvironmentVariable("CLIPBOARDX_DEBUG_EXPLORER_QF"), "1", StringComparison.Ordinal)
#endif
        ;

    private static void LogDiag(string message)
    {
        if (!DiagEnabled) return;
        var line = "[ExplorerQF] " + message;
        try
        {
            System.Diagnostics.Trace.WriteLine(line);
#if DEBUG
            System.Diagnostics.Debug.WriteLine(line);
#endif
            Win32.OutputDebugString(line + "\n");
        }
        catch { /* ignore */ }
    }

    private static void TryAppendLog(string detail)
    {
        try
        {
            File.AppendAllText(AppPaths.ExplorerQuickFindLogFile,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {detail}{Environment.NewLine}");
        }
        catch { /* ignore */ }
    }
}

