using System.Text;
using System.IO;
using System.Windows;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class PopupWindow
{
    internal void BeginExplorerTransfer(
        ShellFileTransferOperation operation,
        IReadOnlyList<string>? capturedSources = null,
        IntPtr sourceWindow = default,
        bool allowExplorerQuickFindSource = false,
        FileDialogJumpPickerWindow? sourceFileJumpPicker = null,
        Action<bool>? sourceOverlayChanged = null,
        Action<ShellFileTransferResult>? transferCompleted = null)
    {
        if (HasBlockingSearchPanel(allowExplorerQuickFindSource)) return;
        if (HasTargetFolderPickerConflict(sourceFileJumpPicker))
        {
            RejectTargetFolderPickerRequest(sourceOverlayChanged, sourceFileJumpPicker);
            return;
        }
        sourceOverlayChanged?.Invoke(true);
        BeginPendingFileJumpInput();
        ArmExplorerTransferIntent();
        sourceWindow = sourceWindow == IntPtr.Zero ? Win32.GetForegroundWindow() : sourceWindow;
        if (capturedSources == null
            && ProcessElevation.IsCurrentProcessElevated()
            && FileTransferCommand.TryCaptureThroughUnelevatedExplorer(operation, sourceWindow))
        {
            sourceOverlayChanged?.Invoke(false);
            return;
        }

        var sources = capturedSources == null
            ? ExplorerSelectionCollector.Collect(sourceWindow)
            : ShellFileTransferService.NormalizeSources(capturedSources);
        ClipboardDiagnosticsLog.Write(
            $"explorer transfer begin operation={operation} brokered={capturedSources != null} sources={sources.Count}");
        if (sources.Count == 0)
        {
            sourceOverlayChanged?.Invoke(false);
            Volatile.Write(ref _explorerTransferIntentUntilTick, 0);
            CancelPendingFileJumpInput();
            LocalizedMessageBox.Show(
                "请先在 Windows 资源管理器或 Everything 中选择要处理的文件或文件夹。",
                "ClipboardX",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var purpose = operation == ShellFileTransferOperation.Move
            ? TargetFolderPickerPurpose.Move
            : TargetFolderPickerPurpose.Copy;
        OpenTargetFolderPicker(purpose, sources, async destinations =>
        {
            var result = await ShellFileTransferService.ExecuteToDestinationsAsync(
                sources,
                destinations,
                operation,
                _hwnd);
            await Dispatcher.InvokeAsync(() =>
            {
                ExplorerTransferRefreshService.RefreshAfterTransfer(
                    sourceWindow,
                    sources,
                    destinations);
                try
                {
                    transferCompleted?.Invoke(result);
                }
                catch (Exception ex)
                {
                    ClipboardDiagnosticsLog.Write($"transfer metadata update failed: {ex}");
                }
                ShowTransferResultIfNeeded(result, purpose);
            });
        }, sourceWindow, allowExplorerQuickFindSource, sourceFileJumpPicker, sourceOverlayChanged);
    }

    internal void BeginExplorerQuickFindTransfer(
        ShellFileTransferOperation operation,
        IReadOnlyList<string> paths,
        Action<ShellFileTransferResult> transferCompleted) =>
        BeginExplorerTransfer(
            operation,
            paths,
            allowExplorerQuickFindSource: true,
            sourceOverlayChanged: _setExplorerQuickFindTargetFolderOverlay,
            transferCompleted: transferCompleted);

    private void BeginExportSelectedToFolder(ClipboardEntry? contextEntry = null)
    {
        var entries = GetOrderedEntriesForFileExport(contextEntry);
        var plan = ClipboardFileExportPlanner.Build(entries);
        if (plan.Count == 0) return;

        CloseContextMenuPopup();
        HidePopup();
        var sourceHints = plan
            .Where(item => item.Kind == ClipboardFileExportPlanner.ItemKind.ExistingPath)
            .Select(item => item.ExistingPath!)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToList();
        OpenTargetFolderPicker(
            TargetFolderPickerPurpose.Export,
            sourceHints,
            destinations => ExportPlanToFoldersAsync(plan, destinations),
            _targetWindow);
    }

    private async Task ExportPlanToFoldersAsync(
        IReadOnlyList<ClipboardFileExportPlanner.Item> plan,
        IReadOnlyList<string> destinations)
    {
        foreach (var destination in destinations)
            await ExportPlanToFolderAsync(plan, destination);
    }

    private async Task ExportPlanToFolderAsync(
        IReadOnlyList<ClipboardFileExportPlanner.Item> plan,
        string destination)
    {
        var existingPaths = plan
            .Where(item => item.Kind == ClipboardFileExportPlanner.ItemKind.ExistingPath)
            .Select(item => item.ExistingPath!)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToList();
        var validExistingPaths = ShellFileTransferService.NormalizeSources(existingPaths);
        var missingPathCount = existingPaths.Count - validExistingPaths.Count;

        ShellFileTransferResult transfer = validExistingPaths.Count == 0
            ? new ShellFileTransferResult(true, false, 0, 0)
            : await ShellFileTransferService.ExecuteAsync(
                validExistingPaths,
                destination,
                ShellFileTransferOperation.Copy,
                _hwnd);

        if (!transfer.Succeeded)
        {
            await Dispatcher.InvokeAsync(() => ShowTransferResultIfNeeded(
                transfer,
                TargetFolderPickerPurpose.Export));
            return;
        }

        var generated = 0;
        var generatedFailures = 0;
        var timestamp = DateTime.Now;
        var batchToken = Guid.NewGuid().ToString("N")[..8];
        foreach (var item in plan.Where(item => item.Kind != ClipboardFileExportPlanner.ItemKind.ExistingPath))
        {
            generated++;
            var fileName = ClipboardFileExportPlanner.BuildTempFileName(timestamp, batchToken, generated, item.Kind);
            var path = MakeUniqueDestinationPath(destination, fileName);
            try
            {
                switch (item.Kind)
                {
                    case ClipboardFileExportPlanner.ItemKind.Text:
                    case ClipboardFileExportPlanner.ItemKind.Json:
                        await File.WriteAllTextAsync(path, item.Text ?? "", new UTF8Encoding(false));
                        break;
                    case ClipboardFileExportPlanner.ItemKind.Png:
                        await File.WriteAllBytesAsync(
                            path,
                            ClipboardImageCodec.NormalizePngBytes(item.ImageData ?? []));
                        break;
                }
            }
            catch (Exception ex)
            {
                generatedFailures++;
                ClipboardDiagnosticsLog.Write($"export to folder failed file=\"{path}\": {ex}");
            }
        }

        await Dispatcher.InvokeAsync(() =>
        {
            if (missingPathCount > 0 || generatedFailures > 0)
            {
                LocalizedMessageBox.Show(
                    $"导出未完全完成。{(missingPathCount > 0 ? $" {missingPathCount} 个源路径已不存在。" : "")}{(generatedFailures > 0 ? $" {generatedFailures} 个生成文件写入失败。" : "")}",
                    "ClipboardX",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        });
    }

    private void OpenTargetFolderPicker(
        TargetFolderPickerPurpose purpose,
        IReadOnlyList<string> sourceHints,
        Func<IReadOnlyList<string>, Task> onSelected,
        IntPtr interactionTargetWindow = default,
        bool allowExplorerQuickFindSource = false,
        FileDialogJumpPickerWindow? sourceFileJumpPicker = null,
        Action<bool>? sourceOverlayChanged = null)
    {
        if (_appSettings == null)
        {
            sourceOverlayChanged?.Invoke(false);
            CancelPendingFileJumpInput();
            return;
        }
        var requestStartedTick = Environment.TickCount64;
        var presentationTrace = new PanelPresentationTrace(
            "filejump",
            $"target_{purpose.ToString().ToLowerInvariant()}",
            requestStartedTick);
        if (HasBlockingSearchPanel(allowExplorerQuickFindSource))
        {
            sourceOverlayChanged?.Invoke(false);
            Volatile.Write(ref _explorerTransferIntentUntilTick, 0);
            CancelPendingFileJumpInput();
            return;
        }
        if (HasTargetFolderPickerConflict(sourceFileJumpPicker))
        {
            RejectTargetFolderPickerRequest(sourceOverlayChanged, sourceFileJumpPicker);
            return;
        }

        var candidates = new List<FileJumpCandidate>();
        void Add(string label, string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            try
            {
                var full = Path.GetFullPath(raw.Trim());
                // Candidate history may contain sleeping network or removable
                // paths. Do not synchronously probe every entry before the first
                // frame; commit already validates the selected destination.
                if (!candidates.Any(candidate => string.Equals(candidate.Path, full, StringComparison.OrdinalIgnoreCase)))
                    candidates.Add(new FileJumpCandidate(label, full));
            }
            catch { }
        }

        foreach (var source in sourceHints)
            Add(UiLanguage.T("来源目录"), Path.GetDirectoryName(source));
        foreach (var favorite in _appSettings.FolderFavorites)
            Add(UiLanguage.T("收藏"), favorite.Path);
        foreach (var recent in _appSettings.RecentFileDialogFolders)
            Add(UiLanguage.T("常用"), recent);
        Add(UiLanguage.T("上次目录"), _appSettings.LastFileDialogFolder);

        if (interactionTargetWindow == IntPtr.Zero || !Win32.IsWindow(interactionTargetWindow))
            interactionTargetWindow = Win32.GetForegroundWindow();

        Win32.GetCursorPos(out var cursor);
        FileDialogJumpPickerWindow? picker = null;
        try
        {
            picker = CreateFileJumpPicker(
                candidates,
                0,
                cursor.X,
                cursor.Y,
                _appSettings,
                IntPtr.Zero,
                standaloneTargetHwnd: interactionTargetWindow,
                purpose: purpose,
                targetFolderCallback: onSelected,
                presentationTrace: presentationTrace);
            _activeTargetFolderPicker = picker;
            Volatile.Write(ref _explorerTransferIntentUntilTick, 0);
            ClipboardDiagnosticsLog.Write(
                $"target folder picker show purpose={purpose} candidates={candidates.Count} sources={sourceHints.Count}");
            picker.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activeTargetFolderPicker, picker))
                    _activeTargetFolderPicker = null;
                sourceOverlayChanged?.Invoke(false);
                HandleFileJumpSearchPasteTargetClosed(picker);
            };
            picker.Show();
            picker.MarkPresentationStage("show_returned");
            if (ReferenceEquals(_activeTargetFolderPicker, picker))
                CompletePendingFileJumpInput(picker);
            else
                CancelPendingFileJumpInput();
        }
        catch (Exception ex)
        {
            sourceOverlayChanged?.Invoke(false);
            if (picker != null && ReferenceEquals(_activeTargetFolderPicker, picker))
                _activeTargetFolderPicker = null;
            Volatile.Write(ref _explorerTransferIntentUntilTick, 0);
            CancelPendingFileJumpInput();
            ClipboardDiagnosticsLog.Write($"target folder picker show failed: {ex}");
        }
    }

    private bool HasBlockingSearchPanel(bool allowExplorerQuickFindSource) =>
        _isPopupOpening
        || _isPopupVisible
        || (!allowExplorerQuickFindSource && _hasVisibleExplorerQuickFind?.Invoke() == true);

    private bool HasTargetFolderPickerConflict(FileDialogJumpPickerWindow? sourceFileJumpPicker) =>
        _activeTargetFolderPicker != null
        || (_activeFileJumpPicker != null
            && !ReferenceEquals(_activeFileJumpPicker, sourceFileJumpPicker))
        || _fileJumpPickerOpen.IsOpening;

    private void RejectTargetFolderPickerRequest(
        Action<bool>? sourceOverlayChanged,
        FileDialogJumpPickerWindow? sourceFileJumpPicker)
    {
        sourceOverlayChanged?.Invoke(false);
        ClipboardDiagnosticsLog.Write(
            $"target folder picker suppressed before selection capture " +
            $"targetActive={_activeTargetFolderPicker != null} " +
            $"fileJumpConflict={_activeFileJumpPicker != null && !ReferenceEquals(_activeFileJumpPicker, sourceFileJumpPicker)} " +
            $"opening={_fileJumpPickerOpen.IsOpening}");
        Volatile.Write(ref _explorerTransferIntentUntilTick, 0);
        CancelPendingFileJumpInput();
    }

    internal void ArmExplorerTransferIntent(int milliseconds = 2500)
    {
        var until = Environment.TickCount64 + Math.Max(250, milliseconds);
        Volatile.Write(ref _explorerTransferIntentUntilTick, until);
    }

    private static string MakeUniqueDestinationPath(string directory, string fileName)
    {
        var candidate = Path.Combine(directory, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var index = 2; index < 10_000; index++)
        {
            candidate = Path.Combine(directory, $"{stem} ({index}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(directory, $"{stem}-{Guid.NewGuid():N}{extension}");
    }

    private static void ShowTransferResultIfNeeded(
        ShellFileTransferResult result,
        TargetFolderPickerPurpose purpose)
    {
        if (result.Succeeded) return;
        var message = result.Aborted
            ? $"{purpose.ActionLabel()}操作已取消。"
            : $"{purpose.ActionLabel()}操作未完成（错误 {result.ErrorCode}）。";
        LocalizedMessageBox.Show(message, "ClipboardX", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
