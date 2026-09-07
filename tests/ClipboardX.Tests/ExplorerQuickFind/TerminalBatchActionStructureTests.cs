using System;
using System.IO;
using Xunit;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class TerminalBatchActionStructureTests
{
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
        Assert.Contains("UiLanguage.FormatBatch(UiLanguage.T(\"用 Helix 打开\"),", selectionSource);
        Assert.Contains("UiLanguage.FormatBatch(UiLanguage.T(\"用 Zed 打开\"),", selectionSource);
        Assert.Contains("\"codex_resume\"", selectionSource);
        Assert.Contains("\"agy_skip_permissions\"", selectionSource);
        Assert.Contains("isVisible: hasFolderSelection", selectionSource);
        Assert.Contains("isEnabled: hasFolderSelection", selectionSource);
        Assert.Contains("CommandIconKind.Terminal", selectionSource);
        Assert.Contains("isBatch: isBatchSelection", selectionSource);

        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenHelixRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenZedRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenCodexResumeRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenAgyRequested;", windowSource);
    }

    [Fact]
    public void ExplorerQuickFindController_WiresTerminalBatchEventsToLauncher()
    {
        var sessionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("w.OpenHelixRequested += OnOpenHelixRequested;", sessionSource);
        Assert.Contains("w.OpenZedRequested += OnOpenZedRequested;", sessionSource);
        Assert.Contains("w.OpenCodexResumeRequested += OnOpenCodexResumeRequested;", sessionSource);
        Assert.Contains("w.OpenAgyRequested += OnOpenAgyRequested;", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithHelix(paths)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithZed(paths)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithCodexResume(paths)", sessionSource);
        Assert.Contains("ExternalEditorLauncher.OpenWithAgy(paths)", sessionSource);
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
        Assert.Contains("UiLanguage.FormatBatch(UiLanguage.T(\"用 Helix 打开\"),", source);
        Assert.Contains("UiLanguage.FormatBatch(UiLanguage.T(\"用 Zed 打开\"),", source);
        Assert.Contains("\"codex_resume\"", source);
        Assert.Contains("\"agy_skip_permissions\"", source);
        Assert.Contains("ExternalEditorLauncher.OpenTerminalBatch(validPaths, command)", source);
        Assert.Contains("ExternalEditorLauncher.OpenWithHelix(validPaths)", source);
        Assert.Contains("ExternalEditorLauncher.OpenWithZed(validPaths)", source);
        Assert.Contains("OpenFoldersInTerminal(paths, \"codex resume\");", source);
        Assert.Contains("OpenFoldersInTerminal(paths, \"agy --dangerously-skip-permissions\");", source);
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
}
