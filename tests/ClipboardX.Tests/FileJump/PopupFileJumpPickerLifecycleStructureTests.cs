using System.IO;

namespace ClipboardX.Tests;

public sealed class PopupFileJumpPickerLifecycleStructureTests
{
    [Fact]
    public void PopupState_OwnsCoordinatedPickerLifetimeState()
    {
        var state = ReadPopupSource("PopupWindow.State.cs");

        Assert.DoesNotContain("_fileJumpPickerOpenInProgress", state);
        Assert.DoesNotContain("_fileJumpPickerSession", state);
        Assert.DoesNotContain("_fileJumpPickerOpenDelay", state);
        Assert.DoesNotContain("_fileJumpDelaySession", state);
        Assert.Contains("FileJumpPickerOpenCoordinator _fileJumpPickerOpen", state);
        Assert.Contains("FileJumpPickerLifetimeSession _fileJumpPickerLifetime", state);
    }

    [Fact]
    public void PickerOwnership_IsSplitBetweenLifecycleAndTargetSelectionPartials()
    {
        Assert.False(File.Exists(PopupPath("PopupWindow.FileJumpPicker.cs")));
        Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpPickerLifecycle.cs")));
        Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpTargetSelection.cs")));

        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        Assert.Contains("TrySchedule", lifecycle);
        Assert.Contains("FileDialogJumpPickerWindow", lifecycle);
        Assert.Contains("picker.Show()", lifecycle);
        Assert.Contains("picker.Closed", lifecycle);
        Assert.Contains("_fileJumpPickerOpen.Close", lifecycle);

        var targetSelection = ReadPopupSource("PopupWindow.FileJumpTargetSelection.cs");
        Assert.Contains("ResolveFileJumpTargetHwndInternal", targetSelection);
        Assert.Contains("PreferCandidateIndex", targetSelection);
        Assert.DoesNotContain("FileDialogJumpPickerWindow", targetSelection);
        Assert.DoesNotContain("TrySchedule", targetSelection);
        Assert.DoesNotContain("DispatcherTimer", targetSelection);
    }

    [Fact]
    public void PickerCreation_ConsumesActivationSpecificPreconstructedShells()
    {
        var pool = ReadPopupSource("PopupWindow.FileJumpPickerPool.cs");
        var picker = ReadFileJumpPickerSource("FileDialogJumpPickerWindow.xaml.cs");
        var placement = ReadFileJumpPickerSource("FileDialogJumpPickerWindow.Placement.cs");
        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        var targetFolders = ReadPopupSource("PopupWindow.TargetFolderOperations.cs");

        Assert.Contains("_noActivateFileJumpShell", pool);
        Assert.Contains("_activatingFileJumpShell", pool);
        Assert.Contains("DispatcherPriority.ApplicationIdle", pool);
        Assert.Contains("FileDialogJumpPickerWindow.CreateUnboundShell", pool);
        Assert.Contains("shell.WarmUpUnboundShell()", pool);
        Assert.Contains("picker.BindSession(", pool);
        Assert.Contains("ShowActivated = false;", picker);
        Assert.Contains("CompleteFirstPresentationRendering", picker);
        Assert.Contains("if (_nativeShellWarmed)\n            Opacity = 1;", picker);
        Assert.Contains("() => FileDialogJumpPickerWindow_ContentRendered(this, EventArgs.Empty)", placement);
        Assert.Contains("AutoApplyNoActivateStyle != isStandaloneMode", picker);
        Assert.Contains("A File Jump shell can only be bound once.", picker);
        Assert.Contains("CreateFileJumpPicker(", lifecycle);
        Assert.Contains("CreateFileJumpPicker(", targetFolders);
        Assert.DoesNotContain("new FileDialogJumpPickerWindow(", lifecycle);
        Assert.DoesNotContain("new FileDialogJumpPickerWindow(", targetFolders);
    }

    [Fact]
    public void AutoOpen_MarksDialogOpenedOnlyFromPostShowCallback()
    {
        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        var autoOpen = ReadPopupSource("PopupWindow.FileJumpAutoOpen.cs");

        Assert.True(
            lifecycle.IndexOf("picker.Show();", StringComparison.Ordinal)
            < lifecycle.IndexOf("afterPickerAssigned.Invoke();", StringComparison.Ordinal));
        Assert.Contains(
            "afterPickerAssigned: () =>\n            {\n                _fileJumpAutoInteraction.MarkPickerOpened(dialogRootNow);",
            autoOpen);
    }

    [Fact]
    public void UntitledDialogGate_IsScopedToPassiveAutoOpen()
    {
        var autoOpen = ReadPopupSource("PopupWindow.FileJumpAutoOpen.cs");
        var hotkey = ReadPopupSource("PopupWindow.FileJumpHotkey.cs");

        Assert.Contains("IsEligibleForPassivePicker(dialogHwnd)", autoOpen);
        Assert.DoesNotContain("IsEligibleForPassivePicker", hotkey);
    }

    [Fact]
    public void ClosedAndForcedAbandonment_CleanUpOnlyMatchingPicker()
    {
        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        var foreground = ReadPopupSource("PopupWindow.ForegroundWatcher.cs");

        Assert.Contains(
            "if (!ReferenceEquals(_activeFileJumpPicker, picker)) return;",
            lifecycle);
        Assert.Contains(
            "_fileJumpPickerLifetime.TryBegin(picker, ticket, collectionTicket)",
            lifecycle);
        Assert.Contains("CompleteFileJumpPickerLifetime(picker)", lifecycle);
        Assert.Contains(
            "_fileJumpPickerLifetime.TryEnd(picker, out var lifetime)",
            lifecycle);
        Assert.Contains("_fileJumpPickerOpen.Close(lifetime.OpenTicket)", lifecycle);
        Assert.Contains(
            "InvalidateFileJumpCandidateCollection(lifetime.CollectionTicket)",
            lifecycle);
        Assert.Contains("CloseOrAbandonFileJumpPicker", lifecycle);
        Assert.Contains("_fileJumpPickerOpen.Invalidate();", lifecycle);
        Assert.Contains("var picker = _activeFileJumpPicker;", foreground);
        Assert.Contains("CloseOrAbandonFileJumpPicker(picker);", foreground);
        Assert.DoesNotContain(
            "try { _activeFileJumpPicker.Close(); } catch { }\n                _activeFileJumpPicker = null;",
            foreground);
    }

    [Fact]
    public void DeferredHotkeyClose_CapturesAndClosesOnlyOriginatingPicker()
    {
        var hotkey = ReadPopupSource("PopupWindow.FileJumpHotkey.cs");

        Assert.Contains("var pickerToClose = _activeFileJumpPicker;", hotkey);
        Assert.Contains("ReferenceEquals(_activeFileJumpPicker, pickerToClose)", hotkey);
        Assert.Contains("IsHotkeyCollectionResultUiCurrent(request)", hotkey);
        Assert.Contains("FileJumpHotkeyResultAdmissionPolicy.CanApply", hotkey);
        Assert.Contains(
            "InvalidateFileJumpCandidateCollection(collectionTicket)",
            hotkey);
        Assert.DoesNotContain("() => _activeFileJumpPicker?.Close()", hotkey);
    }

    [Fact]
    public void NestedTransfer_PreservesTheExternalInteractionTarget()
    {
        var lifecycle = ReadPopupSource("PopupWindow.FileJumpPickerLifecycle.cs");
        var targetFolders = ReadPopupSource("PopupWindow.TargetFolderOperations.cs");
        var pickerState = ReadFileJumpPickerSource("FileDialogJumpPickerWindow.State.cs");
        var foreground = ReadPopupSource("PopupWindow.ForegroundWatcher.cs");

        Assert.Contains("var sourceWindow = picker.InteractionTargetHwnd;", lifecycle);
        Assert.DoesNotContain(
            "var sourceWindow = Win32.GetForegroundWindow();\n        CloseOrAbandonFileJumpPicker(picker);",
            lifecycle);
        Assert.DoesNotContain("CloseOrAbandonFileJumpPicker(picker);\n        BeginExplorerTransfer", lifecycle);
        Assert.Contains("sourceFileJumpPicker: picker", lifecycle);
        Assert.Contains("picker.SetTargetFolderPickerInteraction", lifecycle);
        Assert.Contains("_activeTargetFolderPicker = picker;", targetFolders);
        Assert.DoesNotContain("_activeFileJumpPicker = picker;", targetFolders);
        Assert.Contains("UninstallKeyboardHook();", pickerState);
        Assert.Contains("InstallKeyboardHook();", pickerState);
        Assert.Contains(
            "ownerHwnd != IntPtr.Zero && !Win32.IsWindow(ownerHwnd)",
            foreground);
    }

    [Fact]
    public void TargetFolderTransfer_RejectsConflictsBeforeSynchronousSelectionCapture()
    {
        var targetFolders = ReadPopupSource("PopupWindow.TargetFolderOperations.cs");
        var earlyGuard = targetFolders.IndexOf(
            "if (HasTargetFolderPickerConflict(sourceFileJumpPicker))",
            StringComparison.Ordinal);
        var selectionCapture = targetFolders.IndexOf(
            "ExplorerSelectionCollector.Collect(sourceWindow)",
            StringComparison.Ordinal);

        Assert.True(earlyGuard >= 0 && earlyGuard < selectionCapture);
        Assert.Contains("suppressed before selection capture", targetFolders);
    }

    [Fact]
    public void FileJumpActionSync_CoalescesSignalsWithoutPerpetualRescheduling()
    {
        var preview = ReadFileJumpPickerSource("FileDialogJumpPickerWindow.Preview.cs");

        Assert.Contains(
            "_pendingSyncPreviewOp?.Status == DispatcherOperationStatus.Pending",
            preview);
        Assert.DoesNotContain("_pendingSyncPreviewOp?.Abort()", preview);
    }

    [Fact]
    public void NestedQuickFind_KeepsCtrlGAsDormantParentUntilChildCloses()
    {
        var quickFind = ReadPopupSource("PopupWindow.ExplorerQuickFindSearchPaste.cs");
        var popupState = ReadPopupSource("PopupWindow.State.cs");
        var pendingInput = ReadPopupSource("PopupWindow.PendingPanelInput.cs");
        var pickerState = ReadFileJumpPickerSource("FileDialogJumpPickerWindow.State.cs");
        var controller = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Services", "ExplorerQuickFind",
                "ExplorerQuickFindController.Session.cs"))
            .ReplaceLineEndings("\n");

        Assert.DoesNotContain("CloseOrAbandonFileJumpPicker(picker)", quickFind);
        Assert.Contains("_sequentialPanelInputStack.Begin", quickFind);
        Assert.Contains("picker.SetExplorerQuickFindInteraction(true)", quickFind);
        Assert.Contains("picker.SetExplorerQuickFindInteraction(false)", quickFind);
        Assert.Contains("SetExplorerQuickFindInteraction", pickerState);
        Assert.Contains("CanOwnSequentialChildInput", pickerState);
        Assert.Contains("CancelPendingFileJumpInput();", quickFind);
        Assert.Contains("parentOwner: PanelInputOwner.FileJump", quickFind);
        Assert.Contains("childOwner: PanelInputOwner.ExplorerQuickFind", quickFind);
        Assert.Contains("HasBlockingFileJumpPanelForExplorerQuickFind", popupState);
        Assert.Contains(
            "!_sequentialPanelInputStack.IsCovered(PanelInputOwner.FileJump)",
            popupState);
        Assert.DoesNotContain("_isFileJumpCoveredByExplorerQuickFind", popupState);
        Assert.Contains(
            "_pendingPanelInput.CurrentTarget != PanelInputOwner.FileJump",
            popupState);
        Assert.Contains(
            "_pendingPanelInput.CurrentTarget == PanelInputOwner.FileJump\n            && _sequentialPanelInputStack.IsCovered(PanelInputOwner.FileJump)",
            pendingInput);

        var hideChild = controller.IndexOf("_window.Hide();", StringComparison.Ordinal);
        var restoreParent = controller.IndexOf(
            "ReleaseSequentialParent();",
            hideChild,
            StringComparison.Ordinal);
        Assert.True(hideChild >= 0 && restoreParent > hideChild);
    }

    private static string ReadPopupSource(string fileName) =>
        File.ReadAllText(PopupPath(fileName)).ReplaceLineEndings("\n");

    private static string PopupPath(string fileName) => Path.Combine(
        FindRepositoryRoot(),
        "src", "ClipboardX.Windows", "Presentation", "Popup",
        fileName);

    private static string ReadFileJumpPickerSource(string fileName) =>
        File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src", "ClipboardX.Windows", "Presentation", "FileDialogPicker",
                fileName))
            .ReplaceLineEndings("\n");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null
               && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
