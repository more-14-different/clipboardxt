# Explorer Navigation Hints and Poll Telemetry Design

**Status:** approved for bounded implementation

**Date:** 2026-08-28

## Context

`ExplorerPathPollCoordinator` already moves fresh Shell COM/UIA reads to one background STA worker, coalesces overlapping requests, rejects stale generations, and retains a 600ms reliability poll. It also exposes `ExplorerPathReadTrigger.NavigationHint`, but no event source currently calls it. Consequently every same-window navigation is discovered by polling, and there is no low-volume session evidence for deciding whether adaptive backoff is safe.

## Goals

1. Add a scoped WinEvent hint source that exists only while a FileJump picker monitors a foreground Explorer frame.
2. Treat accessibility events only as hints; the existing resolver remains authoritative and the 600ms timer remains the fallback.
3. Route hints through the existing coordinator so event and timer reads share single-flight, coalescing, generation and UI-admission rules.
4. Coalesce callback bursts before they reach the Dispatcher and reject callbacks from stopped or replaced targets.
5. Emit bounded poll telemetry: periodic or end-of-session aggregates, plus trigger/observation counts and read latency percentiles, without logging every 600ms read.

## Non-goals

- Removing or slowing the 600ms fallback in this phase.
- Claiming complete event coverage for every Windows 11 Explorer/tab version.
- Subscribing to Shell COM connection-point events or creating a second COM worker.
- Changing candidate collection, picker refresh semantics, desktop selection capture, or clipboard fallback behavior.

## Architecture

### `ExplorerNavigationWinEventHintSource`

The source installs process-scoped out-of-context WinEvent hooks for `EVENT_OBJECT_NAMECHANGE` and `EVENT_OBJECT_VALUECHANGE`. It retains the managed callback delegate, validates that an event HWND is the target frame or its descendant/root, rate-limits/coalesces callback bursts, and posts one generation-bound callback through an injected UI dispatcher. `Stop` unhooks both handles and invalidates already-posted callbacks; `Dispose` is terminal.

Hook installation failure is non-fatal. The coordinator's timer remains active.

### `ExplorerPathPollTelemetry`

The coordinator records UI-thread signal counts, coalesced signals, accepted observation kinds, and accepted physical-read elapsed time. The accumulator emits an immutable snapshot after a bounded batch and on session stop. Production composition writes one concise diagnostic line per snapshot. Rejected old-generation work does not pollute the replacement target's metrics.

### Popup composition

`StartExplorerPathMonitoring` starts both the coordinator and hint source for the same resolved Explorer frame. The hint callback invokes only `RequestRead(NavigationHint)`. `StopExplorerPathMonitoring` stops both; cleanup disposes both. No event callback performs COM/UIA work.

## Safety and robustness

- Event callbacks may arrive on non-UI threads and after unhook; generation validation makes them harmless.
- Event storms produce at most one queued Dispatcher callback at a time and are rate-limited.
- A timer signal and event signal while a physical read is active collapse into one pending read; a navigation hint is retained as the pending trigger when present.
- A target replacement invalidates the old hook generation and old read lease independently.
- If events are missing, noisy, or unsupported, existing polling behavior continues unchanged.

## Verification checklist

- Hint source installs exactly two process-scoped hooks and unhooks both.
- Outside-target events, wrong event types, stopped generations, and disposed sources do nothing.
- A callback burst posts at most one UI callback; a later accepted event can post again.
- Navigation hints use the same coordinator worker and are coalesced while busy.
- Telemetry is bounded, reports percentiles/counts, and does not emit per-read log lines.
- Existing polling/session/worker tests remain green.
- Complete test suite and Full/ClipboardOnly/FileJumpOnly/solution Release builds pass.
- Manual Windows 11 single-window/multi-tab event-hit coverage remains explicitly pending.
