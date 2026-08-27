using System.Reflection;
using System.Runtime.InteropServices;

namespace ClipboardManager;

internal readonly record struct ExplorerShellWindowEntry(
    IntPtr ReportedHwnd,
    string Path);

/// <summary>
/// Enumerates Shell.Application Explorer windows and owns their shared cache, locks,
/// reflection details and COM lifetimes.
/// </summary>
internal sealed class ExplorerShellWindowCatalog
{
    private const int FreshCacheMilliseconds = 15_000;
    private const int QuickStaleCacheMilliseconds = 60_000;

    private readonly object _cacheGate = new();
    private readonly object _enumerationGate = new();
    private readonly Func<IReadOnlyList<ExplorerShellWindowEntry>> _enumerateFresh;
    private readonly Func<long> _getTickMilliseconds;
    private ExplorerShellWindowEntry[]? _cache;
    private long _cacheTick;

    public ExplorerShellWindowCatalog()
        : this(EnumerateShellWindows, static () => Environment.TickCount64)
    {
    }

    internal ExplorerShellWindowCatalog(
        Func<IReadOnlyList<ExplorerShellWindowEntry>> enumerateFresh,
        Func<long> getTickMilliseconds)
    {
        _enumerateFresh = enumerateFresh;
        _getTickMilliseconds = getTickMilliseconds;
    }

    public IReadOnlyList<ExplorerShellWindowEntry> GetEntries(
        bool allowBlockingRefresh,
        bool allowStaleCache,
        out bool cacheHit)
    {
        cacheHit = false;
        if (TryGetCache(FreshCacheMilliseconds, out var cached))
        {
            cacheHit = true;
            return cached;
        }

        if (allowStaleCache
            && TryGetCache(QuickStaleCacheMilliseconds, out cached))
        {
            cacheHit = true;
            return cached;
        }

        if (!allowBlockingRefresh) return [];

        lock (_enumerationGate)
        {
            if (TryGetCache(FreshCacheMilliseconds, out cached)
                || (allowStaleCache
                    && TryGetCache(QuickStaleCacheMilliseconds, out cached)))
            {
                cacheHit = true;
                return cached;
            }

            var fresh = Copy(_enumerateFresh());
            lock (_cacheGate)
            {
                _cache = fresh;
                _cacheTick = _getTickMilliseconds();
            }

            return Copy(fresh);
        }
    }

    /// <summary>Bypasses the general cache without replacing it; used by navigation monitoring.</summary>
    public IReadOnlyList<ExplorerShellWindowEntry> GetFreshEntries()
    {
        lock (_enumerationGate)
            return Copy(_enumerateFresh());
    }

    private bool TryGetCache(
        int maxAgeMilliseconds,
        out ExplorerShellWindowEntry[] entries)
    {
        entries = [];
        var now = _getTickMilliseconds();
        lock (_cacheGate)
        {
            if (_cache == null
                || now - _cacheTick < 0
                || now - _cacheTick > maxAgeMilliseconds)
            {
                return false;
            }

            entries = Copy(_cache);
            return true;
        }
    }

    private static ExplorerShellWindowEntry[] Copy(
        IReadOnlyList<ExplorerShellWindowEntry> entries)
    {
        var copy = new ExplorerShellWindowEntry[entries.Count];
        for (var index = 0; index < entries.Count; index++)
            copy[index] = entries[index];
        return copy;
    }

    private static IReadOnlyList<ExplorerShellWindowEntry> EnumerateShellWindows()
    {
        var result = new List<ExplorerShellWindowEntry>();
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        object? shell = null;
        object? windows = null;
        try
        {
            if (shellType == null) return result;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return result;
            windows = GetShellWindows(shell);
            if (windows == null) return result;

            var windowsType = windows.GetType();
            var countValue = windowsType.InvokeMember(
                "Count",
                BindingFlags.GetProperty,
                null,
                windows,
                null);
            var count = Convert.ToInt32(countValue);
            for (var index = 0; index < count; index++)
            {
                object? window = null;
                try
                {
                    window = windowsType.InvokeMember(
                        "Item",
                        BindingFlags.InvokeMethod,
                        null,
                        windows,
                        [index]);
                    if (window == null) continue;

                    var path = ReadWindowPath(window);
                    if (string.IsNullOrEmpty(path)) continue;
                    result.Add(new ExplorerShellWindowEntry(
                        ReadWindowHandle(window),
                        path));
                }
                finally
                {
                    if (window != null) Marshal.ReleaseComObject(window);
                }
            }
        }
        catch
        {
            // A partial or unavailable Shell catalog is represented by the entries read so far.
        }
        finally
        {
            if (windows != null) Marshal.ReleaseComObject(windows);
            if (shell != null) Marshal.ReleaseComObject(shell);
        }

        return result;
    }

    private static object? GetShellWindows(object shell)
    {
        var shellType = shell.GetType();
        try
        {
            return shellType.InvokeMember(
                "Windows",
                BindingFlags.InvokeMethod,
                null,
                shell,
                null);
        }
        catch
        {
            // Some hosts expose Windows as a property rather than a method.
        }

        try
        {
            return shellType.InvokeMember(
                "Windows",
                BindingFlags.GetProperty,
                null,
                shell,
                null);
        }
        catch
        {
            return null;
        }
    }

    private static IntPtr ReadWindowHandle(object window)
    {
        var type = window.GetType();
        foreach (var propertyName in new[] { "HWND", "Hwnd" })
        {
            try
            {
                var value = type.InvokeMember(
                    propertyName,
                    BindingFlags.GetProperty | BindingFlags.IgnoreCase,
                    null,
                    window,
                    null);
                if (value == null) continue;
                var handle = ConvertToHandle(value);
                if (handle != IntPtr.Zero) return handle;
            }
            catch
            {
                // Try the alternate property spelling.
            }
        }

        return IntPtr.Zero;
    }

    private static IntPtr ConvertToHandle(object value)
    {
        if (value is IntPtr handle) return handle;
        try
        {
            return new IntPtr(Convert.ToInt64(
                value,
                System.Globalization.CultureInfo.InvariantCulture));
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static string? ReadWindowPath(object window)
    {
        object? document = null;
        object? folder = null;
        object? self = null;
        try
        {
            document = window.GetType().InvokeMember(
                "Document",
                BindingFlags.GetProperty,
                null,
                window,
                null);
            if (document == null) return null;
            folder = document.GetType().InvokeMember(
                "Folder",
                BindingFlags.GetProperty,
                null,
                document,
                null);
            if (folder == null) return null;
            self = folder.GetType().InvokeMember(
                "Self",
                BindingFlags.GetProperty,
                null,
                folder,
                null);
            if (self == null) return null;
            return self.GetType().InvokeMember(
                "Path",
                BindingFlags.GetProperty,
                null,
                self,
                null)?.ToString();
        }
        catch
        {
            return null;
        }
        finally
        {
            if (self != null) Marshal.ReleaseComObject(self);
            if (folder != null) Marshal.ReleaseComObject(folder);
            if (document != null) Marshal.ReleaseComObject(document);
        }
    }
}
