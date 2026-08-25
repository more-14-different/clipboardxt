# Clipboard and Paste Structure

Clipboard ownership and paste execution are separated into deterministic lifecycle state, reusable clipboard mechanisms, and WPF/native coordination.

## Service Boundaries

| Directory or file | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/Clipboard/ClipboardWriteEchoTracker.cs` | Active application write state plus delayed clipboard sequence/time echo recognition. |
| `src/ClipboardX.Windows/Services/Clipboard/ClipboardWriteRetry.cs` | Retried WPF clipboard writes and lock diagnostics. |
| `src/ClipboardX.Windows/Services/Clipboard/NativeClipboardWriteRetry.cs` | Retried native clipboard writes. |
| `src/ClipboardX.Windows/Services/Clipboard/FastClipboardTextWriter.cs` | Fast text-write path used outside full paste execution. |
| `src/ClipboardX.Windows/Services/Clipboard/ClipboardFile*.cs` | File-drop interpretation and file-export planning. |
| `src/ClipboardX.Windows/Services/Clipboard/ClipboardImageCodec.cs` | Clipboard image encoding and decoding. |
| `src/ClipboardX.Windows/Services/Paste/PasteExecutionTracker.cs` | Paste-in-progress and sequential-hold lifecycle shared across asynchronous operations. |
| `src/ClipboardX.Windows/Services/Paste/PasteTargetHeuristics.cs` | Target-specific paste timing and delivery heuristics. |
| `src/ClipboardX.Windows/Services/Paste/ExternalTextSinkClient.cs` | Optional direct text delivery to cooperating external targets. |
| `src/ClipboardX.Windows/Services/AltV/` | Text paste provider/session mechanisms. |

## Popup Coordination

- `PopupWindow.ClipboardMonitoring.*.cs` receives native update messages, applies suppression policy, reads WPF clipboard formats, and updates history/UI.
- `PopupWindow.PasteEntry*.cs` prepares one entry, coordinates target focus, clipboard writes, and paste-key dispatch.
- `PopupWindow.BatchPasteExecution.*.cs` owns batch-specific composition and sequencing around the shared lifecycle tracker.
- `PopupWindow.PasteFileExport.*.cs` creates export files and coordinates their clipboard/paste lifecycle.

## Boundary Rules

1. Raw write-active, self-write sequence/timestamp, paste-in-progress, and sequential-hold fields must not be added to `PopupWindow`; use the focused trackers.
2. Clipboard format calls, HWND operations, dispatcher scheduling, sounds, and history/UI mutation remain presentation coordination concerns.
3. Clipboard mechanisms that do not depend on popup controls belong under `Services/Clipboard/`.
4. Paste lifecycle state belongs under `Services/Paste/`; content preparation remains in capability-specific services or coordination files until narrow interfaces exist.
5. Tests mirror these boundaries under `tests/ClipboardX.Tests/Clipboard/` and `tests/ClipboardX.Tests/Paste/`.
