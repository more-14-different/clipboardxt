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
     /          |          \
    v           v           v
Win32 signal  pure policy  window resolver
collection    decisions    (HWND topology)
    |           |           |
    v           v           v
process/class  WPS/IDM/    parent/root/popup/class
/owner/tree    titles       Win32 delegates
```

## Responsibilities

- `FileDialogJumpHelper.Detection.cs` remains the compatibility facade and thin
  Win32 coordinator. It lazily reads process, class, title, owner and descendant
  signals, and still consults custom rules through `IsLikelyFileDialog`.
- `DialogDetection/FileDialogClassificationPolicy.cs` owns known negative and
  Open/Save/Browse titles, WPS executable/window combinations and the IDM
  ownerless-shell exclusion. It has no HWND, process, WPF or custom-rule access.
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
- WPS owner state remains lazily evaluated only for the empty-title Qt fallback,
  and non-IDM processes do not incur an owner query;
- all existing static call sites continue using `FileDialogJumpHelper`.

## Verification

Synthetic HWND tests cover direct/parent/popup resolution, invalid input, cyclic
parent limits, quick parent/popup matches, the 14-node limit and isolation from
the expensive classification callback. Pure policy tests cover localized title
acceptance/exclusion, all established WPS executable families, WPS class/title/
owner branches, lazy owner evaluation and IDM shell exclusion.

The interactive standard/WPS/x86/elevated Shell-dialog matrix remains manual and
is tracked in `Manual-Smoke-Test.md`.

## Next Boundary

The topology and pure policy boundaries are complete. A later Detection change
may extract process/window signal collection only if it gains a real lifecycle or
test seam; further splitting now would mostly create forwarding types. Picker
`RefreshNavigation` is the next stronger class boundary.
