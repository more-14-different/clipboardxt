# Explorer Path Monitoring Design

**Status:** approved for implementation planning

**Date:** 2026-08-27

## Context

FileJump keeps its picker synchronized when the user navigates inside the same Explorer window. A foreground-window event cannot observe that navigation because the Explorer frame HWND does not change, so the current implementation polls every 600ms.

The interval is not the main architectural problem. Each tick currently calls `FileManagerPathCollector.TryGetFolderForWindow(hwnd, fresh: true)` from the WPF Dispatcher. That call can enumerate `Shell.Application.Windows`, inspect and release COM objects, and fall back to UI Automation. A slow Shell or UIA call therefore blocks the UI thread. When a changed path is detected, `TryRefreshPickerForNewExternalFolder` also restarts polling and performs another synchronous fresh read, creating avoidable duplicate work.

The polling state is partially extracted into `ExplorerPathPollTracker`, but lifecycle checks, timer ownership, blocking reads, thread transitions, and refresh side effects still live in `PopupWindow`.

## Goals

1. Move fresh Explorer path reads off the WPF Dispatcher onto an STA worker.
2. Guarantee at most one fresh path read is in flight for the active monitoring session.
3. Ignore results from a stopped, replaced, invalid, or no-longer-foreground Explorer session.
4. Remove the duplicate fresh read caused by restarting the monitor after a path change.
5. Give Shell enumeration, Explorer path resolution, monitoring state, and Popup UI coordination distinct classes and files.
6. Preserve the current user-visible synchronization behavior and the 600ms reliability fallback during this phase.
7. Establish an interface boundary where a verified navigation event can later request an immediate read without becoming the sole source of truth.

## Non-Goals

- Removing polling before an event source has passed a Windows 11 multi-window and multi-tab compatibility matrix.
- Changing FileJump candidate ranking, file-dialog navigation, picker layout, or auto-sync policy.
- Supporting new third-party file managers in this phase.
- Cancelling a COM call already executing in another apartment. Stale results are invalidated instead.
- Claiming parity with Quicker internals; its public material does not provide enough implementation detail for that comparison.

## Architecture

### `ExplorerShellWindowCatalog`

Owns creation and enumeration of `Shell.Application.Windows`, conversion of COM window objects into immutable `(reportedHwnd, path)` entries, the existing 15-second/60-second cache policy, enumeration locking, and deterministic COM release.

It does not know about WPF, picker state, polling intervals, or UI Automation.

Proposed location:

`src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/ExplorerShellWindowCatalog.cs`

### `ExplorerWindowPathResolver`

Resolves one Explorer frame HWND to its current path. It consumes entries from `ExplorerShellWindowCatalog`, scores HWND matches, optionally reads the visible path through the existing UIA adapter, and applies the COM/UIA merge policy.

It exposes cached and fresh reads through explicit options rather than a boolean whose meaning is hidden at call sites. The existing `FileManagerPathCollector` remains a compatibility facade and delegates Explorer-specific work to this resolver while other file-manager collection remains unchanged.

Proposed location:

`src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/ExplorerWindowPathResolver.cs`

### `ExplorerPathPollSession`

Owns only deterministic state:

- session generation;
- target Explorer HWND;
- last observed path and whether an initial observation exists;
- whether a read is currently in flight;
- stopped/active state.

It decides whether a read may start and whether a completed result belongs to the current session. It is independent of WPF, COM, threads, and timers.

Proposed location:

`src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollSession.cs`

This replaces `ExplorerPathPollTracker`; the old filename would understate its concurrency and generation responsibilities.

### `ExplorerPathPollCoordinator`

Owns the repeating timer, STA worker creation, single-flight enforcement, session invalidation, foreground/window checks, and UI dispatch of changed paths.

Its public lifecycle is:

```csharp
void Start(IntPtr explorerHwnd);
void Stop();
void RequestRead(ExplorerPathReadTrigger trigger);
```

`Start` invalidates any prior session, validates the target, starts the timer, and requests a background baseline read. The first successful observation establishes the baseline without reporting a path change because the foreground transition already starts a full candidate refresh.

`RequestRead` performs cheap UI-thread eligibility checks, then asks the session for a read lease. If another read is active, the signal is coalesced and no worker is created. The worker performs the fresh resolver call in STA and posts its result back to the UI dispatcher. Completion is accepted only if the lease generation and target still match the current session.

`Stop` stops the timer and invalidates the session immediately. An already-running COM call may finish, but its result cannot refresh UI or re-arm the monitor.

Proposed location:

`src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollCoordinator.cs`

### `PopupWindow` adapter

`PopupWindow.FileJumpExternalRefresh.cs` retains only Popup-specific responsibilities:

- determine whether a picker exists and which dialog it belongs to;
- request candidate collection and apply candidate results;
- start/stop the coordinator on foreground and picker lifecycle changes;
- handle the coordinator's changed-path callback by refreshing candidates.

The changed-path callback must not call `Start` again. This removes the current second fresh read and preserves the same monitoring session across navigation.

## Threading and COM Rules

- Timer callbacks and lifecycle entry points run on the WPF Dispatcher and may perform only cheap HWND/state checks.
- Every fresh resolver call runs on a background thread whose apartment state is set to STA before start.
- At most one resolver call is active per coordinator. Timer ticks arriving during that call are coalesced, not queued into concurrent work.
- A generation-bearing read lease is captured before the worker starts. UI completion must validate that lease before mutating the session or picker.
- All COM objects are created, consumed, and released inside the worker apartment that performs the read.
- Exceptions from Shell COM or UIA produce an unavailable observation and are logged only under the existing bounded/slow diagnostic policy; they do not terminate monitoring.
- Dispatcher shutdown or callback rejection is treated as a stopped session.

## Polling and Event Strategy

Phase 1 keeps a 600ms repeating fallback so compatibility is not traded for an unverified optimization. The coordinator's `RequestRead(trigger)` boundary allows a future event source to request an immediate read while reusing the same single-flight and stale-result rules.

An event source is eligible for a later phase only after an empirical probe proves which Explorer versions and tab scenarios it covers:

- `DWebBrowserEvents2.NavigateComplete2` is a candidate Shell/WebBrowser navigation hint, but its documentation predates modern tabbed Explorer.
- `SHChangeNotifyRegister` reports file-system or Shell content changes and is not a direct current-view navigation contract.
- WinEvent/UIA property changes are hints emitted by accessibility providers, not authoritative folder-path results.

Therefore events may accelerate reads, but the resolver remains authoritative and polling remains the fallback until measured evidence supports adaptive backoff or removal.

## Data Flow

```text
foreground enters Explorer while picker is open
  -> PopupWindow starts candidate refresh
  -> ExplorerPathPollCoordinator.Start(hwnd)
       -> timer starts
       -> background STA baseline read

timer or future event hint
  -> RequestRead(trigger)
       -> session grants one generation-bound read lease
       -> background STA resolver read
       -> Dispatcher completion
            -> reject stale/invalid/not-foreground result
            -> unchanged: update bookkeeping only
            -> changed: notify PopupWindow once
                 -> refresh candidates without restarting monitor
```

## Failure Semantics

- Zero/invalid HWND at start: coordinator remains stopped.
- Picker closes, target loses foreground, or target HWND becomes invalid: coordinator stops and invalidates outstanding work.
- Resolver returns null/unavailable: retain the previous known path and wait for the next signal; do not report a transition to an empty path.
- Resolver returns the same path with different casing: treat it as unchanged.
- Resolver finishes after a new target starts: discard by generation and target identity.
- Candidate refresh fails after a valid path change: monitoring continues; a later change may retry refresh.

## Test Strategy

### Pure session tests

- start creates a new generation and target;
- only one read lease can exist at a time;
- stop invalidates an outstanding lease;
- replacing the target rejects the old completion;
- the first valid observation establishes a baseline;
- same/case-only paths do not notify;
- a changed path notifies exactly once;
- unavailable observations retain the last valid path.

### Coordinator tests

- timer uses 600ms;
- initial and periodic reads are scheduled through the worker abstraction, never executed inline;
- an in-flight read prevents a second worker;
- invalid window, closed picker, foreground mismatch, and explicit stop invalidate completion;
- accepted changed completion dispatches one callback and does not restart the timer;
- production worker executes the resolver delegate in STA.

### Resolver regression tests

- exact HWND and parent/root matching preserve current scores;
- cache freshness and stale-cache options preserve existing behavior;
- COM/UIA merge policy preserves equivalent, descendant, and drive-root cases;
- COM enumeration objects are released on success and exceptions where test seams permit observation.

### Product verification

- focused FileJump tests;
- complete `ClipboardX.Tests` Release suite;
- Full, ClipboardOnly, and FileJumpOnly Release builds;
- complete solution Release build;
- manual Explorer single-window and Windows 11 multi-tab navigation while the picker is open;
- verify UI remains responsive when a resolver test seam deliberately blocks longer than 600ms;
- verify closing the picker during a blocked read cannot refresh it later.

## Acceptance Criteria

1. No fresh Explorer COM/UIA path read is initiated synchronously from the WPF Dispatcher.
2. At most one fresh read is in flight, including when a read exceeds 600ms.
3. Late results cannot update a stopped/replaced picker session.
4. One observed path change causes at most one candidate refresh and does not restart the monitor.
5. `PopupWindow.FileJumpExternalRefresh.cs` contains no timer implementation, COM/UIA path read, or poll state machine.
6. Explorer Shell enumeration/cache code no longer lives in the broad `FileManagerPathCollector` partial class.
7. Existing FileJump behavior and all build variants remain green.

## Alternatives Considered

### Background polling only

This fixes UI blocking with the lowest compatibility risk, but it leaves no explicit boundary for event acceleration. The selected design keeps polling as phase-1 behavior while exposing a trigger API that does not duplicate concurrency logic.

### Pure event-driven navigation

This has the lowest theoretical idle cost, but no inspected Microsoft contract proves complete delivery for arbitrary external Windows 11 Explorer tabs. It is rejected as the sole mechanism until runtime evidence demonstrates sufficient coverage.

### Increase the interval

This reduces average read frequency but directly worsens picker synchronization latency and does not remove UI-thread blocking or overlapping-work risk. It is not an architectural fix.

### Reuse the 15-second general Shell cache

This defeats same-window navigation detection and is rejected. The monitor requires a fresh authoritative read; the optimization belongs in scheduling and event hints, not stale data.
