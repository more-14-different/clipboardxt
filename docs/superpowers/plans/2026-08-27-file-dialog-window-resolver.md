# File Dialog Window Resolver Implementation Plan

**Goal:** Move file-dialog ancestor/root/popup resolution out of
`FileDialogJumpHelper.Detection.cs` without changing classification behavior or
call sites.

**Spec:** `docs/superpowers/specs/2026-08-27-file-dialog-window-resolver-design.md`

## Task 1: Synthetic Topology Contract

- [x] Add `FileDialogWindowResolverTests` with deterministic HWND delegates.
- [x] Verify red because `FileDialogWindowResolver` does not exist.
- [x] Implement the resolver in `Features/FileJump/DialogDetection/`.
- [x] Verify direct, parent, popup, invalid, cycle-limit, quick-filter and
  no-expensive-classification behavior.

## Task 2: Static Facade Integration

- [x] Add one static resolver instance to `FileDialogJumpHelper.Detection.cs`.
- [x] Replace the two existing topology method bodies with delegation.
- [x] Confirm the public static signatures and all call sites are unchanged.
- [x] Confirm the helper no longer contains parent/root/popup traversal loops.

## Task 3: Verification and Delivery

- [x] Run FileDialog/FileJump-focused tests.
- [x] Run the complete test suite with ClipboardX stopped.
- [x] Run Full, ClipboardOnly, FileJumpOnly, and solution Release builds
  serially with zero warnings/errors.
- [x] Run `git diff --check`, inspect the final diff, commit, and push
  `origin/main` serially.
- [x] Keep the interactive Shell-dialog matrix explicitly pending.

Final evidence: FileDialog/FileJump-focused tests passed 148/148, the complete
suite passed 799/799 after the running ClipboardX process released its fixed
named pipes, and all four Release build variants completed with zero warnings
and zero errors.
