# Panel input ownership

ClipboardX panels are `WS_EX_NOACTIVATE` overlays, so the Windows foreground
window is not a reliable indication of which panel should receive keystrokes.
Input ownership is therefore explicit and directional.

## ClipboardX panel priority

| Existing panel | Later panel request | Result |
| --- | --- | --- |
| Ctrl+G file-jump picker | Clipboard history | Allowed; clipboard opens above it and selected text is inserted directly into the Ctrl+G search editor. |
| Explorer current-folder quick find | Clipboard history | Allowed; clipboard opens above it and selected text is inserted directly into the quick-find search editor. |
| Clipboard history | Ctrl+G, Copy To, Move To, or quick find | Blocked; the clipboard panel keeps input ownership. |
| Explorer current-folder quick find | Ctrl+G, Copy To, or Move To | Blocked; a peer/lower panel cannot replace the active quick-find session. |

The quick-find low-level hook recognizes configured panel hotkeys before
ordinary character translation. It also observes popup-opening, candidate
collection, delayed picker-opening, and Explorer transfer-intent states. This
closes the interval between the registered hotkey key-down and the later WPF
window becoming visible, where the first character previously could leak into
quick find.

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

External launcher trigger keys are passed by all ClipboardX keyboard hooks.
While komorebi owns a reverse overlay lease, the selected ClipboardX panel's
hook passes keyboard input until the lease ends. If no ClipboardX editor is
visible, the lease captures an input-only guard: text output falls back as
before, but Explorer quick find still stays dormant while komorebi receives
typing.
