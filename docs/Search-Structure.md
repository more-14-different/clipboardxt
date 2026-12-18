# Search Structure

Search behavior is separated into editor state, matching/query services, refresh lifecycle, storage queries, and WPF coordination.

## Service Boundary

| Area | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/Search/SearchEditor*.cs` | Search text, caret, selection, mouse hit testing, and edit transitions. |
| `src/ClipboardX.Windows/Services/Search/SearchEdit*.cs` | Keyboard command resolution and undo history. |
| `src/ClipboardX.Windows/Services/Search/SearchHighlight*.cs` | Match range calculation, pinyin matching, and highlight inline construction. |
| `src/ClipboardX.Windows/Services/Search/SearchQuerySpec.cs` | Parsed search-query semantics. |
| `src/ClipboardX.Windows/Services/Search/PathSearchQuery.cs` | Shared Quick Find / Ctrl+G path separator normalization: accept `/`, `\`, repeated or mixed separators, preserve UNC prefixes and whitespace anchors. |
| `src/ClipboardX.Windows/Services/Search/SearchRefreshController.cs` | Cancellation, latest-request identity, and applied-filter criteria. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Search*.cs` | Persistent history search and hydration. |

## Popup Coordination

- `PopupWindow.SearchEditor*.cs` maps keyboard/mouse/WPF events to editor-state operations and renders the result.
- `PopupWindow.SearchFilter.cs` starts storage work, applies returned entries to observable UI collections, and uses `SearchRefreshController` to reject stale results.
- `PopupWindow.SearchMetadata.cs` applies metadata previews to clipboard entries.

## Boundary Rules

1. Search edit state, query parsing, matching, and refresh identity must remain independent of `PopupWindow` fields and dispatcher APIs.
2. Cancellation sources and applied-filter snapshots belong to `SearchRefreshController`; do not add parallel generation or last-query fields to the window.
3. Database SQL and hydration remain in `ClipboardHistoryStore.Search*.cs` rather than presentation files.
4. Observable collection replacement, selection, scrolling, and WPF inline rendering remain presentation coordination concerns.
5. Search-focused tests belong under `tests/ClipboardX.Tests/Search/`.
