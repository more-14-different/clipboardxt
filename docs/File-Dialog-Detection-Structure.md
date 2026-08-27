# File Dialog Detection Structure

> Last updated: 2026-08-27

File-dialog detection keeps the established `FileDialogJumpHelper` static API,
but HWND topology is no longer mixed with classification policy.

## Dependency Direction

```text
foreground/focus callers
          |
          v
FileDialogJumpHelper facade
       /             \
      v               v
classification     window resolver
policy + Win32      (HWND topology)
      |               |
      v               v
WPS/IDM/title/     parent/root/popup/class
custom rules          Win32 delegates
```

## Responsibilities

- `FileDialogJumpHelper.Detection.cs` remains the compatibility facade and owns
  current WPS, IDM, title, descendant-class, process and custom-rule decisions.
- `DialogDetection/FileDialogWindowResolver.cs` owns the bounded parent walk,
  root/popup fallback and cheap `#32770` foreground-hook filter. It receives full
  classification as a predicate rather than depending on classification rules.
- `FileDialogClassSummary` remains the presentation-independent descendant-class
  accumulator and priority policy.

## Preserved Runtime Contract

- full resolution checks at most 64 parent nodes;
- quick filtering checks at most 14 parent nodes and never performs full dialog
  classification or descendant enumeration;
- root and active-popup fallback order is unchanged;
- WPS custom dialogs, IDM exclusion, localized title heuristics and custom rules
  are unchanged;
- all existing static call sites continue using `FileDialogJumpHelper`.

## Verification

Synthetic HWND tests cover direct/parent/popup resolution, invalid input, cyclic
parent limits, quick parent/popup matches, the 14-node limit and isolation from
the expensive classification callback.

The interactive standard/WPS/x86/elevated Shell-dialog matrix remains manual and
is tracked in `Manual-Smoke-Test.md`.

## Next Boundary

The next safe Detection step is a pure classification policy for localized
titles, WPS executable/window signals and IDM exclusions. Win32 process/window
inspection should remain in a thin orchestrator. Picker `RefreshNavigation`
remains independent and should not be mixed into that change.
