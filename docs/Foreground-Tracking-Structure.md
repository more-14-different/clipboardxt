# Foreground Tracking Structure

Native foreground observation is split between hook coordination and UI-independent event state.

## Service Types

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/Foreground/ForegroundEventCoalescer.cs` | Thread-safe previous/current HWND tracking, latest-dispatch identity, burst count, and superseded-dispatch statistics. |
| `src/ClipboardX.Windows/Services/Foreground/ForegroundOverlayPolicy.cs` | Identifies helper overlays that should not count as user foreground changes. |
| `src/ClipboardX.Windows/Services/Foreground/RecentFileDialogTracker.cs` | Tracks the short time window in which a confirm click may belong to a recently foreground file dialog. |

## Presentation Coordination

- `PopupWindow.ForegroundWatcher.cs` owns WinEvent hook installation, queues the latest event onto the WPF dispatcher, and performs UI/file-jump reactions.
- `PopupWindow.MouseHook.FileJumpPersist.cs` maps eligible mouse events to recent-folder persistence.

## Boundary Rules

1. WinEvent hook handles, HWND inspection, dispatcher calls, and popup/picker operations stay in presentation coordination.
2. Coalescing sequence fields and burst counters belong in `ForegroundEventCoalescer`; do not duplicate them in `PopupWindow`.
3. Time-window state used by the persistence mouse hook belongs in `RecentFileDialogTracker`.
4. Tests for foreground state and policy belong under `tests/ClipboardX.Tests/Foreground/`.
