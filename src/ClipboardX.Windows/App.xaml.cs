using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;
using Application = System.Windows.Application;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class App : Application
{
    private static SingleInstanceMutex? _mutex;
    private WinForms.NotifyIcon? _trayIcon;
    private long _lastShellForegroundOcclusionBalloonTick;
    private PopupWindow? _popup;
#if CLIPX_CLIPBOARD
    private BatchModeCycleHotkeyHost? _batchModeHotkeyHost;
#endif
#if CLIPX_FILEJUMP
    private ExplorerQuickFindController? _explorerQuickFind;
#endif
    private AppSettings _settings = new();
    private static bool _probingAssemblyResolveRegistered;

    /// <summary>
    /// 部分宿主下 <see cref="AppContext.BaseDirectory"/> 与主程序集所在目录不一致，会导致无法找到 NPinyin 等旁路 dll；
    /// 从 <see cref="Assembly.Location"/> 目录补解析（单文件时 Location 为空，回退 BaseDirectory）。
    /// </summary>
    private static void RegisterProbingAssemblyResolve()
    {
        if (_probingAssemblyResolveRegistered) return;
        _probingAssemblyResolveRegistered = true;

        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            try
            {
                var an = new AssemblyName(args.Name);
                if (string.IsNullOrEmpty(an.Name)) return null;

                var dir = GetDependencyProbeDirectory();
                if (string.IsNullOrEmpty(dir)) return null;

                var dll = Path.Combine(dir, an.Name + ".dll");
                if (File.Exists(dll))
                    return AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);

                if (!string.IsNullOrEmpty(an.CultureName))
                {
                    var sat = Path.Combine(dir, an.CultureName, an.Name + ".dll");
                    if (File.Exists(sat))
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(sat);
                }
            }
            catch
            {
                /* 由 CLR 继续尝试默认探测 */
            }
            return null;
        };
    }

    private static string? GetDependencyProbeDirectory()
    {
        try
        {
            var loc = typeof(App).Assembly.Location;
            if (!string.IsNullOrEmpty(loc))
            {
                var d = Path.GetDirectoryName(loc);
                if (!string.IsNullOrEmpty(d)) return d;
            }
        }
        catch
        {
            /* ignore */
        }

        var b = AppContext.BaseDirectory;
        if (string.IsNullOrEmpty(b)) return null;
        return b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        RegisterProbingAssemblyResolve();
        base.OnStartup(e);

        try
        {
            AppPaths.Initialize(PerUserInstall.IsRunningFromInstallLocation());
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                "ClipboardX 无法打开配置或数据目录。为防止用空配置覆盖现有数据，程序不会继续启动。\n\n" + ex.Message,
                "ClipboardX 存储位置不可用",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(2);
            return;
        }

        if (AltVClipboardProvider.TryHandleCommandLine(e.Args, out var providerExitCode))
        {
            Shutdown(providerExitCode);
            return;
        }

        // WinForms 托盘/上下文菜单在 WPF 宿主中更稳妥
        WinForms.Application.EnableVisualStyles();
        WinForms.Application.SetCompatibleTextRenderingDefault(false);

        if (PerUserInstall.TryProcessUninstallArgs(e.Args))
        {
            Shutdown();
            return;
        }

        if (TryPrepareFileTransferCommand(e.Args))
            return;

        var addFolderFavoriteRequested = FolderFavoriteCommand.IsRequested(e.Args);
        var recordFolderUseRequested = FolderUseCommand.IsRequested(e.Args);
        var tagClipboardItemRequested = ClipboardItemTagCommand.IsRequested(e.Args);
        if (tagClipboardItemRequested)
        {
            if (!ClipboardItemTagCommand.TryParse(e.Args, out var request))
            {
                ShutdownFolderFavoriteCommand(2);
                return;
            }

            if (ClipboardItemTagCommand.TrySendToRunningInstance(request))
            {
                ShutdownFolderFavoriteCommand(0);
                return;
            }

            using var commandMutex = new Mutex(true, AppPaths.MutexName, out var isNewForCommand);
            if (!isNewForCommand)
            {
                var sent = ClipboardItemTagCommand.TrySendToRunningInstance(request, timeoutMilliseconds: 1800);
                ShutdownFolderFavoriteCommand(sent ? 0 : 3);
                return;
            }
            commandMutex.ReleaseMutex();
            ShutdownFolderFavoriteCommand(3);
            return;
        }

        FolderUseCommand.Request? requestedFolderUse = null;
        if (recordFolderUseRequested)
        {
            if (!FolderUseCommand.TryParse(e.Args, out requestedFolderUse))
            {
                ShutdownFolderFavoriteCommand(2);
                return;
            }

            if (FolderUseCommand.TrySendToRunningInstance(requestedFolderUse))
            {
                ShutdownFolderFavoriteCommand(0);
                return;
            }

            using var commandMutex = new Mutex(true, AppPaths.MutexName, out var isNewForCommand);
            if (!isNewForCommand)
            {
                var sent = FolderUseCommand.TrySendToRunningInstance(
                    requestedFolderUse, timeoutMilliseconds: 1800);
                ShutdownFolderFavoriteCommand(sent ? 0 : 3);
                return;
            }

            bool recorded;
            try
            {
                _settings = AppSettings.Load();
                recorded = FolderUseCommand.TryRecord(_settings, requestedFolderUse, out _);
            }
            catch (Exception ex)
            {
                ShowSettingsLoadFailure(ex);
                recorded = false;
            }
            finally
            {
                commandMutex.ReleaseMutex();
            }
            ShutdownFolderFavoriteCommand(recorded ? 0 : 2);
            return;
        }

        string? requestedFavoritePath = null;
        if (addFolderFavoriteRequested)
        {
            if (!FolderFavoriteCommand.TryParse(e.Args, out requestedFavoritePath))
            {
                ShutdownFolderFavoriteCommand(2);
                return;
            }

            if (FolderFavoriteCommand.TrySendToRunningInstance(requestedFavoritePath))
            {
                ShutdownFolderFavoriteCommand(0);
                return;
            }

            using var commandMutex = new Mutex(true, AppPaths.MutexName, out var isNewForCommand);
            if (!isNewForCommand)
            {
                var sent = FolderFavoriteCommand.TrySendToRunningInstance(
                    requestedFavoritePath, timeoutMilliseconds: 1800);
                ShutdownFolderFavoriteCommand(sent ? 0 : 3);
                return;
            }

            bool added;
            try
            {
                _settings = AppSettings.Load();
                added = FolderFavoriteCommand.TryAdd(_settings, requestedFavoritePath, out _);
            }
            catch (Exception ex)
            {
                ShowSettingsLoadFailure(ex);
                added = false;
            }
            finally
            {
                commandMutex.ReleaseMutex();
            }
            ShutdownFolderFavoriteCommand(added ? 0 : 2);
            return;
        }

        try
        {
            _settings = AppSettings.Load();
        }
        catch (Exception ex)
        {
            ShowSettingsLoadFailure(ex);
            Shutdown(2);
            return;
        }
        UiLanguage.Initialize(_settings.UiLanguage);

        if (ProcessElevation.ShouldRequestElevation(
                _settings.RunAsAdministrator,
                ProcessElevation.IsCurrentProcessElevated(),
                addFolderFavoriteRequested || recordFolderUseRequested))
        {
            if (ProcessElevation.TryStartElevatedCopyAndExit(e.Args))
            {
                Shutdown(0);
                return;
            }
        }

        _mutex = SingleInstanceMutex.Acquire(AppPaths.MutexName);
        if (!_mutex.OwnsMutex)
        {
            if (_startupFileTransferRequest is { } transferRequest
                && FileTransferCommand.TrySendToRunningInstance(transferRequest, 1800))
            {
                Shutdown(0);
                return;
            }
#if DEBUG
            try { Console.WriteLine("ClipboardX 已在运行中（互斥锁），本进程将退出。请查看托盘或结束旧进程。"); } catch { }
#endif
            LocalizedMessageBox.Show("ClipboardX 已在运行中", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        StartFolderFavoriteCommandServer();

        ThemeManager.Apply(_settings.Theme);
        // 启动时如果启用了替换 Win+V，先禁用系统剪贴板历史
        if (_settings.ReplaceSystemWinV)
            SystemClipboardHelper.SetSystemClipboardHistoryEnabled(false);
        PerUserInstall.EnsureUninstallRegistrationIfNeeded();
        ExplorerTransferContextMenuRegistration.EnsureForCurrentExecutable();
        StartupRegistration.Apply(_settings.RunAtStartup, _settings.RunAsAdministrator);

        _popup = new PopupWindow();
        _popup.Initialize(_settings);
#if CLIPX_FILEJUMP
        _ = Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            () =>
            {
                FileDialogJumpPickerWindow.WarmUpFirstPresentation(_settings);
                _popup?.ScheduleFileJumpPickerShellWarmUp();
            });
#endif
        StartFolderUseCommandServer();
        StartClipboardItemTagCommandServer();
        StartFileTransferCommandServer();
        _popup.SettingsRequested += OpenSettings;
        _popup.ExplorerQuickFavoriteRequested += AddExplorerQuickFavorites;
        _popup.BatchPasteModeChanged += (_, _) =>
            Dispatcher.Invoke(RefreshTrayIcon);

#if CLIPX_CLIPBOARD
        EnsureBatchModeHotkeyHost();
        if (!_batchModeHotkeyHost!.TryRegister(_settings.BatchModeCycleHotkeyModifiers, _settings.BatchModeCycleHotkeyKey))
        {
            LocalizedMessageBox.Show(
                $"批量模式切换快捷键 {_settings.BatchModeCycleHotkeyDisplayName} 注册失败，可能与其他软件冲突",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
#endif

        SetupTrayIcon(e.Args);
        _popup.ShellForegroundMayOccludePopup += OnPopupShellForegroundMayOcclude;
#if CLIPX_FILEJUMP
        SyncExplorerQuickFindHook();
#endif
        StartClipboardXExternalTextSinkServer();
        _ = CheckForUpdatesOnStartupAsync();
        DispatchStartupFileTransferRequest();
    }

    private void OnPopupShellForegroundMayOcclude()
    {
        if (_trayIcon == null) return;
        var now = Environment.TickCount64;
        if (now - _lastShellForegroundOcclusionBalloonTick < 120_000)
            return;
        _lastShellForegroundOcclusionBalloonTick = now;

        _trayIcon.ShowBalloonTip(
            10000,
            "ClipboardX",
            UiLanguage.T("开始菜单或搜索打开时，剪贴板窗口可能被系统界面挡住，属系统限制。请先按 Esc 关闭开始菜单或搜索，再按热键呼出。"),
            WinForms.ToolTipIcon.Info);
    }

    private static void ShowAboutDialog()
    {
        var body =
            $"版本：{AppInfo.DisplayVersion}\n" +
            $"GitHub：{AppInfo.GitHubUrl}\n\n" +
            "作者：mact\n" +
            "邮箱：chaoji000010@163.com";
        LocalizedMessageBox.Show(
            body,
            "关于 ClipboardX",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private static void ShowSettingsLoadFailure(Exception ex)
    {
        LocalizedMessageBox.Show(
            "ClipboardX 无法安全读取配置文件，因此不会使用空白默认值继续运行。\n\n" + ex.Message,
            "ClipboardX 配置读取失败",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    /// <summary>与托盘相同图稿，用于 WPF 窗口标题栏。</summary>
    public static ImageSource GetWindowIconSource()
    {
        using var icon = TrayIconSvg.CreateIcon(32);
        return Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            System.Windows.Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_folderFavoriteCommandOnly)
        {
            base.OnExit(e);
            return;
        }

        _folderFavoriteCommandServer?.Dispose();
        _folderFavoriteCommandServer = null;
        _folderUseCommandServer?.Dispose();
        _folderUseCommandServer = null;
        _clipboardItemTagCommandServer?.Dispose();
        _clipboardItemTagCommandServer = null;
        _fileTransferCaptureGateServer?.Dispose();
        _fileTransferCaptureGateServer = null;
        _fileTransferCommandServer?.Dispose();
        _fileTransferCommandServer = null;
        _clipboardXExternalTextSinkServer?.Dispose();
        _clipboardXExternalTextSinkServer = null;
        AppSettings.FlushPendingSave();

        if (_settings.ClearHistoryOnExit)
            _popup?.ClearHistory();

        if (_settings.ReplaceSystemWinV)
            SystemClipboardHelper.SetSystemClipboardHistoryEnabled(true);

#if CLIPX_CLIPBOARD
        _batchModeHotkeyHost?.DisposeHost();
        _batchModeHotkeyHost = null;
#endif
        _popup?.Cleanup();
#if CLIPX_FILEJUMP
        _explorerQuickFind?.Dispose();
        _explorerQuickFind = null;
#endif
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        ShellNavigateLog.FlushPending();
        _mutex?.Dispose();
        _mutex = null;
        base.OnExit(e);
    }
}
