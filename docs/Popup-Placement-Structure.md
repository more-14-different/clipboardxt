# Popup Placement Structure

Popup positioning is divided between UI/native coordination and independently testable calculations or cached state.

## Service Types

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/Popup/PopupPlacementCalculator.cs` | Pure physical-size conversion, fixed placement, anchored placement, and caret-bound validation. |
| `src/ClipboardX.Windows/Services/Popup/PopupDpiMapper.cs` | Physical-screen to WPF-DIP coordinate mapping. |
| `src/ClipboardX.Windows/Services/Popup/PopupCaretPositionCache.cs` | Per-target fallback caret coordinates with an explicit maximum age. |
| `src/ClipboardX.Windows/Services/Popup/PopupDragPositionTracker.cs` | Drag throttling, pending physical position, and post-drag authoritative-position state. |
| `src/ClipboardX.Windows/Services/Popup/PopupPositionMutationGuard.cs` | Internal-move flag, temporary DPI move allowance, and presentation-time position lock policy. |
| `src/ClipboardX.Windows/Services/Popup/PopupToggleDebounceGate.cs` | Owns the short debounce window shared by popup toggle entry points. |

## Popup Coordination

- `PopupWindow.PopupPlacement.cs` chooses the positioning strategy, gathers native/UI Automation inputs, and applies calculated coordinates.
- `PopupWindow.PopupPlacement.CaretAutomation.cs` performs UI Automation caret probing.
- `PopupWindow.PopupDpi.cs` reconciles HWND physical coordinates with WPF coordinates after placement or DPI changes.

## Boundary Rules

1. Pure coordinate calculations, validity rules, and time-bounded cache state belong under `Services/Popup/`.
2. HWND calls, monitor selection, UI Automation, WPF transforms, and dispatcher timing remain in presentation coordination files.
3. Raw caret cache, drag-throttle, DPI allowance, internal-move, and toggle-debounce fields must not be reintroduced into `PopupWindow`; use the focused popup state types.
4. Tests for UI-independent popup positioning behavior belong under `tests/ClipboardX.Tests/Popup/`.
