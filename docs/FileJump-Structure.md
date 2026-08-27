# File Jump Structure

File-jump behavior is split across platform mechanisms, UI coordination, and independently testable scheduling state.

## Capability Boundaries

| Directory | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Features/FileJump/` | File-dialog detection, path collection, and platform-specific navigation mechanisms. |
| `src/ClipboardX.Windows/Services/FileJump/` | UI-independent picker commands, path comparison, retry limits, operation tokens, worker/coordinator lifetimes, and replaceable timer mechanisms. |
| `src/ClipboardX.Windows/Presentation/FileDialogPicker/` | Picker window presentation and direct user interaction. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJump*.cs` | WPF window coordination, HWND/foreground policy, and application of collection or navigation results. |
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
| `FileJumpCandidateCollectionRequest.cs`, `FileJumpCandidateCollectionResult.cs` | Immutable request snapshots and ticketed phase/outcome results for candidate collection. |
| `FileJumpCandidateCollectionWorker.cs` | Runs quick, full, and bounded quiet-window collection synchronously behind injectable native probes. |
| `FileJumpCandidateCollectionCoordinator.cs` | Owns independent Hotkey and AutoForeground operation tokens, STA work, deferred-full timers, and result admission. |
| `FileJumpHotkeyResultAdmissionPolicy.cs` | Requires a completed hotkey request to retain its classified dialog/root and current foreground or matching-picker ownership before UI effects. |
| `FileJumpPickerOpenCoordinator.cs` | Authorizes replaceable delayed opens and the Idle/Delayed/Opening/Active/Stopped lifecycle without owning a WPF window. |
| `FileJumpPickerLifetimeSession.cs` | Associates one concrete picker identity with the exact open and optional collection tickets that authorized it. |

## Candidate Collection Contract

Each request snapshots its `Hotkey` or `AutoForeground` channel, dialog HWND and root HWND, remembered folder, and recent folders. Its ticket combines that channel with the channel's latest-operation token. Results carry the ticket plus an `Initial` or `Final` phase, a `Succeeded`, `Cancelled`, or `Failed` outcome, candidates, and bounded failure details.

Initial work first performs quick collection, skipping alternate UI Automation and stopping after two candidates. Two or more candidates produce an `Initial` result. Fewer candidates, or a recovered quick-collection failure, immediately fall through to full collection and produce a `Final` result. Only an accepted `Initial` result whose picker was actually shown may schedule deferred full collection, which starts after 900ms.

Before deferred full collection, the worker requires a 420ms quiet window sampled every 60ms, bounded by a 5000ms total wait. A held primary mouse button or an active dialog window move/size operation resets quiet progress. Hotkey and AutoForeground have separate latest-operation trackers and one-shot timers, so a request in one channel cannot replace or cancel the other channel.

Results are admitted only while their ticket is still current: the worker observes cancellation, and the coordinator checks currency before posting and again on the UI callback. Before a hotkey result can navigate, cancel pending UI, close a picker, or schedule a picker, the presentation adapter reclassifies the captured dialog, requires its current root to equal the captured root, and then requires either foreground focus on that root or an active picker whose still-classified owner has that root. Rejection invalidates only that stale collection ticket, leaving the other collection channel and newer dialog state intact. A deferred `Final` is accepted only for its expected ticket and a loaded picker that still matches the dialog. Cleanup stops both collection channels.

## Picker-Open Contract

`FileJumpPickerOpenCoordinator` owns delayed/opening/active authorization, not picker construction or a window reference. A new request replaces an existing delayed request; Opening, Active, and Stopped reject duplicates. `FileJumpPickerLifetimeSession` stores only an opaque concrete identity with the exact open and optional collection tickets captured when that picker is assigned. `PopupWindow.FileJumpPickerLifecycle.cs` validates the HWND, constructs and shows `FileDialogJumpPickerWindow`, and routes both `Closed` and forced-abandon fallback through identity-scoped completion. Stale cleanup cannot end a replacement picker, while a throwing `Close()` still invalidates the abandoned picker's deferred collection. Standalone pickers retain a null collection ticket. Services may own worker and timer lifetimes, but they do not own WPF windows.

## Neighboring Flows Outside This Boundary

- Explorer path polling remains owned by `ExplorerPathPollSession`, `ExplorerPathPollCoordinator`, and `ExplorerPathReadWorker`.
- Dialog/external-manager folder tracking remains in `PopupWindow.FileJumpFolderTracking.cs` and its existing queue/resolver services.
- Picker-internal `RefreshNavigation` behavior remains owned by `FileDialogJumpPickerWindow`; deferred collection only supplies refreshed candidates through the existing presentation adapter.

## Boundary Rules

1. WPF dispatcher calls, HWND validation, foreground checks, picker construction, and window lifecycle stay in presentation coordination files; replaceable timer lifetime belongs in `FileJumpOneShotTimer` or `FileJumpRepeatingTimer`.
2. Generation counters must not be reintroduced as raw `PopupWindow` integer fields; use `LatestOperationTracker`.
3. Auto-interaction lifecycle, background-request coalescing, retry counts, double-tap timing, snapshot debounce, suppression deadlines, recent external-folder snapshots, Explorer polling state, and path normalization stay in focused service types with deterministic tests.
4. Shell COM, UI Automation, window classification, and navigation injection remain platform mechanisms under `Features/FileJump/`.
5. A focused coordinator may own STA worker creation when it also owns the
   operation lifetime. Workers return data only; WPF control/settings effects
   remain in presentation.
