# FileJump Candidate Collection and Picker Lifecycle Design

## Context

`PopupWindow` still owns two nearly identical candidate-collection flows for
manual hotkey and automatic foreground activation. Each flow creates its own
STA thread, performs quick and full collection, filters stale results with a
separate operation tracker, posts results to the WPF Dispatcher, and starts a
delayed full refresh after the picker opens.

Picker opening is coordinated separately through raw session, delay,
open-in-progress, timer, and active-window fields. The behavior works, but the
asynchronous lifetime is spread across `PopupWindow.FileJumpHotkey.cs`,
`PopupWindow.FileJumpAutoOpen.cs`, `PopupWindow.FileJumpFullCollect.cs`,
`PopupWindow.FileJumpPicker.cs`, and `PopupWindow.State.cs`. The duplication
makes cancellation, shutdown, late-result rejection, and file ownership hard to
verify independently of WPF.

This phase extracts two narrow coordinators. It does not alter user-visible
FileJump behavior or absorb the Hotkey and AutoForeground policy differences
into a generic workflow class.

## Selected Architecture

### Candidate collection

`FileJumpCandidateCollectionCoordinator` owns asynchronous collection lifetime:

- independent latest-operation tokens for Hotkey and AutoForeground channels;
- STA worker creation;
- background result admission and UI posting;
- the 900ms post-open full-collection delay;
- invalidation, cancellation, and application shutdown.

`FileJumpCandidateCollectionWorker` performs blocking work synchronously on the
coordinator-owned STA thread:

- quick collection without alternate UI Automation, stopping after two
  candidates;
- full collection when quick collection produces fewer than two candidates;
- post-open quiet-window waiting followed by full collection;
- stage-specific failure reporting.

The worker receives injectable collection, busy-probe, and delay delegates so
tests do not call Shell COM/UI Automation, Win32 move-size probes, or real
`Thread.Sleep`.

`PopupWindow` retains all business decisions:

- whether a request is currently eligible;
- manual double-tap navigation and direct-navigation policy;
- automatic foreground retry and automatic navigation policy;
- settings reads and MRU writes;
- HWND, dialog-root, focus, and active-picker validation;
- applying an admitted result to the actual picker.

### Picker opening

`FileJumpPickerOpenCoordinator` owns the picker-open authorization state machine:

```text
Idle -> Delayed -> Opening -> Active
           \-> Cancelled
```

It owns the configured display delay, replacement of an older delay, the latest
open session, open-in-progress state, close invalidation, and shutdown. It does
not reference `FileDialogJumpPickerWindow` or any other Presentation type.

`PopupWindow` continues to construct, show, close, and retain the actual
`FileDialogJumpPickerWindow`. It reports successful activation, construction or
show failure, and closure to the coordinator. This keeps the dependency
direction from Presentation to Services.

A single large `FileJumpWorkflowCoordinator` is deliberately rejected: it would
move the current `PopupWindow` coupling into a new FileJump god object. Extracting
only small trackers is also rejected because it would leave the duplicated
collection pipelines intact.

## Data Contracts

### Request

`FileJumpCandidateCollectionRequest` is immutable and captures all background
inputs before leaving the UI thread:

- channel: Hotkey or AutoForeground;
- dialog HWND and its captured root HWND (zero only when root resolution failed);
- remembered folder;
- copied recent-folder list.

The worker must not read mutable `AppSettings` or `PopupWindow` fields.

### Result

`FileJumpCandidateCollectionResult` is immutable and reports:

- collection phase: Initial or Final;
- outcome: Succeeded, Cancelled, or Failed;
- collected candidates;
- failure stage (`Quick`, `Full`, or `QuietWait`) and a diagnostic summary capped
  at 512 characters when failed;
- the coordinator token needed for post-open continuation.

An exception object is not retained across the asynchronous lifetime. A stale
or superseded result is discarded by the coordinator and never reaches the UI
adapter. A current failed result reaches the UI adapter, which logs the bounded
summary and applies the existing Hotkey or AutoForeground empty-result behavior.

## Collection Data Flow

1. `PopupWindow` validates the current trigger and snapshots a request.
2. The coordinator advances only the request's channel token.
3. The worker runs quick collection on an STA thread.
4. If quick collection returns two or more candidates, the coordinator posts an
   Initial result so the picker can appear without waiting for expensive UIA.
5. If quick collection returns fewer than two candidates, the same worker runs
   full collection and posts a Final result.
6. The Hotkey or AutoForeground presentation method applies its existing policy
   after revalidating settings, HWND, dialog root, focus, and picker state.
7. When a picker was successfully shown from an Initial result, `PopupWindow`
   acknowledges that token to the collection coordinator.
8. The coordinator waits 900ms, then starts quiet-window collection. The worker
   waits until the primary mouse button is released and the dialog has remained
   outside move-size for 420ms, with the existing 5-second upper bound.
9. A current Final result refreshes only an active picker that still matches the
   same dialog.

Hotkey and AutoForeground channels do not incorrectly cancel each other. Global
picker-open authorization and UI revalidation ensure that a late result from the
other channel cannot open or overwrite a conflicting picker.

The external refresh coordinator and Explorer polling path are not involved in
this data flow.

## Failure and Lifetime Rules

- Physical COM/UIA work is not forcibly aborted. Token checks and collector
  `shouldAbort` callbacks stop work where safe, and stale results are discarded.
- Tokens are checked before Dispatcher posting and again inside the UI callback.
- Dispatcher shutdown may reject late posting; this is treated as normal window
  teardown and must not escape a background thread.
- A quick result already displayed in the picker remains intact if its later full
  collection fails.
- Worker failure identifies the failed stage. Hotkey retains its current
  empty-candidate behavior; AutoForeground retains its current retry behavior.
- Replacing a delayed picker-open request invalidates the old callback.
- Picker construction or `Show()` failure returns the open coordinator to Idle.
- Picker closure ends the Active session and invalidates its deferred full
  collection.
- `Stop()` cancels timers, invalidates both collection channels and picker-open
  sessions, rejects new work, and prevents late UI effects.
- Double-tap, automatic-interaction, automatic-retry, and navigation-suppression
  trackers remain separate business-policy collaborators.
- `LatestOperationTracker` becomes explicitly thread-safe with
  `Interlocked.Increment` and `Volatile.Read`, because it is already shared by UI
  and background code. Existing public semantics remain unchanged.

## File Ownership and Names

New service files use concrete responsibility names rather than generic
`Helpers`, `Models`, or `Utils` buckets:

| File | Responsibility |
|---|---|
| `Services/FileJump/FileJumpCandidateCollectionRequest.cs` | Immutable channel and collection input snapshot. |
| `Services/FileJump/FileJumpCandidateCollectionResult.cs` | Immutable phase, outcome, candidates, and bounded failure information. |
| `Services/FileJump/FileJumpCandidateCollectionWorker.cs` | Synchronous quick/full/quiet collection mechanism. |
| `Services/FileJump/FileJumpCandidateCollectionCoordinator.cs` | STA execution, channel tokens, UI admission, deferred full collection, and stop lifetime. |
| `Services/FileJump/FileJumpPickerOpenCoordinator.cs` | Picker-open delay and authorization state machine. |

Presentation ownership becomes:

| File | Responsibility |
|---|---|
| `PopupWindow.FileJumpHotkey.cs` | Manual trigger validation and double-tap/direct/open policy. |
| `PopupWindow.FileJumpAutoOpen.cs` | Automatic foreground validation, retry, auto-navigation, and open policy. |
| `PopupWindow.FileJumpPickerLifecycle.cs` | Window construction, Show/Closed effects, active picker reference, and coordinator adapters. |
| `PopupWindow.FileJumpTargetSelection.cs` | File-dialog target resolution and preferred candidate selection. |

`PopupWindow.FileJumpFullCollect.cs` is deleted because its duplicated behavior
belongs to the collection worker/coordinator. `PopupWindow.FileJumpPicker.cs` is
replaced by the two responsibility-named presentation files above.

`PopupWindow.State.cs` removes the Hotkey and AutoForeground collection
trackers, picker delay/session/open-in-progress fields, and local timer state. It
keeps the two coordinators and the concrete active-picker reference.

## Verification

### Unit tests

Worker tests cover:

- quick collection reaching the threshold;
- quick collection falling through to full collection;
- quick/full failure stages;
- cancellation before and during collection;
- quiet-window stabilization, busy reset, cancellation, and timeout without real
  sleeping.

Collection coordinator tests cover:

- same-channel latest-wins behavior;
- channel independence;
- stale result rejection before and after UI posting;
- Initial result followed by acknowledged deferred Final collection;
- no deferred full collection before picker acknowledgement;
- picker/session invalidation and Stop;
- Dispatcher-post failure during shutdown.

Picker-open coordinator tests cover:

- zero-delay authorization;
- delayed request replacement;
- single Opening authorization;
- construction/show failure returning to Idle;
- Active closure and session invalidation;
- Stop cancelling timers and rejecting new requests.

`LatestOperationTracker` tests cover concurrent token advancement and current
token visibility.

### Structure tests

Structure assertions verify that `PopupWindow` no longer owns:

- local full-collection `Task.Run` or quiet-window loop;
- duplicated Hotkey/AutoForeground STA collection functions;
- local post-open full-collection `DispatcherTimer`;
- legacy collection and picker-open tracker fields;
- `PopupWindow.FileJumpFullCollect.cs` or the mixed-responsibility
  `PopupWindow.FileJumpPicker.cs` file.

### Repository verification

- FileJump-focused tests;
- complete `ClipboardX.Tests` suite with ClipboardX stopped and fixed named pipes
  free;
- Full, ClipboardOnly, and FileJumpOnly Release builds;
- complete solution Release build with the repository's documented serial WPF
  build procedure;
- `git diff --check` and a final stale-name/reference audit.

### Manual regression matrix

- manual hotkey single press and double-tap direct navigation;
- auto-popup enabled and disabled;
- automatic foreground picker and automatic first navigation;
- quick initial picker followed by full candidate refresh;
- dialog dragging/move-size and mouse-held quiet-window behavior;
- picker close during initial collection, delayed open, and deferred full
  collection;
- multiple dialogs and late results from the other collection channel.

## Out of Scope

- clipboard ingestion and deduplication;
- Explorer 600ms polling policy or event-driven optimization;
- `FileJumpFolderTracking` snapshot and external-folder resolution;
- picker-internal RefreshNavigation coordination;
- settings, shortcuts, timing constants, or other user-visible behavior changes;
- namespace or assembly changes unrelated to the extracted class boundaries.
