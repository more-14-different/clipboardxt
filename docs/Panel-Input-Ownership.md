# Panel input ownership

ClipboardX panels are `WS_EX_NOACTIVATE` overlays, so the Windows foreground
window is not a reliable indication of which panel should receive keystrokes.
Input ownership is therefore explicit and directional.

## ClipboardX panel priority

| Existing panel | Later panel request | Result |
| --- | --- | --- |
| Ctrl+G file-jump picker | Clipboard history | Allowed; clipboard opens above it and selected text is inserted directly into the Ctrl+G search editor. |
| Explorer current-folder quick find | Clipboard history | Allowed; clipboard opens above it and selected text is inserted directly into the quick-find search editor. |
| Explorer current-folder quick find | Copy To or Move To | Allowed; the selected quick-find paths become the transfer sources and the target-folder picker owns input above quick find. |
| Ctrl+G file-jump picker | Copy To or Move To | Allowed for navigation pickers; the selected folder paths are retained, Ctrl+G remains visible underneath, and the target-folder picker temporarily owns input above it. Target-folder mode does not recursively open another transfer picker. |
| Ctrl+G file-jump picker | Explorer current-folder quick find | Allowed for one selected folder; Quick Find opens above Ctrl+G with that folder as its scoped root. Ctrl+G remains visible and dormant until Quick Find closes. |
| Clipboard history | Ctrl+G, Copy To, Move To, or quick find | Blocked; the clipboard panel keeps input ownership. |
| Explorer current-folder quick find | Ctrl+G | Blocked; a peer navigation picker cannot replace the active quick-find session. |

## Common cascade contract

Pending, active, and sequential input routes use the same stable
`PanelInputOwner` identities. Every low-level keyboard hook applies this order:

1. An explicitly registered later overlay owns input.
2. The top sequential child lease owns input while its parent context remains current.
3. A formal standalone panel owner handles its own editor and commands.
4. A bounded pending owner may buffer printable input only while no child covers it.
5. Explorer printable-input probing runs only when no panel owner exists.

Opening a sequential child revokes any stale pending lease for its parent before
publishing the child lease. Generic “some ClipboardX panel is open” predicates
are fallback blockers and must never run before an explicit child lease; the
dormant parent is itself included in those generic predicates. All hooks query
the shared cascade stack, so hook installation order cannot give a covered
parent or its pending buffer ownership over the current child.

The common lifecycle template covers ownership, not domain actions. Opening a
child pushes a named parent/child lease and makes the parent dormant. Cancel,
successful activation, and failure all first hide or close the child and then
dispose exactly that lease; disposing restores the next parent in LIFO order.
The child may perform navigation, transfer, paste, or another domain-specific
action only after detaching its captured result from the panel session. No
panel may wake a parent directly or maintain a second “covered” boolean beside
the cascade stack.

Virtual panel editors must also reconcile character translation with the same
authoritative modifier state used by their hook router. `GetKeyboardState` on a
low-level-hook thread can retain Ctrl or Alt from a swallowed registered
hotkey even after the physical keys are released. Before `ToUnicode`, Quick
Find overwrites every Ctrl, Alt, Shift, and Windows family high bit with its
reconciled latch/physical state while preserving toggle bits. Otherwise normal
letters after `Ctrl+Alt+L` become control codes such as `U+0018` (`Ctrl+X`),
which looks like a dead editor and can persist until the process restarts.

Hotkey-driven panels publish a short process-wide pending input owner before
doing filter refresh, candidate collection, picker delay, layout, or `Show()`.
The lease is bounded to two seconds and to the foreground window that initiated
the panel request. The shared low-level hook consumes only ordinary physical
typing that translates to printable text, buffers those characters, and
consumes their matching key releases. Function keys, private launcher carriers,
untranslatable input, modified chords, and input after a foreground change pass
through. Once the clipboard or file-jump/target-folder panel has installed its
formal keyboard owner, the pending buffer is transferred to that panel's search
editor. Failed, rejected, closed, foreground-switched, and timed-out opens
revoke the pending owner instead of leaving a stale input guard.

The quick-find low-level hook recognizes configured panel hotkeys before
ordinary character translation. It also observes popup-opening, candidate
collection, delayed picker-opening, and Explorer transfer-intent states. This
closes the interval between the registered hotkey key-down and the later WPF
window becoming visible, where the first character previously could leak into
quick find. When Quick Find starts Copy To or Move To, it publishes the target
picker overlay before the pending-input lease so the underlying session stays
visible and dormant throughout the opening gap.

Quick Find and Ctrl+G both use extended list selection. Ctrl/Shift+click and
Shift+list navigation form the selection; Copy To and Move To resolve selected
paths in visible-list order and discard duplicates. Right-clicking an already
selected row preserves the group. A Ctrl+G navigation picker and its
target-folder child use separate window slots. The parent remains visible with
native keyboard/mouse hooks suspended; closing the child restores those hooks
and the original selection. The child inherits Ctrl+G's captured external
interaction HWND rather than the briefly activated picker HWND. Standalone
pickers are not treated as destroyed file-dialog owners merely because their
owner handle is intentionally zero.

Sequential child panels hold an input lease over their immediate parent. Each
lease keeps the parent visible but dormant and is released only after the child
is hidden or closed. The leases are coordinated by an explicit stack: only its
top lease may route input, and an out-of-order release cannot wake a covered
parent. Chained children therefore restore ownership in last-in, first-out
order: closing a target-folder picker restores Quick Find, and closing Quick
Find then restores the original Ctrl+G picker.
Because these overlays use `WS_EX_NOACTIVATE`, Windows may still report the
dormant parent as the real foreground window. The child therefore records its
lease and asks the parent to validate its live external interaction context.
The WinEvent foreground snapshot remains a fallback for standalone Quick Find,
not the authority for a sequential child. Switching to an unrelated window
invalidates the lease's input claim instead of letting the child steal typing.

Every ClipboardX no-activate keyboard owner also pairs consumed physical
key-down events with their key-up events. This applies to clipboard list
navigation, Ctrl+G, and Explorer quick find, and prevents the inactive window
underneath a panel from receiving an orphan Up/Down or editing-key release.
Ownership is recorded only when ClipboardX explicitly decides to suppress the
key; a non-zero return from `CallNextHookEx` belongs to a downstream hook and
must never be reclassified as ClipboardX ownership. Explicit passthrough chords
and input owned by a later overlay are not tracked.

The clipboard hook may remain installed while the panel is hidden so global
copy/paste sounds and batch state can be observed. Because Windows invokes the
newest low-level hook first, every explicit clipboard-panel session reinstalls
that hook immediately after publishing its pending input owner. This lets the
visible no-activate panel reclaim priority from hooks installed later by AHK,
Kanata companions, Quick Find, or other launchers, and replaces a hook handle
that Windows may have silently retired after a callback timeout. Standalone
folder pickers already get the same effective behavior from their per-session
hook lifecycle.

## komorebi-shortcuts-tauri nesting

ClipboardX and `komorebi-shortcuts-tauri` may be opened in either order. Both
remain topmost/no-activate windows; the later window is raised within the
topmost band and owns keyboard input.

- ClipboardX above komorebi sends a selected text entry to komorebi's virtual
  query editor through komorebi's external-text-sink lease.
- Komorebi above ClipboardX obtains a ClipboardX external-text-sink lease.
  Executing a `TerminalInsertText` item inserts its text into the exact
  underlying ClipboardX search editor (clipboard, Ctrl+G, or quick find), then
  closes komorebi.
- If either lease is missing, stale, expired, or rejected, the producer keeps
  its previous fallback behavior. Leases are bound to the panel session and
  cannot target a later invocation accidentally.
- A `begin_overlay` lease is provisional until its pipe response is written.
  If the launcher disconnects first, ClipboardX rolls that exact lease back so
  an unreachable input guard cannot suppress Explorer quick find until expiry.

External launcher trigger keys F10-F18 and F24 are passed by all ClipboardX
keyboard hooks before consumed-key-release tracking.
Explorer quick find gives downstream hooks first refusal only while probing the
printable character that would start a new Explorer typing session. Once Quick
Find is active, it is the explicit top input owner and handles its own text,
editing, navigation, success, and close rules without offering each key back to
lower hooks or dormant parent panels. Known later overlays use an explicit
overlay gate, rather than a non-zero downstream hook result, to suspend Quick
Find. Consumed Quick Find keys suppress delivery to the inactive target window
while forwarding the paired key-up through the hook chain. Both direct-typing
and explicit-hotkey sessions reinstall the Quick Find hook immediately before
showing the no-activate panel, reclaiming priority from keyboard tools installed
later in the process lifetime.
While komorebi owns a reverse overlay lease, the selected ClipboardX panel's
hook passes keyboard input until the lease ends. If no ClipboardX editor is
visible, the lease captures an input-only guard: text output falls back as
before, but Explorer quick find still stays dormant while komorebi receives
typing.

## Explorer quick-find panel data

The panel keeps its small, panel-owned favorite and usage index in
`DataRoot/panels/explorer-quick-find/state.json`. The file is atomically
replaced and backed up in the same style as the Ctrl+G panel state. SQLite is
reserved for the substantially larger clipboard history; a JSON state file is
enough for the bounded path metadata here.

The result list exposes All, Favorites, and Frequent categories. Opening,
revealing, and launching in an editor or terminal updates each acted-on item's
use count and last-used timestamp exactly once. Copy/move waits for per-item
Shell completion: copy counts the source but does not clone path metadata,
while move migrates favorite and usage state to the actual returned destination
path and increments it there. Failed, skipped, or canceled items do not count.
Launching folders through codext or agy also adds any missing favorite because
those targets normally represent project roots. Favorites and frequent items
can participate in a later query even when Everything did not return them in
its capped first page. Search text and the active category remain session-only
operation state when panel-state remembering is enabled.

## Shortcut design philosophy: Global hotkeys vs. scoped subpanel shortcuts

ClipboardX maintains a clear distinction between global hotkeys and local, panel-scoped shortcuts:

1. **Global hotkeys (`Ctrl+Alt+L`, `Ctrl+G`, `Ctrl+Alt+V`)**:
   - Registered system-wide and active regardless of which foreground application has focus.
   - Use 3-key modifier combinations (`Ctrl+Alt+<Key>`) to avoid intercepting or conflicting with foreground editors, terminal emulators, shells, games, and OS shortcuts.

2. **Scoped subpanel shortcuts (`Ctrl+D`, `Alt+H`, `Alt+Z`, `Ctrl+Enter`)**:
   - Active only while a specific ClipboardX panel (such as the Explorer Quick Find panel or Ctrl+G Jump Picker) is visible and explicitly holds keyboard input ownership.
   - Because the active panel exclusively captures keyboard input through its dedicated low-level hook and sequential lease stack, background applications never receive these strokes.
   - Consequently, subpanel actions can safely employ simpler, ergonomic 2-key chords (such as `Alt+H` for Helix, `Alt+Z` for Zed, `Ctrl+D` for copy target selection) without collision risks.
