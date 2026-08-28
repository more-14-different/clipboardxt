# Explorer Navigation Hints Implementation Plan

**Goal:** accelerate same-HWND Explorer navigation detection through best-effort events and collect bounded evidence before changing the 600ms fallback.

**Spec:** `docs/superpowers/specs/2026-08-28-explorer-navigation-hints-design.md`

## Task 1: Add deterministic bounded poll telemetry

- [x] Add `ExplorerPathPollTelemetry` plus percentile/count tests.
- [x] Carry the physical read trigger and elapsed time through coordinator completion.
- [x] Preserve the highest-value pending trigger (`NavigationHint` over `Timer`) while busy.
- [x] Inject a snapshot callback; production logs one aggregate line per batch/session.

## Task 2: Add the scoped Explorer WinEvent hint source

- [x] Add WinEvent constants for name/value changes.
- [x] Add an injectable `ExplorerNavigationWinEventHintSource` and unit tests for hook lifecycle, target admission, burst coalescing, replacement and disposal.
- [x] Keep callbacks free of COM/UIA and UI mutation.

## Task 3: Integrate through the existing Popup monitoring boundary

- [x] Start/stop/dispose the hint source with the poll coordinator.
- [x] Route accepted hints only to `RequestRead(NavigationHint)`.
- [x] Extend structure tests to guard ownership and prevent direct fresh reads in the event adapter.

## Task 4: Document and verify

- [x] Update `Performance-Tuning-Backlog.md` with the implemented boundary and remaining interactive measurement.
- [x] Run focused tests, the complete test assembly, three product builds, and serial solution rebuild.
- [x] Record manual event coverage as pending unless observed interactively.

Manual Windows 11 single-window/multi-tab event coverage: not run; requires human verification.

## Verification Results (2026-08-28)

- Focused ExplorerPath/WinEvent/Popup monitoring tests: 30 passed, 0 failed, 0 skipped.
- Complete `ClipboardX.Tests`: 906 passed, 0 failed, 0 skipped.
- Full Release: 0 warnings, 0 errors; output `ClipboardX.dll`.
- ClipboardOnly Release: 0 warnings, 0 errors; output `ClipboardX-clipboard.dll`.
- FileJumpOnly Release: 0 warnings, 0 errors; output `ClipboardX-filejump.dll`.
- Serial solution Release rebuild (`-t:Rebuild -m:1 -p:UseSharedCompilation=false -nodeReuse:false`): 0 warnings, 0 errors.
- Hint adapter direct COM/UIA/path-read search: no matches.
- `git diff --check`: clean before commit.
