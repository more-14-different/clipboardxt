# File Dialog Classification Policy Implementation Plan

**Spec:** `docs/superpowers/specs/2026-08-27-file-dialog-classification-policy-design.md`

## Task 1: Pure Policy

- [x] Add failing `FileDialogClassificationPolicyTests` for title, WPS and IDM behavior.
- [x] Implement the Win32-free sealed policy.
- [x] Verify all policy tests pass.

## Task 2: Detection Integration

- [x] Add one policy instance to `FileDialogJumpHelper`.
- [x] Delegate existing title/WPS/IDM decisions without changing native query order.
- [x] Remove duplicated pure heuristic methods from `Detection.cs`.
- [x] Preserve the compatibility facade and classification signatures.

## Task 3: Verification and Delivery

- [x] Run FileDialog/FileJump-focused and complete tests with ClipboardX stopped.
- [x] Run Full, ClipboardOnly, FileJumpOnly and solution Release builds serially.
- [x] Update detection structure documentation and keep the manual matrix pending.
- [x] Run diff hygiene checks, commit and push `origin/main` serially.

Final evidence: FileDialog/FileJump-focused tests passed 172/172, the complete
suite passed 823/823, and all four Release builds completed with zero warnings
and zero errors. The interactive Shell-dialog matrix remains pending.
