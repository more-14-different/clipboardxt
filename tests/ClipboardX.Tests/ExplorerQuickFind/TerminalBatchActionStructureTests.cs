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
        Assert.Contains("\"codex_resume\"", selectionSource);
        Assert.Contains("\"agy_skip_permissions\"", selectionSource);
        Assert.Contains("isVisible: hasFolderSelection", selectionSource);
        Assert.Contains("isEnabled: hasFolderSelection", selectionSource);
        Assert.Contains("CommandIconKind.Terminal", selectionSource);
        Assert.Contains("CommandIconKind.Batch", selectionSource);

        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenCodexResumeRequested;", windowSource);
        Assert.Contains("public event Action<IReadOnlyList<string>>? OpenAgyRequested;", windowSource);
    }

    [Fact]
    public void ExplorerQuickFindController_WiresTerminalBatchEventsToLauncher()
    {
        var sessionSource = File.ReadAllText(Path.Combine(FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind", "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");

        Assert.Contains("w.OpenCodexResumeRequested += OnOpenCodexResumeRequested;", sessionSource);
        Assert.Contains("w.OpenAgyRequested += OnOpenAgyRequested;", sessionSource);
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
        Assert.Contains("\"codex_resume\"", source);
        Assert.Contains("\"agy_skip_permissions\"", source);
        Assert.Contains("ExternalEditorLauncher.OpenTerminalBatch(validPaths, command)", source);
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
