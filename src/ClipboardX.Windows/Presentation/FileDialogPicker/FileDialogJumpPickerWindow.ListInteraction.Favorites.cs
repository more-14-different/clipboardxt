using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ClipboardManager.Models;
using ClipboardManager.Services;
using Media = System.Windows.Media;
using Orientation = System.Windows.Controls.Orientation;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow
{
    private void SyncJumpActionPanel()
    {
        var row = GetFocusedRow();
        var canQuickFind = !IsTargetFolderMode
            && ItemsList.SelectedItems.Count == 1
            && row != null
            && Directory.Exists(row.Path);

        var commitText = UiLanguage.T(
            IsTargetFolderMode
                ? _purpose.ActionLabel()
                : _isStandaloneMode
                ? "打开文件夹"
                : _autoForegroundStickyMode
                    ? "切换目录"
                    : "跳转到目录");

        var transferText = UiLanguage.T(_isStandaloneMode ? "粘贴路径" : "复制路径");
        var hasTransferSelection = GetSelectedPaths().Count > 0;

        var selectedFolders = GetSelectedFolderPaths();
        var hasFolderSelection = selectedFolders.Count > 0;
        var isBatchFolder = selectedFolders.Count > 1;

        var helixLabel = isBatchFolder
            ? $"{UiLanguage.T("用 Helix 打开 (批量)")} ({selectedFolders.Count})"
            : UiLanguage.T("用 Helix 打开");
        var zedLabel = isBatchFolder
            ? $"{UiLanguage.T("用 Zed 打开 (批量)")} ({selectedFolders.Count})"
            : UiLanguage.T("用 Zed 打开");
        var helixIcon = isBatchFolder ? CommandIconKind.Batch : CommandIconKind.Text;
        var zedIcon = isBatchFolder ? CommandIconKind.Batch : CommandIconKind.Edit;

        var codexLabel = isBatchFolder
            ? $"{UiLanguage.T("codex resume (批量)")} ({selectedFolders.Count})"
            : "codex resume";
        var agyLabel = isBatchFolder
            ? $"{UiLanguage.T("agy --dangerously-skip-permissions (批量)")} ({selectedFolders.Count})"
            : "agy --dangerously-skip-permissions";
        var terminalIcon = isBatchFolder ? CommandIconKind.Batch : CommandIconKind.Terminal;

        JumpActionMenuView.SetItems([
            // Group 0: 核心动作 / 路径流转
            new("commit", commitText, "Enter", CommandIconKind.Folder, group: 0,
                () => CtxCommitSelection_Click(this, new RoutedEventArgs()),
                isEnabled: row != null),
            new("transfer", transferText, "Ctrl+Enter", CommandIconKind.Paste, group: 0,
                () => CtxTransferPath_Click(this, new RoutedEventArgs()),
                isVisible: !IsTargetFolderMode,
                isEnabled: row != null),
            new("open_helix", helixLabel, "Alt+H", helixIcon, group: 0,
                ExecuteOpenHelix,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection),
            new("open_zed", zedLabel, "Alt+Z", zedIcon, group: 0,
                ExecuteOpenZed,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection),
            new("codex_resume", codexLabel, null, terminalIcon, group: 0,
                ExecuteOpenCodexResume,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection),
            new("agy_skip_permissions", agyLabel, null, terminalIcon, group: 0,
                ExecuteOpenAgy,
                isVisible: !IsTargetFolderMode && hasFolderSelection,
                isEnabled: hasFolderSelection),

            // Group 1: 外部流转 / 筛选
            new("copy_to", "ClipboardX 复制到…", _settings.ExplorerCopyToHotkeyDisplayName, null, group: 1,
                () => CtxCopyTo_Click(this, new RoutedEventArgs()),
                isVisible: CanRequestFileTransfer,
                isEnabled: hasTransferSelection),
            new("move_to", "ClipboardX 移动到…", _settings.ExplorerMoveToHotkeyDisplayName, null, group: 1,
                () => CtxMoveTo_Click(this, new RoutedEventArgs()),
                isVisible: CanRequestFileTransfer,
                isEnabled: hasTransferSelection),
            new("quick_find", "在此文件夹中筛选…", _settings.ExplorerQuickFindHotkeyDisplayName, CommandIconKind.Search, group: 1,
                () => CtxExplorerQuickFind_Click(this, new RoutedEventArgs()),
                isVisible: !IsTargetFolderMode,
                isEnabled: canQuickFind),

            // Group 2: 收藏与短语
            new("add_favorite", "加入收藏", _settings.FileJumpFavoriteHotkeyDisplayName, CommandIconKind.Favorite, group: 2,
                () => CtxAddFavorite_Click(this, new RoutedEventArgs()),
                isVisible: row is { IsFavorite: false }),
            new("remove_favorite", "移除收藏", _settings.FileJumpFavoriteHotkeyDisplayName, CommandIconKind.Favorite, group: 2,
                () => CtxRemoveFavorite_Click(this, new RoutedEventArgs()),
                isVisible: row is { IsFavorite: true }),
            new("edit_phrase", "修改关键词…", _settings.FileJumpEditPhraseHotkeyDisplayName, CommandIconKind.Edit, group: 2,
                () => CtxEditPhrase_Click(this, new RoutedEventArgs()),
                isVisible: row is { IsFavorite: true }),

            // Group 3: 常用记录
            new("remove_recent", "移除常用路径", _settings.FileJumpRemoveRecentHotkeyDisplayName, CommandIconKind.Delete, group: 3,
                () => CtxRemoveRecentFolder_Click(this, new RoutedEventArgs()),
                isVisible: row is { IsRecentFolder: true })
        ]);
    }

    private void CtxCommitSelection_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingSearchRefresh();
        if (GetFocusedRow() is { } row)
            CommitSelection(row.Path);
    }

    private void CtxTransferPath_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingSearchRefresh();
        if (GetFocusedRow() is { } row)
            CommitSelection(row.Path, pasteText: true);
    }

    private void ExecuteOpenHelix()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersWithExternalEditor(paths, isHelix: true);
    }

    private void ExecuteOpenZed()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersWithExternalEditor(paths, isHelix: false);
    }

    private void OpenFoldersWithExternalEditor(IReadOnlyList<string> paths, bool isHelix)
    {
        var validPaths = new List<string>();
        foreach (var path in paths)
        {
            if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                _settings.RecordRecentFolderUse(normalizedPath);
                validPaths.Add(normalizedPath);
            }
        }

        if (validPaths.Count == 0)
        {
            if (paths.Count > 0)
                ShowUnavailableFolderWarning(paths[0]);
            return;
        }

        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Close();

        _ = Task.Run(() =>
        {
            if (isHelix)
                ExternalEditorLauncher.OpenWithHelix(validPaths);
            else
                ExternalEditorLauncher.OpenWithZed(validPaths);
        });
    }

    private void OpenFolderWithExternalEditor(string path, bool isHelix) =>
        OpenFoldersWithExternalEditor([path], isHelix);

    internal IReadOnlyList<string> GetSelectedFolderPaths()
    {
        var selectedPaths = GetSelectedPaths();
        if (selectedPaths.Count == 0 && GetFocusedRow() is { } focused)
            selectedPaths = [focused.Path];

        return selectedPaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void ExecuteOpenCodexResume()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(paths, "codex resume");
    }

    private void ExecuteOpenAgy()
    {
        if (IsTargetFolderMode) return;
        FlushPendingSearchRefresh();
        var paths = GetSelectedFolderPaths();
        if (paths.Count == 0) return;
        OpenFoldersInTerminal(paths, "agy --dangerously-skip-permissions");
    }

    private void OpenFoldersInTerminal(IReadOnlyList<string> paths, string command)
    {
        var validPaths = new List<string>();
        foreach (var path in paths)
        {
            if (TryNormalizeExistingCommitPath(path, out var normalizedPath))
            {
                _settings.RecordRecentFolderUse(normalizedPath);
                validPaths.Add(normalizedPath);
            }
        }

        if (validPaths.Count == 0)
        {
            if (paths.Count > 0)
                ShowUnavailableFolderWarning(paths[0]);
            return;
        }

        _dialogNavigationCoordinator.Invalidate();
        _suppressJumpHook = true;
        Close();

        _ = Task.Run(() => ExternalEditorLauncher.OpenTerminalBatch(validPaths, command));
    }

    private void CtxCopyTo_Click(object sender, RoutedEventArgs e) =>
        RequestFileTransfer(ShellFileTransferOperation.Copy);

    private void CtxMoveTo_Click(object sender, RoutedEventArgs e) =>
        RequestFileTransfer(ShellFileTransferOperation.Move);

    private void CtxExplorerQuickFind_Click(object sender, RoutedEventArgs e) =>
        RequestExplorerQuickFind();

    private void CtxAddFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (GetFocusedRow() is not { } row || row.IsFavorite) return;
        var def = GuessPhraseFromPath(row.Path);
        var phrase = PromptSimpleText("收藏关键词（用于 everything 筛选）", def);
        if (phrase == null) return;
        phrase = phrase.Trim();
        if (string.IsNullOrEmpty(phrase)) phrase = def;

        _settings.FolderFavorites.RemoveAll(f =>
            string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        _settings.FolderFavorites.Add(new FolderFavoriteEntry { Phrase = phrase, Path = row.Path });
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r => string.Equals(r.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxRemoveFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (GetFocusedRow() is not { } row || !row.IsFavorite) return;
        _settings.FolderFavorites.RemoveAll(f =>
            string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        SyncJumpPreviewWithSelection();
    }

    private void ToggleFavoriteForCurrentSelection()
    {
        var rows = ItemsList.SelectedItems.Cast<FileJumpPickerRow>()
            .Where(r => _displayRows.Contains(r))
            .ToList();
        if (rows.Count == 0 && ItemsList.SelectedItem is FileJumpPickerRow selected)
            rows.Add(selected);
        ToggleFavoriteForRows(rows);
    }

    private void ToggleFavoriteForRows(IReadOnlyList<FileJumpPickerRow> rows)
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Path)) continue;
            if (!seen.Add(row.Path)) continue;
            paths.Add(row.Path);
        }
        if (paths.Count == 0) return;

        var shouldFavorite = paths.Any(path => !_settings.FolderFavorites.Any(f =>
            string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)));

        if (shouldFavorite)
        {
            foreach (var path in paths)
            {
                if (_settings.FolderFavorites.Any(f =>
                    string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _settings.FolderFavorites.Add(new FolderFavoriteEntry
                {
                    Phrase = GuessPhraseFromPath(path),
                    Path = path
                });
            }
        }
        else
        {
            _settings.FolderFavorites.RemoveAll(f => paths.Any(path =>
                string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)));
        }

        var keepPath = paths[0];
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r =>
            string.Equals(r.Path, keepPath, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxEditPhrase_Click(object sender, RoutedEventArgs e)
        => EditPhraseForCurrentSelection();

    private void EditPhraseForCurrentSelection()
    {
        if (GetFocusedRow() is not { } row || !row.IsFavorite) return;
        var phrase = PromptSimpleText("修改关键词", row.Phrase);
        if (phrase == null) return;
        phrase = phrase.Trim();
        var fav = _settings.FolderFavorites.FirstOrDefault(f =>
            string.Equals(f.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        if (fav == null) return;
        fav.Phrase = phrase;
        _settings.Save();
        BuildMasterList();
        RefreshFilter();
        var i = _displayRows.ToList().FindIndex(r => string.Equals(r.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) ItemsList.SelectedIndex = i;
        SyncJumpPreviewWithSelection();
    }

    private void CtxRemoveRecentFolder_Click(object sender, RoutedEventArgs e)
        => RemoveRecentForCurrentSelection();

    private void RemoveRecentForCurrentSelection()
    {
        if (GetFocusedRow() is not { } row || !row.IsRecentFolder) return;
        _settings.RemoveRecentFileDialogFolder(row.Path);
        _collectorSnapshot.RemoveAll(c =>
            c.Label.StartsWith("常用", StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.Path, row.Path, StringComparison.OrdinalIgnoreCase));
        BuildMasterList();
        RefreshFilter();
        SyncJumpPreviewWithSelection();
    }

    private static string GuessPhraseFromPath(string path)
    {
        try
        {
            var t = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.GetFileName(t);
        }
        catch { return "收藏"; }
    }

    private string? PromptSimpleText(string title, string initial)
    {
        var dlg = new Window
        {
            Title = title,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 400,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = TryFindResource("WindowBgBrush") as Media.Brush ?? System.Windows.SystemColors.WindowBrush,
        };
        var tb = new System.Windows.Controls.TextBox
        {
            Text = initial,
            Margin = new Thickness(14, 6, 14, 8),
            FontSize = 13,
            Padding = new Thickness(8, 6, 8, 6),
            Background = TryFindResource("SurfaceBrush") as Media.Brush,
            Foreground = TryFindResource("PrimaryText") as Media.Brush,
            BorderBrush = TryFindResource("ThemeBorder") as Media.Brush,
            CaretBrush = TryFindResource("PrimaryText") as Media.Brush,
        };
        string? result = null;
        var ok = new System.Windows.Controls.Button { Content = "确定", Width = 88, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new System.Windows.Controls.Button { Content = "取消", Width = 88, IsCancel = true };
        ok.Click += (_, _) => { result = tb.Text; dlg.DialogResult = true; };
        cancel.Click += (_, _) => { dlg.DialogResult = false; };
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(14, 4, 14, 14)
        };
        btnRow.Children.Add(ok);
        btnRow.Children.Add(cancel);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = title,
            Margin = new Thickness(14, 14, 14, 4),
            FontSize = 13,
            Foreground = TryFindResource("PrimaryText") as Media.Brush,
        });
        sp.Children.Add(tb);
        sp.Children.Add(btnRow);
        dlg.Content = sp;
        _suppressJumpHook = true;
        _suppressDismissForSubDialog = true;
        try
        {
            return dlg.ShowDialog() == true ? result?.Trim() : null;
        }
        finally
        {
            _suppressDismissForSubDialog = false;
            _suppressJumpHook = false;
        }
    }
}
