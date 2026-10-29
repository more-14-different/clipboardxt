# Floating Action Hover Preview Reconciliation Design

## Intent

Restore the shared floating action menu behavior where a second-level menu follows both the keyboard-selected first-level action and the first-level action currently previewed by pointer hover. The behavior must apply to every primary panel that uses `FloatingActionMenuView` without undoing the row-cache performance work from `b7253e6`.

## Goals

- After a menu rebuild, preserve or restore the preview for the currently hovered reusable row.
- Reopen and reposition the corresponding second-level menu through the existing controller path.
- Keep explicit keyboard navigation authoritative when no row is hovered.
- Cover the cached-row rebuild regression with an automated test.

## Non-goals

- Do not change click, Enter, Escape, submenu-dismissal, or keyboard-ownership semantics.
- Do not add per-panel event handlers or panel-specific fixes.
- Do not remove the row cache, force layout, perform hit testing, or add continuous mouse tracking.

## Approaches

1. **Shared post-rebuild reconciliation (selected).** While rebuilding the controller's existing navigation list, remember the first enabled row whose `IsMouseOver` state is true. Once rebuild state is complete, route that index through the existing hover-preview method. This retains row reuse and adds only a comparison inside an iteration that already runs.
2. **Disable row reuse.** Recreating rows would make WPF raise `MouseEnter` again, but would discard the performance improvement and increase allocations.
3. **Track pointer movement in every primary panel.** This would duplicate behavior, add ongoing event traffic, and risk inconsistent panel semantics.

## Design

`FloatingActionMenuController.Rebuild` will reconcile an already-hovered row after its navigator has been repopulated. Passive menus will restore `IsSelectionPreview` and the matching submenu without taking keyboard ownership. Explicitly active menus will continue to move their active selection to the hovered row, matching existing `HandleItemHover` behavior. If no enabled row is hovered, rebuild retains the current keyboard path and existing clear/deactivate behavior.

The implementation stays in the shared controller, so clipboard actions, Explorer Quick Find actions, file-dialog picker actions, and future primary panels using the same view inherit it automatically. The reconciliation performs no additional tree traversal: it piggybacks on the current O(n) rebuild loop and invokes the existing highlight/submenu code at most once.

## Verification

- A regression test reuses the same row across a rebuild, marks it as hovered through the controller's testable reconciliation input, and proves the second-level menu follows it without activating keyboard navigation.
- Existing tests verify ordinary hover, active keyboard navigation, submenu navigation, and row reuse.
- Run the focused navigation tests, then the complete repository test suite.
