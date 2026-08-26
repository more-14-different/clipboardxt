namespace ClipboardManager.Services;

/// <summary>协调指定 Explorer 或桌面窗口的当前文件系统选区采集。</summary>
internal static class ExplorerSelectionCollector
{
    internal static IReadOnlyList<string> Collect(IntPtr foregroundHwnd)
    {
        var sourceRoot = ResolveSourceRoot(foregroundHwnd);
        if (sourceRoot == IntPtr.Zero)
            return Array.Empty<string>();

        var isDesktopHost = ExplorerWindowClassifier.IsDesktopHost(
                                Win32.GetWindowClassName(foregroundHwnd))
                            || ExplorerWindowClassifier.IsDesktopHost(
                                Win32.GetWindowClassName(sourceRoot));
        var coordinator = new ExplorerSelectionCaptureCoordinator(
            () => CaptureDesktopSelection(sourceRoot),
            ExplorerAutomationSelectionReader.Read,
            ExplorerClipboardSelectionFallback.Read);
        return coordinator.Capture(sourceRoot, isDesktopHost);
    }

    private static IntPtr ResolveSourceRoot(IntPtr foregroundHwnd)
    {
        if (foregroundHwnd == IntPtr.Zero) return IntPtr.Zero;
        var root = Win32.GetAncestor(foregroundHwnd, Win32.GA_ROOT);
        return root == IntPtr.Zero ? foregroundHwnd : root;
    }

    private static IReadOnlyList<string> CaptureDesktopSelection(IntPtr sourceRoot)
    {
        var strategy = new DesktopSelectionCaptureStrategy(
            new DesktopShellSelectionReader(new DesktopShellSelectionSourceProvider()).Read,
            ExplorerAutomationSelectionReader.ReadDesktopLegacy,
            () => ExplorerClipboardSelectionFallback.Read(sourceRoot));
        var selection = strategy.Capture();
        ClipboardDiagnosticsLog.Write(
            $"explorer selection collect source=desktop count={selection.Count}");
        return selection;
    }
}
