# Batch Paste Structure

Batch paste is divided between UI coordination and independently testable state/policy types.

## Service Types

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/BatchPaste/BatchPasteModeController.cs` | Persisted-mode parsing, mode transitions, tab mapping, and cycle-hotkey debounce. |
| `src/ClipboardX.Windows/Services/BatchPaste/BatchPasteQueueController.cs` | FIFO/LIFO queue mutation, head advancement, order properties, filtering, and queue-first projection. |
| `src/ClipboardX.Windows/Services/BatchPaste/BatchPasteCompletionController.cs` | Queue-completion follow-up state and global paste-key action debounce. |

## Popup Coordination

- `PopupWindow.BatchPasteMode.cs` applies controller transitions to settings, sounds, queue cleanup, UI refresh, and events.
- `PopupWindow.BatchPasteHooks.cs` translates current popup state into `KeyboardHookRequirements` and installs or removes the native hook.
- `PopupWindow.BatchPasteQueue.*.cs` coordinates clipboard/UI operations around `BatchPasteQueueController`.
- `PopupWindow.BatchPasteExecution.*.cs` remains WPF-facing execution orchestration until its target/clipboard dependencies can be expressed as interfaces.

## Boundary Rules

1. Mode ordering, parsing, and debounce behavior belong in `BatchPasteModeController`.
2. Queue ordering and mutation belong in `BatchPasteQueueController`.
3. Queue-completion switch-off state and global paste action resolution belong in `BatchPasteCompletionController`.
4. Native hook installation stays in the window; hook lifetime and Alt gesture rules are documented in `Keyboard-Hook-Structure.md`.
5. WPF controls, dispatcher calls, notification sounds, persistence, and native hook calls remain coordination concerns in `PopupWindow`.
