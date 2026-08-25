# ClipboardHistoryStore Structure

`ClipboardHistoryStore` is split into partial files by SQLite responsibility. Keep `ClipboardHistoryStore.cs` focused on shared constants, database paths, construction, and top-level state.

## File Map

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.cs` | Shared constants, pinyin mode, database path/connection string, constructor. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Schema.cs` | Schema creation, migrations, connection opening, timestamp helpers, and command creation. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Archive.cs` | Archive bucket table creation, bucket selection, and archive/delete core flow. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Search.cs` | Newest/history loading, FTS/search queries, managed pinyin search, search clauses, and LIKE escaping. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.PruneRead.cs` | Prune/archive excess entries and materialize `ClipboardEntry` rows from SQLite readers. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Write.cs` | Insert, delete/archive by id, copied-at/text/star/shortcut updates. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Pinyin.cs` | Pinyin blob rebuild and searchable text construction helpers. |
| `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.Delete.cs` | Bulk deletion of non-shortcut history entries. |

## Placement Rules

- Keep SQL schema and migrations in `Schema`.
- Keep archive bucket metadata and cold-storage movement in `Archive`.
- Keep query construction and search filtering in `Search`.
- Keep row-to-model materialization in `PruneRead` unless it grows enough to deserve its own reader partial.
- Keep mutation methods in `Write`.
- Keep pinyin index rebuild and searchable text helpers in `Pinyin`.
