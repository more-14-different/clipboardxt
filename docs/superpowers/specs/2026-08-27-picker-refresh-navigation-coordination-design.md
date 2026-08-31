# Picker Refresh/Navigation Coordination Design

## Context

`FileDialogJumpPickerWindow.RefreshNavigation*.cs` currently combines WPF
effects, commit-mode selection, duplicate suppression, background STA work,
latest-operation filtering, candidate collection and deferred external refresh.
The fields that form those state machines live in the window, so their race and
lifetime rules cannot be tested without WPF.

## Selected Boundaries

### Commit intent

`FileJumpCommitIntentResolver` is pure and maps picker purpose, paste modifier,
dialog presence, requested path and normalized path to exactly one intent:

- `TargetFolderOperation` takes precedence for Export/Copy/Move modes;
- `TransferText` handles Ctrl+Enter in Navigate mode; Ctrl/Shift+click is reserved for multi-selection;
- `OpenFolder` handles a primary commit without a dialog;
- `NavigateDialog` handles a primary commit with a dialog.

The result keeps both requested and normalized path because text transfer must
preserve the original text while target/global actions consume a normalized
existing path. Filesystem validation and warnings remain in the window.

### Dialog navigation

`FileJumpDialogNavigationWorker` synchronously performs the blocking sequence on
an STA worker: navigate, read current folder, and collect candidates. It returns
data only and never touches Dispatcher, settings or controls.

`FileJumpDialogNavigationCoordinator` owns:

- starting worker delegates on an STA thread;
- latest-operation tokens and stale-result rejection;
- sticky same-path suppression for 1,500ms;
- posting current completion to the UI dispatcher;
- explicit invalidation on another commit or window close.

Native work is not forcibly cancelled; stale results are discarded. Hook
suppression remains a window concern and is released only by the current
operation completion.

### External refresh

`FileJumpExternalRefreshCoordinator` owns one latest pending refresh request,
the 90ms normal/220ms owner-move delay, one-shot timer replacement, ContextIdle
posting and close cancellation. A request captured by a timer but superseded
before its idle callback must never overwrite the newer request.

Candidate equivalence, current selected-row lookup and WPF list application stay
in the window.

## Preserved Behavior

- all existing commit callers and WPF handler names remain unchanged;
- invalid primary paths still show the same warning; text transfer accepts stale
  path text;
- target-folder callbacks, standalone paste, dialog copy and clipboard fallback
  retain their callbacks, hide/close behavior and MRU updates;
- dialog navigation uses the same shell-injection setting, current-folder read,
  candidate collector and STA apartment;
- only the latest navigation may update settings/list or release hook
  suppression;
- external refresh retains 90/220ms delays and selected/preferred path behavior;
- closing the picker prevents late navigation and external refresh UI effects.

## Verification

Pure tests cover intent precedence and path choice; worker tests cover navigation
failure, folder fallback and collection failure; coordinator tests cover sticky
deduplication, latest-wins ordering and invalidation; external refresh tests
cover replacement, idle supersession, owner movement and cancellation.

Then run FileDialogPicker/FileJump-focused tests, the complete suite, and Full,
ClipboardOnly, FileJumpOnly and solution Release builds serially. Interactive
picker/Shell-dialog checks remain pending unless manually executed.
