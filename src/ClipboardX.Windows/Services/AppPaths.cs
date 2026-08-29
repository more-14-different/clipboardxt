using System.IO;
using System.Text.Json;

namespace ClipboardManager;

/// <summary>
/// Resolves the immutable bootstrap location and the user-selectable configuration/data roots.
/// The bootstrap never lives inside either selectable root, so the application can always find them.
/// </summary>
internal static class AppPaths
{
#if CLIPX_FULL
    private const string ProductDirName = "ClipboardX";
    public const string MutexName = "ClipboardX_F7A2E9B0";
#elif CLIPX_CLIPBOARD
    private const string ProductDirName = "ClipboardX-clipboard";
    public const string MutexName = "ClipboardX_Clipboard_A1B2C3D4";
#elif CLIPX_FILEJUMP
    private const string ProductDirName = "ClipboardX-filejump";
    public const string MutexName = "ClipboardX_FileJump_E5F6G7H8";
#else
    private const string ProductDirName = "ClipboardX";
    public const string MutexName = "ClipboardX_F7A2E9B0";
#endif

    private const int BootstrapVersion = 1;
    private static readonly object Sync = new();
    private static StorageLocations? _locations;
    private static string? _bootstrapFile;
    private static string? _legacyFlatRoot;
    private static bool _isPortable;

    internal sealed record StorageLocations(string ConfigRoot, string DataRoot);

    private sealed class BootstrapDocument
    {
        public int Version { get; set; } = BootstrapVersion;
        public string ConfigRoot { get; set; } = "";
        public string DataRoot { get; set; } = "";
    }

    public static bool IsPortable => _isPortable;
    public static string BootstrapFile => _bootstrapFile
        ?? throw new InvalidOperationException("AppPaths.Initialize() has not been called.");
    public static string ConfigRoot => Current.ConfigRoot;
    public static string DataRoot => Current.DataRoot;

    public static string SettingsFile => Path.Combine(ConfigRoot, "settings.json");
    public static string CustomDialogsFile => Path.Combine(ConfigRoot, "panels", "file-jump", "custom-dialogs.json");
    public static string FileJumpPanelStateFile => Path.Combine(DataRoot, "panels", "file-jump", "state.json");
    public static string ExplorerQuickFindPanelStateFile => Path.Combine(DataRoot, "panels", "explorer-quick-find", "state.json");
    public static string SqliteDbFile => Path.Combine(DataRoot, "panels", "clipboard", "history.db");
    public static string ShellNavigateLogFile => Path.Combine(DataRoot, "logs", "shell-navigate.log");
    public static string ClipboardDiagnosticsLogFile => Path.Combine(DataRoot, "logs", "clipboard-diagnostics.log");
    public static string ExplorerQuickFindLogFile => Path.Combine(DataRoot, "logs", "explorer-quick-find.log");
    public static string BackupsDirectory => Path.Combine(DataRoot, "backups");

    public static string LegacyRoamingDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardX");

    public static string LegacyClipboardManagerDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardManager");

    internal static StorageLocations Current
    {
        get
        {
            lock (Sync)
                return _locations ?? throw new InvalidOperationException("AppPaths.Initialize() has not been called.");
        }
    }

    internal static IDisposable OverrideForTests(string bootstrapFile, StorageLocations locations)
    {
        lock (Sync)
        {
            var previousLocations = _locations;
            var previousBootstrap = _bootstrapFile;
            var previousLegacyRoot = _legacyFlatRoot;
            var previousPortable = _isPortable;
            _bootstrapFile = Path.GetFullPath(bootstrapFile);
            _legacyFlatRoot = Path.GetDirectoryName(_bootstrapFile);
            _isPortable = false;
            _locations = locations;
            return new RestoreScope(() =>
            {
                lock (Sync)
                {
                    _locations = previousLocations;
                    _bootstrapFile = previousBootstrap;
                    _legacyFlatRoot = previousLegacyRoot;
                    _isPortable = previousPortable;
                }
            });
        }
    }

    private sealed class RestoreScope(Action restore) : IDisposable
    {
        private Action? _restore = restore;
        public void Dispose() => Interlocked.Exchange(ref _restore, null)?.Invoke();
    }

    public static void Initialize(bool runningFromPerUserInstall)
    {
        lock (Sync)
        {
            if (_locations != null) return;

            _isPortable = !runningFromPerUserInstall && !IsDebugBuild;
            _legacyFlatRoot = _isPortable
                ? Path.Combine(GetPortableDataHostDirectory(), "Data")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductDirName);
            _bootstrapFile = Path.Combine(_legacyFlatRoot, "bootstrap.json");

            var defaults = new StorageLocations(
                Path.Combine(_legacyFlatRoot, "Config"),
                Path.Combine(_legacyFlatRoot, "Data"));
            _locations = File.Exists(_bootstrapFile)
                ? ReadBootstrap(_bootstrapFile)
                : defaults;

            EnsureUsableRoot(_locations.ConfigRoot, nameof(StorageLocations.ConfigRoot));
            EnsureUsableRoot(_locations.DataRoot, nameof(StorageLocations.DataRoot));

            if (!File.Exists(_bootstrapFile))
            {
                MigrateLegacyFlatLayout(_legacyFlatRoot, _locations);
                WriteBootstrap(_locations);
            }
            MigrateLegacyRoamingSettings(_locations.ConfigRoot);
        }
    }

    internal static void CommitStorageLocations(StorageLocations locations)
    {
        var normalized = NormalizeAndValidate(locations.ConfigRoot, locations.DataRoot);
        EnsureUsableRoot(normalized.ConfigRoot, nameof(StorageLocations.ConfigRoot));
        EnsureUsableRoot(normalized.DataRoot, nameof(StorageLocations.DataRoot));

        lock (Sync)
        {
            WriteBootstrap(normalized);
            _locations = normalized;
        }
    }

    /// <summary>Prepares the installed bootstrap without changing the currently running portable instance.</summary>
    internal static void MergePortableDataDirectoryIntoPerUserLayout(string portableDataDirectory)
    {
        var installedBase = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ProductDirName);
        var installedBootstrap = Path.Combine(installedBase, "bootstrap.json");
        if (File.Exists(installedBootstrap)) return; // an existing installation remains authoritative

        Directory.CreateDirectory(installedBase);
        var hasExistingInstalledData = new[]
        {
            "settings.json", "custom_file_dialogs.json", "clipboard_history.db",
        }.Any(name => File.Exists(Path.Combine(installedBase, name)));

        StorageLocations installedLocations;
        if (hasExistingInstalledData)
        {
            installedLocations = new StorageLocations(
                Path.Combine(installedBase, "Config"),
                Path.Combine(installedBase, "Data"));
            MigrateLegacyFlatLayout(installedBase, installedLocations);
        }
        else
        {
            var current = Current;
            var portableRoot = NormalizeDirectory(portableDataDirectory);
            var configIsPortable = IsSameOrNested(current.ConfigRoot, portableRoot);
            var dataIsPortable = IsSameOrNested(current.DataRoot, portableRoot);
            installedLocations = new StorageLocations(
                configIsPortable ? Path.Combine(installedBase, "Config") : current.ConfigRoot,
                dataIsPortable ? Path.Combine(installedBase, "Data") : current.DataRoot);
            if (configIsPortable)
                StorageMigrationService.CopyRootForInstall(current.ConfigRoot, installedLocations.ConfigRoot, isDataRoot: false);
            if (dataIsPortable)
                StorageMigrationService.CopyRootForInstall(current.DataRoot, installedLocations.DataRoot, isDataRoot: true);
        }

        WriteBootstrapAt(installedBootstrap, installedLocations);
    }

    internal static StorageLocations NormalizeAndValidate(string configRoot, string dataRoot)
    {
        if (string.IsNullOrWhiteSpace(configRoot))
            throw new ArgumentException("配置目录不能为空。", nameof(configRoot));
        if (string.IsNullOrWhiteSpace(dataRoot))
            throw new ArgumentException("数据目录不能为空。", nameof(dataRoot));

        var config = NormalizeDirectory(configRoot);
        var data = NormalizeDirectory(dataRoot);
        if (IsVolumeRoot(config) || IsVolumeRoot(data))
            throw new ArgumentException("不能把磁盘根目录直接用作 ClipboardX 存储目录。请选择一个专用子目录。", nameof(dataRoot));
        if (string.Equals(config, data, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("配置目录和数据目录必须不同。数据会按用途单独管理。", nameof(dataRoot));
        if (IsNested(config, data) || IsNested(data, config))
            throw new ArgumentException("配置目录和数据目录不能互相包含。", nameof(dataRoot));
        if (_bootstrapFile != null)
        {
            var bootstrapDirectory = NormalizeDirectory(Path.GetDirectoryName(_bootstrapFile)!);
            if (string.Equals(config, bootstrapDirectory, StringComparison.OrdinalIgnoreCase)
                || string.Equals(data, bootstrapDirectory, StringComparison.OrdinalIgnoreCase)
                || IsNested(bootstrapDirectory, config)
                || IsNested(bootstrapDirectory, data))
                throw new ArgumentException("配置和数据目录不能包含固定的位置索引文件。请选择更具体的专用子目录。", nameof(dataRoot));
        }
        if (!_isPortable)
        {
            var executableDirectory = NormalizeDirectory(GetPortableDataHostDirectory());
            if (string.Equals(config, executableDirectory, StringComparison.OrdinalIgnoreCase)
                || string.Equals(data, executableDirectory, StringComparison.OrdinalIgnoreCase)
                || IsNested(config, executableDirectory)
                || IsNested(data, executableDirectory)
                || IsNested(executableDirectory, config)
                || IsNested(executableDirectory, data))
                throw new ArgumentException("配置和数据目录不能放在程序/构建输出目录内。", nameof(dataRoot));
        }

        return new StorageLocations(config, data);
    }

    private static bool IsDebugBuild
    {
        get
        {
#if DEBUG
            return true;
#else
            return false;
#endif
        }
    }

    private static string NormalizeDirectory(string path) =>
        Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsNested(string candidate, string parent) =>
        candidate.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrNested(string candidate, string parent) =>
        string.Equals(NormalizeDirectory(candidate), NormalizeDirectory(parent), StringComparison.OrdinalIgnoreCase)
        || IsNested(NormalizeDirectory(candidate), NormalizeDirectory(parent));

    private static bool IsVolumeRoot(string path) =>
        string.Equals(
            path,
            Path.GetPathRoot(path)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private static StorageLocations ReadBootstrap(string path)
    {
        try
        {
            var doc = JsonSerializer.Deserialize<BootstrapDocument>(File.ReadAllText(path));
            if (doc == null || doc.Version != BootstrapVersion)
                throw new InvalidDataException($"不支持的 bootstrap 版本：{doc?.Version}");
            return NormalizeAndValidate(doc.ConfigRoot, doc.DataRoot);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new InvalidDataException($"无法读取 ClipboardX 存储位置：{path}\n{ex.Message}", ex);
        }
    }

    private static void WriteBootstrap(StorageLocations locations)
    {
        var path = _bootstrapFile
                   ?? throw new InvalidOperationException("Bootstrap path is not initialized.");
        WriteBootstrapAt(path, locations);
    }

    private static void WriteBootstrapAt(string path, StorageLocations locations)
    {
        var json = JsonSerializer.Serialize(new BootstrapDocument
        {
            Version = BootstrapVersion,
            ConfigRoot = locations.ConfigRoot,
            DataRoot = locations.DataRoot,
        }, new JsonSerializerOptions { WriteIndented = true });
        AtomicFile.WriteAllText(path, json);
    }

    private static void EnsureUsableRoot(string path, string description)
    {
        try
        {
            Directory.CreateDirectory(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"{description} 不能是符号链接或目录联接：{path}");
            var probe = Path.Combine(path, $".clipboardx-write-probe-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException($"{description} 不可用：{path}\n{ex.Message}", ex);
        }
    }

    private static void MigrateLegacyFlatLayout(string legacyRoot, StorageLocations target)
    {
        Directory.CreateDirectory(target.ConfigRoot);
        Directory.CreateDirectory(target.DataRoot);

        CopyJsonIfMissing(Path.Combine(legacyRoot, "settings.json"), Path.Combine(target.ConfigRoot, "settings.json"));
        CopyJsonIfMissing(Path.Combine(legacyRoot, "custom_file_dialogs.json"),
            Path.Combine(target.ConfigRoot, "panels", "file-jump", "custom-dialogs.json"));
        StorageMigrationService.CopySqliteDatabaseIfMissing(
            Path.Combine(legacyRoot, "clipboard_history.db"),
            Path.Combine(target.DataRoot, "panels", "clipboard", "history.db"));
        CopyIfMissing(Path.Combine(legacyRoot, "shell_navigate.log"),
            Path.Combine(target.DataRoot, "logs", "shell-navigate.log"));
        CopyIfMissing(Path.Combine(legacyRoot, "clipboard_diagnostics.log"),
            Path.Combine(target.DataRoot, "logs", "clipboard-diagnostics.log"));
        CopyIfMissing(Path.Combine(legacyRoot, "explorer_quickfind.log"),
            Path.Combine(target.DataRoot, "logs", "explorer-quick-find.log"));
    }

    private static void MigrateLegacyRoamingSettings(string configRoot)
    {
        var settings = Path.Combine(configRoot, "settings.json");
        CopyJsonIfMissing(Path.Combine(LegacyRoamingDir, "settings.json"), settings);
        CopyJsonIfMissing(Path.Combine(LegacyClipboardManagerDir, "settings.json"), settings);
        CopyJsonIfMissing(Path.Combine(LegacyRoamingDir, "custom_file_dialogs.json"),
            Path.Combine(configRoot, "panels", "file-jump", "custom-dialogs.json"));
    }

    internal static void CopyIfMissing(string source, string destination)
    {
        if (!File.Exists(source) || File.Exists(destination)) return;
        var directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.Copy(source, destination, overwrite: false);
    }

    private static void CopyJsonIfMissing(string source, string destination)
    {
        if (!File.Exists(source) || File.Exists(destination)) return;
        string json;
        using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(stream))
            json = reader.ReadToEnd();
        using (JsonDocument.Parse(json)) { }
        AtomicFile.WriteAllText(destination, json, keepBackup: false);
    }

    private static string GetExeDirectory()
    {
        var location = typeof(AppPaths).Assembly.Location;
        var directory = string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
        return string.IsNullOrEmpty(directory)
            ? AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            : directory;
    }

    private static string GetPortableDataHostDirectory()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(processPath)
            && processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(processPath);
            if (!string.IsNullOrEmpty(directory))
                return directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        return GetExeDirectory();
    }
}
