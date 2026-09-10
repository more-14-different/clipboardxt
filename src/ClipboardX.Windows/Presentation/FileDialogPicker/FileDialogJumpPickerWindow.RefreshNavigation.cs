using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void CommitSelection(string path, bool pasteText = false)
    {
        if (IsTargetFolderMode && !pasteText)
        {
            CommitTargetFolderSelection(path);
            return;
        }

        // 导航/打开操作在所有五类文件夹面板中都要求目标目录真实存在：
        // 文件对话框跳转、全局打开，以及导出/复制/移动目标选择。
        // Ctrl+Enter、Alt+V 或 click 的复制/粘贴路径操作仍允许使用当前已失效的路径文字。
        if (!pasteText && !TryNormalizeExistingCommitPath(path, out _))
        {
            ShowUnavailableFolderWarning(path);
            return;
        }

        ClearSearchText();
        // 所有模式统一走 CommitNavigateKeepOpen：
        //   pasteText=true（格式化后的 Ctrl+Enter / Alt+V 或 click）→ 独立面板模式通过 callback 复用主面板完整粘贴，跟随文件对话框模式仅纯净复制到剪贴板
        //   pasteText=false + dlgHwnd==0（全局模式）→ 打开文件夹
        //   pasteText=false + dlgHwnd!=0（文件对话框模式）→ 导航到目标路径
        CommitNavigateKeepOpen(path, pasteText);
    }

    private void CommitTargetFolderSelection(string fallbackPath)
    {
        var selectedPaths = GetSelectedPaths();
        if (selectedPaths.Count == 0)
            selectedPaths = [fallbackPath];

        var validPaths = new List<string>(selectedPaths.Count);
        foreach (var path in selectedPaths)
        {
            if (!TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                ShowUnavailableFolderWarning(path);
                return;
            }
            if (!validPaths.Contains(normalizedPath, StringComparer.OrdinalIgnoreCase))
                validPaths.Add(normalizedPath);
        }
        if (validPaths.Count == 0) return;

        SelectedPath = validPaths[0];
        foreach (var path in validPaths)
            _settings.RecordRecentFolderUse(path);
        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Hide();
        _ = RunTargetFolderCallbackAndCloseAsync(validPaths);
    }

    internal static bool TryNormalizeExistingCommitPath(string? path, out string normalizedPath)
    {
        normalizedPath = NormalizeCommitNavigatePath(path);
        return normalizedPath.Length > 0 && Directory.Exists(normalizedPath);
    }

    private static string NormalizeCommitNavigatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        }
        catch
        {
            return Path.TrimEndingDirectorySeparator(path.Trim());
        }
    }

    private void ShowUnavailableFolderWarning(string? path)
    {
        var displayPath = string.IsNullOrWhiteSpace(path)
            ? UiLanguage.T("（空路径）")
            : path.Trim();
        var message =
            $"{UiLanguage.T("所选文件夹已不存在或无法访问。")}\n\n" +
            $"{displayPath}\n\n" +
            UiLanguage.T("请检查该路径，或从收藏/常用路径中移除这个失效项。");

        var previousSuppressJumpHook = _suppressJumpHook;
        var previousSuppressDismiss = _suppressDismissForSubDialog;
        _suppressJumpHook = true;
        _suppressDismissForSubDialog = true;
        try
        {
            System.Windows.MessageBox.Show(
                this,
                message,
                UiLanguage.T("文件夹不可用"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _suppressDismissForSubDialog = previousSuppressDismiss;
            _suppressJumpHook = previousSuppressJumpHook;
        }
    }

    /// <summary>
    /// 粘性模式下由外部触发：保持窗口打开，直接导航到目标路径并在完成后刷新列表。
    /// </summary>
    public void NavigateKeepOpenToPath(string path)
    {
        if (!_autoForegroundStickyMode) return;
        if (string.IsNullOrWhiteSpace(path)) return;
        SelectedPath = path;
        CommitNavigateKeepOpen(path, allowKeyboardFallback: false);
    }

    private void CommitAndClose(string path)
    {
        SelectedPath = path;
        Close();
    }

    /// <summary>粘性自动模式：只切换文件对话框目录并刷新列表，不关闭窗口。</summary>
    private void CommitNavigateKeepOpen(
        string path,
        bool pasteText = false,
        bool allowKeyboardFallback = true,
        bool recordUse = true)
    {
        var dlgHwnd = _fileDialogOwnerHwnd;
        var normalizedPath = NormalizeCommitNavigatePath(path);
        var intent = s_commitIntentResolver.Resolve(
            _purpose,
            pasteText,
            dlgHwnd,
            path,
            normalizedPath);

        if (intent.Kind != FileJumpCommitKind.NavigateDialog)
            _dialogNavigationCoordinator.Invalidate();

        if (intent.Kind == FileJumpCommitKind.TargetFolderOperation)
        {
            if (string.IsNullOrEmpty(intent.ActionPath) || !Directory.Exists(intent.ActionPath)) return;
            SelectedPath = intent.ActionPath;
            _settings.RecordRecentFolderUse(intent.ActionPath);
            _suppressJumpHook = true;
            Hide();
            _ = RunTargetFolderCallbackAndCloseAsync([intent.ActionPath]);
            return;
        }

        if (intent.Kind == FileJumpCommitKind.TransferText)
        {
            // 纯文本粘贴不要求路径存在；MRU 记录同样不得访问文件系统。
            if (recordUse)
                _settings.RecordRecentFolderUse(intent.ActionPath);
            _suppressJumpHook = true;

            // 1. 隐藏面板，让 UI 立即恢复响应，消除鼠标沙漏卡顿
            Hide();

            if (_standalonePasteCallback != null && _standaloneTargetHwnd != IntPtr.Zero)
            {
                _ = _standalonePasteCallback(intent.ActionPath, _standaloneTargetHwnd);
                Dispatcher.BeginInvoke(new Action(Close), System.Windows.Threading.DispatcherPriority.Background);
                return;
            }

            if (_dialogCopyCallback != null && dlgHwnd != IntPtr.Zero)
            {
                _ = _dialogCopyCallback(intent.ActionPath);
                Dispatcher.BeginInvoke(new Action(Close), System.Windows.Threading.DispatcherPriority.Background);
                return;
            }

            // 2. 将易阻塞的剪贴板写入转移到后台 STA 线程 (Fallback)
            var pasteThread = new System.Threading.Thread(() =>
            {
                for (int i = 0; i < 5; i++)
                {
                    try
                    {
                        System.Windows.Clipboard.SetText(intent.ActionPath);
                        break;
                    }
                    catch { System.Threading.Thread.Sleep(40); }
                }

                Dispatcher.BeginInvoke(new Action(Close), System.Windows.Threading.DispatcherPriority.Background);
            })
            {
                IsBackground = true,
                Name = "FileJumpStandalonePasteThread"
            };
            pasteThread.SetApartmentState(System.Threading.ApartmentState.STA);
            pasteThread.Start();

            return;
        }

        // 全局模式（无文件对话框）：直接在资源管理器中打开文件夹
        if (intent.Kind == FileJumpCommitKind.OpenFolder)
        {
            try
            {
                if (!Directory.Exists(intent.ActionPath)) return;
                Process.Start(new ProcessStartInfo
                {
                    FileName = intent.ActionPath,
                    UseShellExecute = true,
                    Verb = "open"
                });
                _settings.RecordRecentFolderUse(intent.ActionPath);
            }
            catch { /* ignore */ }
            Close();
            return;
        }

        var allowInject = _settings.EnableShellNavigateInject;
        var memBefore = _settings.LastFileDialogFolder?.Trim();
        var request = new FileJumpDialogNavigationRequest(
            dlgHwnd,
            intent.ActionPath,
            allowInject,
            AllowKeyboardFallback: allowKeyboardFallback,
            RememberedFolder: memBefore,
            RecentFolders: _settings.RecentFileDialogFolders.ToList());

        // 导航过程会通过 SendInput 向目标对话框发送键盘事件（Alt+N / Ctrl+A / 路径 / Enter）；
        // 低级键盘钩子仍在运行，会拦截 Enter 并再次 CommitSelection → 死循环。
        // 在导航+采集完成前抑制钩子，让按键直接传递到目标对话框。
        var started = _dialogNavigationCoordinator.TryStart(
            request,
            normalizedPath,
            suppressDuplicate: _autoForegroundStickyMode && !string.IsNullOrEmpty(normalizedPath),
            nowTick: Environment.TickCount64,
            apply: result =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(result.FolderForSettings))
                        _settings.RecordRecentFolderUse(result.FolderForSettings);
                }
                catch { /* ignore */ }

                if (result.Candidates != null)
                    ApplyNavigateKeepOpenListRefresh(intent.ActionPath, result.Candidates);
            },
            complete: () => _suppressJumpHook = false);

        if (started)
            _suppressJumpHook = true;
    }

    private async Task RunTargetFolderCallbackAndCloseAsync(IReadOnlyList<string> paths)
    {
        try
        {
            if (_targetFolderCallback != null)
                await _targetFolderCallback(paths);
        }
        catch (Exception ex)
        {
            ClipboardDiagnosticsLog.Write($"target folder operation failed destinations={paths.Count}: {ex}");
        }
        finally
        {
            if (Dispatcher.CheckAccess()) Close();
            else _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }

}

