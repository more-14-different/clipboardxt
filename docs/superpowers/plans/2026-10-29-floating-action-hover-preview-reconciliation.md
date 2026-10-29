# Floating Action Hover Preview Reconciliation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Restore second-level action menus following a hovered first-level preview after cached menu rows are rebuilt, without removing row reuse or adding ongoing pointer work.

**Architecture:** Reconcile hover inside `FloatingActionMenuController.Rebuild`, using the row list already traversed to rebuild navigation. Route at most one hovered row through the existing `HandleItemHover` behavior after rebuild state is complete.

**Tech Stack:** C# 12, .NET 8, WPF, xUnit

**Spec:** `docs/superpowers/specs/2026-10-29-floating-action-hover-preview-reconciliation-design.md`

## Global Constraints

- Keep the row cache introduced by `b7253e6`.
- Do not add layout passes, visual-tree hit testing, timers, or continuous mouse tracking.
- Implement once in the shared floating action controller so every primary panel inherits the behavior.
- Preserve keyboard ownership and dismissal semantics.

## Review Focus

- Passive menu rebuild with a hovered cached row restores preview without activating keyboard navigation: covered by Task 1 regression test.
- Active keyboard navigation with a hovered row moves the active cursor through existing semantics: covered by Task 1 regression test.
- Rebuild with no hovered row retains existing clear behavior: covered by Task 1 regression test.
- Disabled hovered rows must not become preview targets: covered by Task 1 regression test.
- Multiple hovered rows caused by transient WPF state reconcile deterministically to the first enabled navigation row: covered by Task 1 regression test.

---

### Task 1: Reconcile Cached Hover During Menu Rebuild

**Files:**
- Modify: `src/ClipboardX.Windows/Presentation/Shared/FloatingActionMenuController.cs`
- Modify: `tests/ClipboardX.Tests/Navigation/FloatingActionMenuControllerTests.cs`

**Interfaces:**
- Consumes: `FloatingActionMenuController.Rebuild(IEnumerable<ActionRowItem>)` and existing `HandleItemHover(int)`.
- Produces: rebuild-time hover reconciliation with no new public production API.

- [x] **Step 1: Write failing controller tests**

Add tests proving that rebuild reconciliation restores the submenu/preview for an already-hovered reusable row, remains passive when navigation was passive, respects active navigation, ignores disabled rows, and chooses the first enabled hovered row deterministically. Use a test seam limited to supplying the row-hover predicate if WPF's read-only `IsMouseOver` cannot be set reliably in a unit test.

- [x] **Step 2: Run the focused regression test and verify RED**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --filter "FullyQualifiedName~FloatingActionMenuControllerTests" --verbosity minimal`

Expected: FAIL because `Rebuild` clears the passive preview/submenu and does not reconcile a row already under the pointer.

- [x] **Step 3: Implement minimal shared reconciliation**

In `FloatingActionMenuController.Rebuild`, capture the first enabled hovered row/index while performing the existing navigator population loop. After existing rebuild state handling, call `HandleItemHover(index)` once when a hovered row exists. Keep the default runtime predicate as `row.IsMouseOver`; any test seam must remain internal and allocation-free on the runtime path.

- [x] **Step 4: Run focused navigation tests and verify GREEN**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --filter "FullyQualifiedName~FloatingActionMenuViewTests|FullyQualifiedName~FloatingActionMenuControllerTests|FullyQualifiedName~FloatingSubMenuNavigationTests" --verbosity minimal`

Expected: PASS.

- [x] **Step 5: Run the complete repository test suite**

Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj --no-restore --verbosity minimal`

Expected: PASS with zero failed tests.

- [x] **Step 6: Review the diff and repository state**

Run: `git diff --check`; inspect `git diff` and `git status --short`.

Expected: only the approved design, plan, controller, and regression-test changes are present; no whitespace errors.
