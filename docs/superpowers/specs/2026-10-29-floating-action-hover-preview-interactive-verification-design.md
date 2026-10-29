# Floating Action Hover Preview Interactive Verification Design

## Intent

Strengthen the hover-reconciliation regression coverage with the two state transitions left open by review, then verify the original WPF failure mode with a real desktop pointer and a cached row removed from and reinserted into the visual tree.

## Goals

- Prove repeated rebuilds of the same hovered cached row keep passive preview and submenu state.
- Prove a later rebuild with no hovered row clears an existing passive preview and closes its submenu.
- Exercise the public `FloatingActionMenuView.SetItems` path with a real WPF popup, a real HWND, the OS cursor, and the same cached `Border` instance across reinsertion.
- Prove the actual second-level popup position follows different hovered rows, including near the work-area bottom.
- Run the interactive check explicitly in this task without moving the cursor during ordinary test runs.
- Rebuild and relaunch the normal Debug runtime for human verification.

## Non-goals

- Do not add production polling, timers, layout passes, hit testing, synthetic hover state, or panel-specific logic.
- Do not make an OS-pointer test part of the default test suite; foreground desktop state is inherently unsuitable for unattended CI.
- Do not change the feature implementation unless the new tests expose a defect.

## Design

The controller test file gains two deterministic tests using the existing internal hover-predicate seam. One performs two consecutive rebuilds with the same row reported hovered and asserts passive preview/submenu state after each rebuild. The other establishes a hovered submenu preview, rebuilds with no row hovered, and asserts that selection preview and submenu state are cleared.

A separate interactive test owns a dedicated STA thread and visible WPF `Window`/`Popup`. It saves the OS cursor position, opens the action menu, moves the cursor into a stable row through `SetCursorPos`, waits by pumping the Dispatcher until WPF reports `IsMouseOver`, calls `SetItems` again with the same stable item ID, and asserts row identity, hover, preview, and submenu state. Cleanup closes all WPF surfaces and restores the cursor in `finally`.

When top-aligning a submenu to a lower parent row would cross the work-area bottom, placement bottom-aligns the submenu with that row instead of clamping every lower row to one shared screen Y. This keeps the submenu on-screen while preserving a distinct visual anchor for each hovered item.

The interactive fact is discovered as skipped unless `CLIPBOARDX_RUN_INTERACTIVE_UI_TESTS=1`. This task runs it with that variable enabled. Ordinary focused and full-suite runs therefore remain deterministic and do not take control of the user's pointer.

## Verification

- Mutation-check the two new controller tests by temporarily disabling rebuild-time reconciliation: both must fail, then pass again after restoration.
- Run focused controller/view tests.
- Run the opt-in interactive test on the active desktop and confirm it passes using actual `Border.IsMouseOver` rather than the test predicate.
- Run the complete test project.
- Run `tools\ClipboardX.RebuildReboot.ps1` with its default Debug configuration and confirm the launched primary executable path.
