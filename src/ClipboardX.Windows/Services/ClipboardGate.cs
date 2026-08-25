namespace ClipboardManager;

/// <summary>在通过剪贴板读取 TC/XY 等路径时，避免写入剪贴板被当作新的历史条目。</summary>
internal static class ClipboardGate
{
    private static int _depth;
    private static long _suppressUntilTick;

    public static void Enter() => System.Threading.Interlocked.Increment(ref _depth);

    public static void Exit()
    {
        if (System.Threading.Interlocked.Decrement(ref _depth) == 0)
        {
            // WM_CLIPBOARDUPDATE 可能晚于内部采集线程恢复剪贴板后才投递到 UI 线程。
            // 给 TC/XYplorer 等内部读路径留下短回波窗口，避免弹出 Ctrl+G 面板被误报成用户复制。
            System.Threading.Interlocked.Exchange(ref _suppressUntilTick, Environment.TickCount64 + 500);
        }
    }

    public static bool IsActive =>
        System.Threading.Volatile.Read(ref _depth) > 0
        || Environment.TickCount64 <= System.Threading.Volatile.Read(ref _suppressUntilTick);
}
