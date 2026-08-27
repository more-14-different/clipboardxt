# File Jump Structure

File-jump behavior is split across platform mechanisms, UI coordination, and independently testable scheduling state.

## Capability Boundaries

| Directory | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Features/FileJump/` | File-dialog detection, path collection, and platform-specific navigation mechanisms. |
| `src/ClipboardX.Windows/Services/FileJump/` | UI-independent picker commands, path comparison, retry limits, operation tokens, worker/coordinator lifetimes, and replaceable timer mechanisms. |
| `src/ClipboardX.Windows/Presentation/FileDialogPicker/` | Picker window presentation and direct user interaction. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJump*.cs` | WPF dispatcher/timer coordination and application of collection or navigation results. |
| `tests/ClipboardX.Tests/FileJump/` | Focused tests mirroring the capability boundary. |

## Scheduling State

| File | Responsibility |
|---|---|
| `LatestOperationTracker.cs` | Issues current-operation tokens so superseded asynchronous work can stop or discard results. |
| `FileJumpDoubleTapTracker.cs` | Tracks the dialog and time window for second-press direct navigation. |
| `FileJumpAutoInteractionTracker.cs` | Owns the armed click target and per-dialog auto-jump/auto-picker completion markers. |
| `FileJumpAutoOpenRetryTracker.cs` | Limits and spaces automatic candidate-collection retries per dialog root. |
| `FileJumpNavigationSuppressionTracker.cs` | Prevents foreground callbacks from immediately repeating programmatic navigation. |
| `FileJumpPathComparer.cs` | Central path normalization and case-insensitive comparison used by sync and suppression logic. |
| `FileJumpSnapshotDebounceTracker.cs` | Owns per-dialog debounce state for foreground path snapshots. |
| `FileJumpFolderResolveQueue.cs` | Coalesces the latest dialog/external-manager requests and grants a single background-worker start. |
| `RecentExternalFolderTracker.cs` | Owns the normalized, deduplicated external-manager folder snapshot used by auto-sync. |
| `ExplorerPathPollSession.cs`, `ExplorerPathPollCoordinator.cs`, `ExplorerPathReadWorker.cs` | Own Explorer polling state, lifecycle/coalescing, and serialized STA reads. |
| `FileJumpCommitIntentResolver.cs` | Maps picker mode and input gesture to one semantic commit intent. |
| `FileJumpDialogNavigationWorker.cs`, `FileJumpDialogNavigationCoordinator.cs` | Separate blocking native navigation/collection from latest-wins async/UI coordination. |
| `FileJumpExternalRefreshCoordinator.cs` | Coalesces the latest picker refresh across timer and dispatcher-idle boundaries. |
| `FileJumpOneShotTimer.cs`, `FileJumpRepeatingTimer.cs` | Replaceable WPF timer mechanisms shared by presentation consumers and service coordinators. |
| `FileJumpPickerKeyCommandResolver.cs` | Converts picker keyboard state into UI-independent commands. |

## Boundary Rules

1. WPF dispatcher calls, HWND validation, foreground checks, and window lifecycle stay in presentation coordination files; replaceable timer lifetime belongs in `FileJumpOneShotTimer` or `FileJumpRepeatingTimer`.
2. Generation counters must not be reintroduced as raw `PopupWindow` integer fields; use `LatestOperationTracker`.
3. Auto-interaction lifecycle, background-request coalescing, retry counts, double-tap timing, snapshot debounce, suppression deadlines, recent external-folder snapshots, Explorer polling state, and path normalization stay in focused service types with deterministic tests.
4. Shell COM, UI Automation, window classification, and navigation injection remain platform mechanisms under `Features/FileJump/`.
5. A focused coordinator may own STA worker creation when it also owns the
   operation lifetime. Workers return data only; WPF control/settings effects
   remain in presentation.
