# Picker Refresh/Navigation Coordination Implementation Plan

**Spec:** `docs/superpowers/specs/2026-08-27-picker-refresh-navigation-coordination-design.md`

## Task 1: Commit Intent

- [x] Add failing tests for four intent kinds, target-mode precedence and path selection.
- [x] Implement `FileJumpCommitIntentResolver` and immutable intent model.
- [x] Integrate intent dispatch while preserving validation and side effects.

## Task 2: Async Dialog Navigation

- [x] Add failing worker/coordinator tests for failure/fallback/latest/dedup/invalidation.
- [x] Implement the synchronous worker and asynchronous latest-wins coordinator.
- [x] Replace generation/path/tick fields and inline STA function in the window.
- [x] Invalidate navigation on close and non-navigation commits.

## Task 3: External Refresh Coordination

- [x] Move the shared one-shot timer beside FileJump services.
- [x] Add failing tests for latest replacement, idle supersession, move deferral and cancel.
- [x] Implement coordinator and replace window pending/timer fields.
- [x] Cancel pending refresh on close.

## Task 4: Verification and Delivery

- [x] Update picker structure documentation.
- [x] Run focused and complete tests with ClipboardX stopped.
- [x] Run four Release build variants serially with zero warnings/errors.
- [x] Review diff/race/lifetime invariants.
- [ ] Keep interactive picker/Shell-dialog matrix pending.
