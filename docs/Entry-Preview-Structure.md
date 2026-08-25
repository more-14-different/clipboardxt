# Entry Preview Structure

Entry preview behavior is divided between WPF rendering/placement and independently testable image-navigation state.

## Capability Boundaries

| Directory | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryPreview*.cs` | Popup lifetime, WPF content rendering, bitmap decoding, metadata, and placement. |
| `src/ClipboardX.Windows/Services/Preview/` | UI-independent preview interaction state. |
| `tests/ClipboardX.Tests/Preview/` | Focused preview state tests. |

## Service Types

| File | Responsibility |
|---|---|
| `EntryPreviewImageNavigator.cs` | Owns source identity, image count, normalized index, wraparound navigation, and an immutable cross-thread navigation snapshot. |

## Boundary Rules

1. WPF controls, bitmap decoding, file access, popup visibility, and placement remain in `PopupWindow.EntryPreview*.cs`.
2. Raw preview-source, image-count, and image-index fields must not be reintroduced into `PopupWindow`; use `EntryPreviewImageNavigator`.
3. The low-level keyboard hook may read only the navigator's immutable `CanNavigate` snapshot and must dispatch UI mutations back to WPF.
4. Preview state tests belong under `tests/ClipboardX.Tests/Preview/`.
