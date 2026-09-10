using System;
using System.IO;
using Xunit;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class TerminalBatchActionStructureTests
{
    [Fact]
    public void PathMenus_UseQuotedFullPathAsTheirDefaultAction()
    {
        var quickFindSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind", "ExplorerQuickFindWindow.Selection.cs"))
            .ReplaceLineEndings("\n");
        var fileJumpSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker", "FileDialogJumpPickerWindow.ListInteraction.Favorites.cs"))
            .ReplaceLineEndings("\n");

        var quickFindQuoted = quickFindSource.IndexOf("new($\"{idPrefix}_quoted_full_path\"", StringComparison.Ordinal);
        var quickFindFull = quickFindSource.IndexOf("new($\"{idPrefix}_full_path\"", StringComparison.Ordinal);
        Assert.True(quickFindQuoted >= 0 && quickFindQuoted < quickFindFull);
        Assert.Contains("fullPathGesture: \"Alt+V\"", quickFindSource);
        Assert.Contains("fullPathGesture: \"Alt+C\"", quickFindSource);
        Assert.Contains("quotedFullPathGesture: \"Ctrl+Enter\"", quickFindSource);

        var fileJumpQuoted = fileJumpSource.IndexOf("new(\"transfer_quoted_full_path\"", StringComparison.Ordinal);
        var fileJumpFull = fileJumpSource.IndexOf("new(\"transfer_full_path\"", StringComparison.Ordinal);
        Assert.True(fileJumpQuoted >= 0 && fileJumpQuoted < fileJumpFull);
        Assert.Contains("\"transfer_quoted_full_path\", UiLanguage.FormatBatch(\"粘贴带引号的完整路径\", selectedCount), \"Ctrl+Enter\"", fileJumpSource);
        Assert.Contains("\"transfer_full_path\", UiLanguage.FormatBatch(\"粘贴完整路径\", selectedCount), \"Alt+V\"", fileJumpSource);
    }

    [Fact]
    public void ExplorerQuickFindWindow_DeclaresTerminalBatchActionItemsAndEvents()
    {
        var selectionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind", "ExplorerQuickFindWindow.Selection.cs"))
            .ReplaceLineEndings("\n");

        var windowSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind", "ExplorerQuickFindWindow.xaml.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("public IReadOnlyList<string> GetSelectedFolderPaths()", selectionSource);
        Assert.Contains("\"open_helix\"", selectionSource);
        Assert.Contains("\"open_zed\"", selectionSource);
        Assert.Contains("UiLanguage.FormatBatch(pathItemPresentation.OpenWithHelix,", selectionSource);
        Assert.Contains("UiLanguage.FormatBatch(pathItemPresentation.OpenWithZed,", selectionSource);
        Assert.Contains("\"open_rio\"", selectionSource);
        Assert.Contains("\"open_rio_admin\"", selectionSource);
        Assert.Contains("\"codex_resume\"", selectionSource);
        Assert.Contains("\"codex_resume_admin\"", selectionSource);
        Assert.Contains("\"agy_skip_permissions\"", selectionSource);
        Assert.Contains("\"agy_skip_permissions_admin\"", selectionSource);
        Assert.Contains("isVisible: hasFolderSelection", selectionSource);
        Assert.Contains("isEnabled: hasFolderSelection", selectionSource);
        Assert.Contains("CommandIconKind.Terminal", selectionSource);
        Assert.Contains("isBatch: isBatchSelection", selectionSource);

        Assert.Contains("gesture: \"Alt+R\"", selectionSource);
        Assert.Contains("gesture: \"Alt+Shift+R\"", selectionSource);
        Assert.Contains("gesture: _isExplicitPathPickerMode ? \"Alt+C\" : null", selectionSource);
        Assert.Contains("fullPathGesture: \"Alt+V\"", selectionSource);
        Assert.Contains("fullPathGesture: \"Alt+C\"", selectionSource);
        Assert.Contains("quotedFullPathGesture: \"Ctrl+Enter\"", selectionSource);
        Assert.Contains("gesture: \"Alt+Enter\"", selectionSource);
        Assert.Contains("gesture: \"Alt+Shift+C\"", selectionSource);
        Assert.Contains("gesture: \"Alt+A\"", selectionSource);
        Assert.Contains("gesture: \"Alt+Shift+A\"", selectionSource);

        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenRioRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenRioAdminRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenHelixRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenZedRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenCodexResumeRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenCodexResumeAdminRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenAgyRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenAgyAdminRequested;", windowSource);
    }

    [Fact]
    public void ExplorerQuickFindController_WiresTerminalBatchEventsToLauncher()
    {
        var sessionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("w.OpenRioRequested += OnOpenRioRequested;", sessionSource);
        Assert.Contains("w.OpenRioAdminRequested += OnOpenRioAdminRequested;", sessionSource);
        Assert.Contains("w.OpenHelixRequested += OnOpenHelixRequested;", sessionSource);
        Assert.Contains("w.OpenZedRequested += OnOpenZedRequested;", sessionSource);
        Assert.Contains("w.OpenCodexResumeRequested += OnOpenCodexResumeRequested;", sessionSource);
        Assert.Contains("w.OpenCodexResumeAdminRequested += OnOpenCodexResumeAdminRequested;", sessionSource);
        Assert.Contains("w.OpenAgyRequested += OnOpenAgyRequested;", sessionSource);
        Assert.Contains("w.OpenAgyAdminRequested += OnOpenAgyAdminRequested;", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithRio(paths, elevated: false)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithRio(paths, elevated: true)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithHelix(paths)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithZed(paths)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithCodexResume(paths, elevated: false)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithCodexResume(paths, elevated: true)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithAgy(paths, elevated: false)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithAgy(paths, elevated: true)", sessionSource);
        Assert.Equal(4, CountOccurrences(sessionSource, "_itemData.RecordProjectUse(p);"));
    }

    [Fact]
    public void FileDialogJumpPickerWindow_DeclaresTerminalBatchActionItems()
    {
        var source = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker", "FileDialogJumpPickerWindow.ListInteraction.Favorites.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("internal IReadOnlyList<string> GetSelectedFolderPaths()", source);
        Assert.Contains("\"open_helix\"", source);
        Assert.Contains("\"open_zed\"", source);
        Assert.Contains("UiLanguage.FormatBatch(pathItemPresentation.OpenWithHelix,", source);
        Assert.Contains("UiLanguage.FormatBatch(pathItemPresentation.OpenWithZed,", source);
        Assert.Contains("\"open_rio\"", source);
        Assert.Contains("\"open_rio_admin\"", source);
        Assert.Contains("\"codex_resume\"", source);
        Assert.Contains("\"codex_resume_admin\"", source);
        Assert.Contains("\"agy_skip_permissions\"", source);
        Assert.Contains("\"agy_skip_permissions_admin\"", source);
        Assert.Contains("\"Alt+R\"", source);
        Assert.Contains("\"Alt+Shift+R\"", source);
        Assert.Contains("\"Alt+C\"", source);
        Assert.Contains("\"Alt+Shift+C\"", source);
        Assert.Contains("\"Alt+A\"", source);
        Assert.Contains("\"Alt+Shift+A\"", source);
        Assert.Contains("ExternalEditorLauncher.OpenTerminalBatch(validPaths, command, elevated)", source);
        Assert.Contains("ExternalEditorLauncher.OpenWithHelix(validPaths)", source);
        Assert.Contains("ExternalEditorLauncher.OpenWithZed(validPaths)", source);
        Assert.Contains("OpenFoldersInTerminal(paths, null, elevated: false, favoriteAsProject: false);", source);
        Assert.Contains("OpenFoldersInTerminal(paths, null, elevated: true, favoriteAsProject: false);", source);
        Assert.Contains("OpenFoldersInTerminal(paths, \"codext resume\", elevated: false, favoriteAsProject: true);", source);
        Assert.Contains("OpenFoldersInTerminal(paths, \"codext resume\", elevated: true, favoriteAsProject: true);", source);
        Assert.Equal(4, CountOccurrences(source, "favoriteAsProject: true);"));
        Assert.Contains("_settings.RecordProjectFolderUse(normalizedPath);", source);
    }

    [Fact]
    public void ExplorerQuickFind_DeclaresFavoriteAndRemoveRecentActionGesturesAndHooks()
    {
        var selectionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind", "ExplorerQuickFindWindow.Selection.cs"))
            .ReplaceLineEndings("\n");

        var hookSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Hooks.cs"))
            .ReplaceLineEndings("\n");

        var sessionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("var favGesture = _settings?.FileJumpFavoriteHotkeyDisplayName ?? \"Ctrl+D\";", selectionSource);
        Assert.Contains("var removeRecentGesture = _settings?.FileJumpRemoveRecentHotkeyDisplayName ?? \"Delete\";", selectionSource);
        Assert.Contains("id: \"toggle_fav\",", selectionSource);
        Assert.Contains("gesture: favGesture,", selectionSource);
        Assert.Contains("id: \"remove_recent\",", selectionSource);
        Assert.Contains("gesture: removeRecentGesture,", selectionSource);
        Assert.Contains("internal void ExecuteToggleFavorite()", selectionSource);
        Assert.Contains("internal void ExecuteRemoveRecent()", selectionSource);

        Assert.Contains("MatchesHotkey(_settings.FileJumpFavoriteHotkeyModifiers, _settings.FileJumpFavoriteHotkeyKey", hookSource);
        Assert.Contains("FileJumpRemoveRecentHotkeyModifiers", hookSource);
        Assert.Contains("FileJumpRemoveRecentHotkeyKey", hookSource);
        Assert.Contains("ToggleSelectedFavorite() =>\n        _window?.ExecuteToggleFavorite();", sessionSource);
        Assert.Contains("RemoveSelectedRecent() =>\n        _window?.ExecuteRemoveRecent();", sessionSource);
    }

    [Fact]
    public void SelectedItemActions_RecordUsageExactlyAtTheirDispatchBoundary()
    {
        var quickFindSession = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");
        var quickFindSelection = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "ExplorerQuickFind", "ExplorerQuickFindWindow.Selection.cs"))
            .ReplaceLineEndings("\n");
        var fileJumpSelection = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker", "FileDialogJumpPickerWindow.ListInteraction.cs"))
            .ReplaceLineEndings("\n");
        var fileJumpActions = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker", "FileDialogJumpPickerWindow.ListInteraction.Favorites.cs"))
            .ReplaceLineEndings("\n");

        Assert.DoesNotContain("_itemData.RecordUse(path);\n        _fileTransferRequested?.Invoke(operation, paths);", quickFindSession);
        Assert.Contains("_itemData.ApplyTransferResult(operation, result);", quickFindSession);
        Assert.DoesNotContain("ItemDefaultOpenRequested?.Invoke([path!]);\n            ItemActivated?.Invoke(path!);", quickFindSelection);
        Assert.DoesNotContain("_settings.RecordRecentFolderUse(path);\n            FileTransferRequested?.Invoke(operation, paths);", fileJumpSelection);
        Assert.Contains("FileTransferRequested?.Invoke(operation, paths);", fileJumpSelection);
        Assert.Contains("_settings.RecordRecentFolderUse(row.Path);\n        ExplorerQuickFindRequested?.Invoke", fileJumpSelection);
        Assert.Contains("PanelPathTextFormatter.Format(selectedPaths, format);", fileJumpActions);
        Assert.Contains("CommitNavigateKeepOpen(text, pasteText: true, recordUse: false);", fileJumpActions);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    private static int CountOccurrences(string source, string value) =>
        source.Split(value, StringSplitOptions.None).Length - 1;
}
