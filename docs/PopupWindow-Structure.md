# PopupWindow Structure

`PopupWindow` is split into partial files only for WPF-facing coordination. Keep `PopupWindow.xaml.cs` small: it should hold construction and direct window wiring. State transitions and policies that do not require WPF controls belong in focused service types, not additional partial files. Empty grouping partials are not retained.

## File Map

| File | Responsibility |
|---|---|
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.xaml.cs` | Constructor wiring and top-level mouse preview hook. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.State.cs` | Shared fields, hook owner thunks, dependency properties, events, and diagnostic state. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsInitialization.cs` | Popup initialization, initial settings load, hooks/listeners, and startup UI state. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsCleanup.cs` | Popup cleanup, hook uninstallation, hotkey unregistering, and listener removal. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsHotkeys.cs` | Runtime clipboard and file-jump hotkey updates. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsApply.cs` | Runtime settings application and popup panel layout settings. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsHistory.cs` | History clearing and queue cleanup. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsPinyin.cs` | Pinyin search index rebuild and version migration. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.WindowMessages.cs` | `WndProc` and low-level window message routing. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupVisibility.Toggle.cs` | Popup toggle, show, hide, and close-time cleanup flow. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupVisibility.ZOrder.cs` | Pending-position SetWindowPos, topmost reassertion, and shell foreground Z-order fix. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupVisibility.Shell.cs` | Shell foreground detection and foreground app exclusion checks. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupVisibility.Size.cs` | Persisted popup size saving. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupPlacement.cs` | Popup placement source selection, caret/mouse fallback, UI Automation caret lookup, and screen-boundary clamping. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PopupDpi.cs` | Applies mapped popup coordinates and synchronizes HWND/WPF position across DPI changes. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.cs` | Thin low-level keyboard hook callback dispatcher. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.Lifecycle.cs` | Static keyboard-hook trampoline plus hook installation and removal. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.Global.cs` | Global keyboard-hook pre-popup handling: Win+V replacement, FIFO/LIFO paste advance, injected-key pass-through, and Alt cleanup while hidden. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.Helpers.cs` | Shared keyboard-hook modifier detection, registered hotkey matching, synthetic key cleanup, and Ctrl+H/J/K/L navigation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.Editors.cs` | Keyboard handling for inline text-entry and quick-phrase edit popups. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.Menus.cs` | Keyboard handling for Alt-triggered batch/context menus and menu navigation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardHook.MainPanel.cs` | Main popup keyboard handling for search, selection, navigation, paste-by-index, preview, and close/delete commands. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.MouseHook.cs` | Low-level mouse hook static dispatch and popup mouse hook installation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.MouseHook.Popup.cs` | Popup mouse hook callback: drag movement, drag-end position sync, and outside-click close handling. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.MouseHook.FileJumpAuto.cs` | File-jump first-click auto-navigation mouse hook installation and callback. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.MouseHook.FileJumpPersist.cs` | File-dialog confirm-click mouse hook and recent-folder persistence. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ListEvents.cs` | Clipboard list selection, scroll, left/middle/right mouse handling, and context-menu opening from rows. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ContextMenu.Sync.cs` | Context-menu state synchronization for the active entry. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ContextMenu.Navigation.cs` | Keyboard-open context menu placement, nav row rebuild, highlight movement, activation, and close. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ContextMenu.Actions.cs` | Context-menu command implementations for paste, export, shortcut, star, and delete. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ContextMenu.ClickHandlers.cs` | Mouse click event bridges for context-menu commands. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryActions.cs` | Star toggling, entry removal, and two-step delete confirmation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FilterCommands.cs` | Type/quick-phrase filter cycling, paste-by-index, and settings command bridge. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.HeaderDrag.cs` | Header drag start state and drag diagnostics setup. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FooterHints.cs` | Footer hint text, compact hint labels, and shortcut-help popup toggle. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardTextInput.cs` | Low-level virtual-key to character conversion for popup keyboard text input. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ListNavigation.cs` | List selection movement, page scrolling, visible index updates, and list scroll viewer lookup. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.KeyboardPointSelection.cs` | Keyboard point-selection cursor, point toggling, and selected-index replacement. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SearchFilter.cs` | Popup filtering, result ordering, selected-row restoration, and empty-state text. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SearchMetadata.cs` | Source metadata search matching and preview chip construction. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SearchEditor.cs` | Search text editor state, caret/selection movement, deletion, highlight text, and inline rendering. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ClipboardMonitoring.ReadRetry.cs` | Monitor-side clipboard read retry helpers for transient clipboard lock failures. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ClipboardMonitoring.SelfWrite.cs` | Self-write echo tracking and insertion of batch-merged clipboard entries. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ClipboardMonitoring.Update.cs` | Clipboard update event handling and text/file/image entry capture. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ClipboardMonitoring.Dedup.cs` | Duplicate removal, source preservation, volatile-source detection, and history trimming. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ClipboardMonitoring.FileSummary.cs` | Compact file-drop summaries for diagnostics logging. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.QuickPasteLoad.cs` | History loading and quick-paste entry projection into the popup item list. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.QuickPastePhraseEdit.cs` | Quick phrase popup editor, phrase caret/selection editing, and quick-paste persistence. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryTextEdit.cs` | Inline text-entry edit popup, focus restoration, and save/cancel handlers. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryPreviewPopup.cs` | Entry preview bubble open/close, positioning, and selection synchronization. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryPreviewContent.cs` | Entry preview content reset, type dispatch, text rendering, and shared text-block clearing. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryPreviewSource.cs` | Entry preview source app/window/path metadata rendering. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.EntryPreviewImage.cs` | Entry preview bitmap loading for stored images and image files. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteClipboard.cs` | Text paste session creation and the `PopupWindow` adapter for local `SetText` writes. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteEntry.cs` | Single-entry paste orchestration, shared paste state, and dispatch to type-specific clipboard preparation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteEntry.Selection.cs` | Current selected-item paste entry point. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteEntry.Text.cs` | Single text-entry clipboard preparation and non-clipboard text fallback. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteEntry.Image.cs` | Single image-entry clipboard preparation and FileDrop fallback. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteEntry.Files.cs` | Single file-entry FileDropList clipboard preparation. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteDispatch.Keys.cs` | Ctrl+V, Shift+Insert, Shift+Enter, modifier release, and Unicode SendInput helpers. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteDispatch.DirectText.cs` | Non-clipboard text insertion through direct Unicode typing and Win32 edit-control replacement. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteDispatch.UiAutomation.cs` | UI Automation ValuePattern/TextPattern text replacement fallback and offset mapping. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteFileExport.Complete.cs` | Shared temp-file FileDropList clipboard write and paste dispatch. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteFileExport.Image.cs` | Image history entry export to temporary PNG for Explorer paste. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.PasteFileExport.Json.cs` | JSON validation and text export to temporary `.json` for Explorer paste. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteMode.cs` | Batch mode get/set/cycle state transitions and mode-change event dispatch. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteChrome.cs` | Batch mode header chrome, selection brushes, and mode-color helpers. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteOrdering.cs` | Queue order property updates and queued-item list reordering. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteHooks.cs` | Batch-related keyboard hook synchronization and Alt chord cleanup expiry. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteQueue.Enqueue.cs` | Queue enqueue entry points for selected items and clipboard-monitor captures. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteQueue.Advance.cs` | Queue advance after target paste and auto-switch-to-normal arming. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteQueue.HeadClipboard.cs` | Queue-head clipboard synchronization for text, image, and file entries. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteQueue.Resync.cs` | Queue-head resync scheduling after dedup or head changes. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteQueue.Stubs.cs` | Non-clipboard build stubs for queue operations. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteMenu.cs` | Batch menu popup navigation and "paste all" entry point. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteSelection.cs` | Multi-selection paste dispatch and adjacent segment grouping. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteExecution.Ordered.cs` | Ordered mixed-entry batch paste execution and adjacent-run dispatch. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteExecution.Text.cs` | One-shot all-text batch paste through a single clipboard text write. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteExecution.FileDrop.cs` | One-shot image/file batch paste through a combined FileDropList. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteSequential.cs` | Sequential paste timing, target clipboard-consume wait, and deferred history reorder. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.BatchPasteKeyboardMenu.cs` | Keyboard entry into batch/context menu selection. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpOneShotTimer.cs` | Shared replaceable one-shot DispatcherTimer mechanism for file-jump delays. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpRepeatingTimer.cs` | Shared replaceable repeating DispatcherTimer mechanism for Explorer path polling. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionCoordinator.cs` | Independent Hotkey and AutoForeground background candidate-collection lifetimes, including deferred full collection. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpHotkeyResultAdmissionPolicy.cs` | UI-independent root/focus/picker admission for completed hotkey candidate results. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpPickerOpenCoordinator.cs` | Delayed, opening, and active picker-open authorization only; it never owns a WPF window. |
| `src/ClipboardX.Windows/Services/FileJump/FileJumpPickerLifetimeSession.cs` | Exact open/collection ticket ownership scoped to one opaque picker identity. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpFolderTracking.cs` | Dialog snapshot scheduling plus serialized dialog/external-manager folder resolution. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpHotkey.cs` | Manual trigger, double-tap, and direct-navigation policy. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs` | Refreshing an open file-jump picker from external file-manager foreground changes. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoOpen.cs` | Foreground, retry, and auto-navigation policy. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoSync.cs` | Auto-syncing dialog paths when returning from an external file manager. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpPickerLifecycle.cs` | WPF picker construction, show, close, and coordinator adapters. |
| `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpTargetSelection.cs` | File-dialog HWND target and preferred-candidate resolution. |

## Placement Rules

- Do not add feature logic back into `PopupWindow.xaml.cs` unless it is shared state or initialization.
- Prefer an existing WPF coordination partial over creating a new one. A new partial must contain real behavior; do not add marker or grouping-only files.
- If code does not need WPF controls, dispatcher state, or `PopupWindow` fields, prefer moving it into a service/model instead of another partial.
- Keep hook callbacks and message handlers thin. They should validate state and dispatch to focused helpers.
- Keep foreground-event coalescing, recent-dialog timing, and overlay filtering in `src/ClipboardX.Windows/Services/Foreground/`.
- Keep file-jump strategies in `src/ClipboardX.Windows/Features/FileJump/` or `src/ClipboardX.Windows/Services/` when they can be expressed without direct popup UI access.
- Keep file-jump operation tokens, two-channel candidate-collection lifetime, picker-open authorization, background-request coalescing, automatic interaction state, retry limits, double-tap timing, path comparison, and navigation suppression in `src/ClipboardX.Windows/Services/FileJump/`.
- Keep clipboard storage/search behavior in `src/ClipboardX.Windows/Services/ClipboardHistory/ClipboardHistoryStore.cs`, `src/ClipboardX.Windows/Search/`, or model types rather than in popup UI files.
- Keep search editor, query, matching, and refresh-lifecycle state in `src/ClipboardX.Windows/Services/Search/`; popup partials retain WPF rendering and collection coordination.
- Keep clipboard write mechanisms and self-write echo state in `src/ClipboardX.Windows/Services/Clipboard/`.
- Keep paste-in-progress and sequential-hold lifecycle state in `src/ClipboardX.Windows/Services/Paste/`.
- Keep FIFO/LIFO mode transitions and queue mutation in `src/ClipboardX.Windows/Services/BatchPaste/`.
- Keep Alt hotkey cleanup lifetime, menu Alt gesture state, and keyboard-hook activation policy in `src/ClipboardX.Windows/Services/Keyboard/`.
- Keep UI-independent cyclic menu selection state in `src/ClipboardX.Windows/Services/Navigation/CyclicMenuNavigator.cs`.
- Keep popup placement calculation, DPI coordinate mapping, caret fallback caching, and popup toggle debounce in `src/ClipboardX.Windows/Services/Popup/`.
- Keep entry-preview source/count/index navigation state in `src/ClipboardX.Windows/Services/Preview/`.
- Keep keyboard/mouse multi-selection cursor transitions in `src/ClipboardX.Windows/Services/SelectionCursorController.cs`.

## Refactoring Direction

The partial split is a staging step, not the final architecture. Good candidates for later extraction are:

- remaining file-jump snapshot and neighboring auto-sync collection coordination into focused services;
- popup placement and remaining DPI correction into focused helpers where they can be kept UI-independent.
