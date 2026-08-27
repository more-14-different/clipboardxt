# File Dialog Window Resolver Design

## Context

`FileDialogJumpHelper.Detection.cs` currently combines dialog classification
policy, Win32 process/title/class inspection, descendant enumeration, ancestor
resolution, and the lightweight foreground-hook filter. The next incremental
class boundary separates HWND topology from classification without changing the
existing static facade or any WPS/IDM/title heuristic.

The Shell-dialog interactive matrix remains manual because this repository has
no deterministic GUI harness that can assert navigation, responsiveness, or
sound behavior. `docs/Manual-Smoke-Test.md` remains the authoritative checklist.

## Selected Boundary

Add an internal sealed `FileDialogWindowResolver` under
`Features/FileJump/DialogDetection/`.

It owns two operations:

- resolve a window, one of its first 64 parents, its root, or the root's active
  popup to the first HWND accepted by an injected `isLikelyFileDialog` predicate;
- perform the existing cheap 14-parent plus root-popup `#32770` filter without
  calling the expensive classification predicate.

The resolver receives delegates for window validity, parent/root/popup lookup,
class-name lookup, and full dialog likelihood. Production defaults use the
existing Win32 calls. Synthetic tests supply a deterministic HWND graph.

`FileDialogJumpHelper` keeps these signatures unchanged:

```csharp
public static IntPtr ResolveFileDialogHwndFromWindowOrAncestor(IntPtr start);
public static bool QuickMayBeUnderFileDialog(IntPtr hwnd);
public static bool IsLikelyFileDialog(IntPtr hwnd);
```

The first two delegate to one static resolver instance. `IsLikelyFileDialog`
remains the classification callback and continues to include custom dialog
rules.

## Preserved Behavior

- zero or invalid HWND returns zero/false;
- the full resolver checks at most 64 parent-chain nodes;
- the quick filter checks at most 14 parent-chain nodes;
- popup lookup uses `GA_ROOT` and `GetLastActivePopup` exactly as before;
- popup candidates must be non-zero, different from their owner, and valid;
- quick filtering compares only `#32770` with ordinal semantics and never walks
  a descendant tree or invokes custom-rule matching;
- WPS, IDM, title, descendant-class and custom-rule classification do not move
  in this phase.

## Tests and Verification

Synthetic tests cover direct match, parent match, root-popup match, invalid
input, bounded cyclic parents, quick parent detection, quick popup detection,
the 14-parent limit, and proof that quick filtering never calls the full
classification predicate.

After focused tests, run the complete test suite and the Full,
ClipboardOnly, FileJumpOnly, and solution Release builds serially. The manual
Shell-dialog matrix remains pending unless a human executes it.

## Deferred Follow-up

After this boundary is stable, extract pure title/WPS/IDM classification policy
and then the Win32 classification orchestrator. Picker `RefreshNavigation`
remains the subsequent independent boundary.
