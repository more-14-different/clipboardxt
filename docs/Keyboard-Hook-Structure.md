# Keyboard Hook Structure

Low-level keyboard handling is divided between WPF/native coordination partials and independently testable state or policy types.

## Service Types

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/Keyboard/HotkeyBinding.cs` | Keeps a registered hotkey's modifiers and primary key as one immutable value. |
| `src/ClipboardX.Windows/Services/Keyboard/HotkeyChordCleanupTracker.cs` | Lifetime and expiry of the synthetic Alt-key cleanup window. |
| `src/ClipboardX.Windows/Services/Keyboard/KeyboardHookRequirementPolicy.cs` | Pure decision for whether the low-level keyboard hook is currently required. |
| `src/ClipboardX.Windows/Services/Keyboard/MenuAltGestureTracker.cs` | Alt-only open/close gesture state and swallowed-Alt latching for popup menus. |

## Popup Coordination

- `PopupWindow.KeyboardHook.cs` remains the thin native callback dispatcher.
- `PopupWindow.KeyboardHook.Lifecycle.cs` owns the static callback trampoline and native hook lifetime.
- `PopupWindow.KeyboardHook.Global.cs` handles global interception before popup-specific routing.
- `PopupWindow.KeyboardHook.Menus.cs` translates menu key events into gesture state transitions and dispatcher actions.
- `PopupWindow.KeyboardHook.MainPanel.cs` resolves main-panel commands and records Alt gesture input.
- `PopupWindow.BatchPasteHooks.cs` translates current UI/queue state into `KeyboardHookRequirements` and applies installation changes.

## Boundary Rules

1. Native hook installation, `CallNextHookEx`, key injection, dispatcher calls, and WPF popup access stay in `PopupWindow`.
2. Hook-required decisions belong in `KeyboardHookRequirementPolicy` and must remain independent of native or WPF types.
3. Time-based Alt cleanup state belongs in `HotkeyChordCleanupTracker`; partial files may arm, clear, or query it but must not duplicate deadline fields.
4. Menu Alt gesture state belongs in `MenuAltGestureTracker`; hook partials apply the resulting open or close action.
5. A hotkey's modifiers and primary key travel together as `HotkeyBinding`; registration rollback must restore the whole binding.
6. New keyboard state or policy types belong under `Services/Keyboard/` and require focused tests under `tests/ClipboardX.Tests/Keyboard/`.
