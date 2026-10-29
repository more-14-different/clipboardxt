# Floating Action Hover Preview Interactive Verification Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add dedicated hover state-transition regressions, prove cached-row reinsertion with the real OS pointer, and launch the Debug build for human testing.

**Architecture:** Keep deterministic controller transitions in the ordinary xUnit suite. Isolate global-cursor/WPF-HWND behavior in an environment-gated interactive test that uses the public view API and always restores desktop state.

**Tech Stack:** C# 12, .NET 8, WPF, xUnit, Win32 `GetCursorPos`/`SetCursorPos`, PowerShell 7

**Spec:** `docs/superpowers/specs/2026-10-29-floating-action-hover-preview-interactive-verification-design.md`

## Global Constraints

- Do not alter production behavior unless a new test exposes a defect.
- The ordinary test suite must never move the OS cursor.
- The interactive test must restore the cursor and close all windows/popups in `finally`.
- Keep the row cache and the O(n), allocation-free production reconciliation path.
- Relaunch through the repository's default Debug workflow only.

## Review Focus

- Consecutive rebuilds of one cached hovered row must retain passive preview and submenu: covered by Task 1.
- Transition from an existing hover preview to no hover must clear preview and close submenu: covered by Task 1.
- Actual cached row reinsertion must preserve row identity and reconcile real WPF `IsMouseOver`: covered by Task 2.
- Interactive-test cleanup after assertion failure must restore cursor and close HWNDs: covered by Task 2 structure and `finally`.
- Default test discovery must skip global cursor mutation: covered by Task 2's environment-gated fact and a default focused run.

---

### Task 1: Deterministic State Transitions

**Files:**
- Modify: `tests/ClipboardX.Tests/Navigation/FloatingActionMenuControllerTests.cs`

**Interfaces:**
- Consumes: internal `FloatingActionMenuController.Rebuild(items, isMouseOverOverride)`.
- Produces: permanent tests for repeated-hover and hover-to-no-hover transitions.

- [x] **Step 1: Add the two controller tests**

Add `Rebuild_SameHoveredCachedRowTwice_KeepsPassivePreviewAndSubMenu` and `Rebuild_HoveredRowThenNoHover_ClearsPassivePreviewAndSubMenu`. Assert navigation ownership, selected row preview, controller submenu state, and show/close callback state.

- [x] **Step 2: Prove the regressions by mutation**

Temporarily bypass rebuild-time `HandleItemHover`, run only the two tests, and expect both to fail. Restore production source immediately and rerun; expect both to pass.

- [x] **Step 3: Run focused controller tests**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --filter "FullyQualifiedName~FloatingActionMenuControllerTests" --verbosity minimal`

Expected: all controller tests pass.

### Task 2: Opt-in Real Pointer Reinsertion Test

**Files:**
- Create: `tests/ClipboardX.Tests/Navigation/InteractiveUiFactAttribute.cs`
- Create: `tests/ClipboardX.Tests/Navigation/FloatingActionMenuPointerReinsertionInteractiveTests.cs`

**Interfaces:**
- Consumes: public `FloatingActionMenuView.SetItems`, stable item IDs, WPF `Border.IsMouseOver`, and Win32 cursor APIs.
- Produces: an opt-in test selected by `CLIPBOARDX_RUN_INTERACTIVE_UI_TESTS=1`.

- [x] **Step 1: Add the environment-gated fact and STA desktop test**

Show a dedicated placement window and popup, move the OS pointer to the cached submenu row, wait through Dispatcher pumping, call `SetItems` with the same stable ID, and assert the same row remains hovered with preview/submenu restored. Always restore cursor and close WPF surfaces in `finally`.

- [x] **Step 2: Verify default discovery is side-effect free**

Run the interactive test filter without the environment variable.

Expected: one skipped test and no cursor movement.

- [x] **Step 3: Run the real OS-pointer path**

Run with `CLIPBOARDX_RUN_INTERACTIVE_UI_TESTS=1` and the interactive test filter.

Expected: the visible WPF pointer-reinsertion test passes.

- [x] **Step 4: Run focused navigation tests**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --filter "FullyQualifiedName~FloatingActionMenuViewTests|FullyQualifiedName~FloatingActionMenuControllerTests|FullyQualifiedName~FloatingSubMenuNavigationTests" --verbosity minimal`

Expected: all focused tests pass; the opt-in test remains excluded by its class name/filter.

### Task 3: Full Verification and Debug Handoff

**Files:**
- No source files.

**Interfaces:**
- Consumes: repository test project and `tools\ClipboardX.RebuildReboot.ps1`.
- Produces: complete suite evidence and a running Debug executable for human testing.

- [x] **Step 1: Run the complete test suite**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --verbosity minimal`

Expected: zero failures; the interactive test is skipped by default.

- [x] **Step 2: Validate the diff**

Run `git diff --check`, inspect `git diff`, and confirm only plan/test changes unless a proven production defect required a fix.

- [ ] **Step 3: Rebuild and relaunch Debug**

Run: `pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File tools\ClipboardX.RebuildReboot.ps1`

Expected: Debug build succeeds and the running primary process path is `src\ClipboardX.Windows\bin\Debug\<TFM>\ClipboardX.exe`.

- [ ] **Step 4: Commit, push, and verify branch parity**

Commit the verified changes, run `git swap auto`, push the feature branch, and confirm local/remote commit IDs match.
