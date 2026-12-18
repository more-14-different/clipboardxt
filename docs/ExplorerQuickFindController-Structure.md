# ExplorerQuickFindController Structure

`ExplorerQuickFindController` is split into partial files by runtime responsibility. Keep `ExplorerQuickFindController.cs` focused on shared state, construction, hook installation, disposal, and top-level lifecycle.

## File Map

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.cs` | Shared state, constructor, keyboard hook install/uninstall, disposal cleanup. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.Hooks.cs` | Low-level keyboard hook callback, fast-path session key routing, session start detection, modifier-key detection. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.ForegroundContext.cs` | Event-driven foreground/focus classification and immutable hook-thread context snapshots. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.Session.cs` | Dispatcher-thread session startup, typed query editing, picker window lifecycle, item activation, and session reset. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.Query.cs` | Debounced staged Everything queries and UI result posting. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.QueryHelpers.cs` | Everything query construction, path filtering, relative/searchable path helpers, and result-list merging. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.Navigation.cs` | Explorer/file-dialog navigation, Shell COM selection, shell-window matching, and Shell API fallback. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindItemAction.cs` | Selected file/folder action labels and source planning for copy/move into the active search folder. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindFavoriteTagPlanner.cs` | Plans per-parent file tag appends after a batch add-to-favorites action. |
| `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController.ContextKeyboardDiagnostics.cs` | Fast focus/context checks, keyboard state conversion, Everything error formatting, and diagnostics logging. |

## Placement Rules

- Keep low-level hook callbacks fast; no foreground-window discovery, window enumeration, COM, UI Automation, or UI work in `Hooks`.
- Before claiming the first printable key, revalidate the cached host with native foreground/focus/caret reads. Reject missing focus, edit controls, and caret evidence even when focus belongs to a shell host control; focus WinEvents alone can lag behind editing transitions.
- Allow implicit typing only on known shell browsing controls (`DirectUIHWND`, `SysListView32`, `SysTreeView32`, `SHELLDLL_DefView`). Modern Explorer address/search inputs may expose `InputSiteWindowClass` or a XAML bridge without a native caret; unknown focus classes must not claim input.
- Keep Everything IPC/query composition in `Query` and `QueryHelpers`.
- Quick Find queries containing `/` or `\` match contiguous fragments of the full path, including global results and favorite/recent candidates. Share `PathSearchQuery` normalization with Ctrl+G: collapse repeated/mixed separators to `\`, preserve leading UNC `\\`, and use Everything's `path:` modifier for path tokens; plain queries retain relative-path / global-filename filtering.
- Keep Shell COM and Explorer selection behavior in `Navigation`.
- Keep window state and session lifecycle in `Session`.
- Default-open of one folder from an implicit typing/paste session in a normal Explorer window navigates that same Explorer HWND. Desktop sessions, explicit panels, files, multi-selection, and failed in-place navigation retain shell default-open behavior.
- If a helper becomes useful outside Explorer quick find, move it to a standalone service with focused tests.
