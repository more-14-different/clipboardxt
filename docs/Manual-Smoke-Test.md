# Manual Smoke Test

Use this checklist after refactors that touch `PopupWindow`, paste behavior, clipboard monitoring, batch queues, or file-jump flows.

## Setup

1. Exit any running ClipboardX instance.
2. Start the app from the repository root:

   ```powershell
   dotnet run --project src/ClipboardX.Windows/ClipboardX.Windows.csproj
   ```

3. Use a plain text target such as Notepad, VS Code, or another editor for paste checks.

## Checklist

| Area | Steps | Expected Result |
|---|---|---|
| Popup open | Copy a text snippet, then press the configured clipboard hotkey, default `Ctrl+``. | Popup opens, newest item is at the top, original target does not lose input context unexpectedly. |
| Search | Copy several distinct snippets, including Chinese text if possible. Open popup and type a keyword or pinyin initials. | List filters correctly. Clearing search restores the list. |
| Pending input ownership | Put focus in a browser address bar or another editor. For each configured clipboard, Ctrl+G, Copy To, and Move To hotkey, press the hotkey and immediately type several Latin letters before the panel finishes appearing. Repeat with each installed Chinese IME active, without entering Chinese text. | No letter or orphan key release reaches the underlying address bar/editor or starts Explorer quick find. Once the requested panel appears, translatable letters typed during opening are present in its search editor. |
| Panel operation state | Enable `Settings > General > Remember operation state`. Enter different searches in the clipboard, file-jump, and Explorer Quick Find panels; dismiss and reopen each panel. Then consume valid rows using each supported Enter/Ctrl+Enter/click path and reopen the panels. Finally disable the setting and repeat. | With the setting enabled, each panel restores its own query/filter state after a non-consuming dismissal. A valid consumed action clears that panel's query, while an invalid action does not. With the setting disabled, each panel starts clean. Queries are not written to `settings.json`. |
| Single paste | Open popup over an editor, select one text item, press `Enter`. | Item is pasted into the original target and the popup closes. |
| FIFO queue | Add several visible items to FIFO mode, then paste repeatedly in the target app with `Ctrl+V` or the configured paste shortcut. | Items paste in first-in-first-out order. Queue badges/counts update and the queue drains. |
| LIFO queue | Add several visible items to LIFO mode, then paste repeatedly in the target app. | Items paste in last-in-first-out order. Queue badges/counts update and the queue drains. |
| Paste all | Put multiple text items in the batch queue, open the batch menu, and run paste all. | Items paste according to the configured merge/sequential strategy. Queue clears and the app does not hang. |
| Delete and dedup | Copy duplicate text, delete a history item, and observe queue badges. | Duplicate history is deduplicated. Deleting an item refreshes the list and does not leave stale queue badges. |
| File dialog jump | Open a standard Open/Save dialog, press the configured file-jump hotkey, default `Ctrl+G`, and choose a folder. | Jump picker opens and the dialog navigates to the selected folder. |
| FileJump collection lifecycle | In a standard Open/Save dialog, test one hotkey press, a double tap, auto-popup on foreground, and quick initial candidates followed by delayed full refresh. Hold the primary mouse button or drag during delayed refresh, then close the picker while refresh is pending. | Picker opens once, double tap navigates once, full candidates arrive only after the quiet window, and closing/replacing the picker prevents late refresh or reopen. |
| Shell dialog injection | Repeat FileJump navigation in both Open and Save dialogs, then keep auto-sync/follow mode active while changing the dialog directory. If a 32-bit application is available, repeat there. Also try a dialog running at a different elevation level. | Native navigation and current-folder reads work for supported same- and cross-architecture targets. Unsupported/access-denied cases use the established fallback without a crash, hang, or stranded ClipboardX UI. |
| FileJump picker details and filters | Open target-folder, standalone, normal dialog, and sticky dialog picker modes. Compare the primary/footer/more hints; press F1 while changing selection; cycle All/Favorites/Recent with Tab and Alt+1…3; exercise configured favorite/edit/remove hotkeys. | Hints match the active mode, the detail bubble follows the selected row, filter changes preserve the selected path when available, and each configured action fires exactly once. |
| Quick Find multi-select transfer | Open current-folder Quick Find once by typing in Explorer and once with `Ctrl+Alt+L`. In both panels, hold Up/Down and Shift+Up/Down long enough to trigger keyboard repeat; also build contiguous and sparse selections with Shift+click, Ctrl+click, and Shift+Ctrl+H/J/K/L. Verify both Enter and an unmodified click open the selected result. In typed Quick Find, verify the Copy Text submenu puts quoted full path first and uses Ctrl+Enter for it, while Alt+C copies the unquoted full path; Ctrl+C only copies selected search-editor text, and Alt+Enter locates the selected result in Explorer. In `Ctrl+Alt+L`, verify Ctrl+Enter pastes the quoted full path, Alt+V pastes the unquoted full path, and Alt+Enter locates it in Explorer. In both panels, use the new file/folder action submenu or `Ctrl+Shift+C` to copy the selection to the Clipboard, then copy nested results to the current scope folder and move nested results to the current scope folder; include name collisions and a direct child in the move selection. Open Ctrl+Alt+V after the Clipboard action. If AHK/Quicker has an arrow-key hook, keep it enabled while repeating Up/Down navigation. Open Copy To and Move To from both the right-click menu and configured hotkeys; cancel at the target picker. While the target picker is open, press the clipboard hotkey and then close the clipboard popup. | Right-click preserves an existing group, Enter and click invoke the same default-open action, Ctrl+click only toggles selection, held Up/Down repeats at the configured Windows keyboard rate in both Quick Find entry paths, path text uses the selected format in visible order, editor selections retain Ctrl+C priority, Ctrl+Shift+C copies the selected file/folder items regardless of editor selection, the Clipboard action creates a Files entry visible in Ctrl+Alt+V, current-folder copy/move uses Shell collision UI and refreshes results, moving skips items already in the scope root, source order follows the visible Quick Find list, the target picker opens above Quick Find, typing belongs only to the top panel, and the underlying Quick Find session resumes after the upper panels close. |
| Ctrl+G path action and multi-select transfer | Open a normal or standalone Ctrl+G navigation picker. Verify Enter and an unmodified click both open or navigate to the selected folder; Ctrl+click toggles sparse multi-selection without committing. Verify the Paste Path submenu puts quoted full path first and uses Ctrl+Enter for it, Alt+V transfers the unquoted full path, and Alt+Enter locates the selection in Explorer. Also verify the remaining path formats. In the File Transfer submenu, verify Copy Selected Folders to Clipboard is the first/default action and `Ctrl+Shift+C` invokes it. Build contiguous selections with Shift+click or Shift+navigation, then invoke Copy To/Move To by menu and hotkey; cancel at the target picker. Repeat sparse Ctrl+click selection in Copy To/Move To target pickers. | Enter and click invoke the same folder navigation/open action, Ctrl+click only toggles selection in every mode, Ctrl+Enter transfers quoted full paths, Alt+V transfers unquoted full paths, and Alt+Enter reveals the selection in Explorer. The selected-folder Clipboard action writes the visible-order selection and appears in Ctrl+Alt+V's Files tab. The navigation picker submits selected folders in visible order and a target picker suppresses recursive Copy To/Move To requests. |
| Ctrl+Alt+L Quick Find scope | Invoke configurable `Ctrl+Alt+L` with exactly one folder selected in Ctrl+G, Explorer, Desktop, and Everything. In Explorer, repeat with no selection, one selected file, and multiple selected items after navigating in place to a different folder. Repeat the no-single-folder cases while ClipboardX runs elevated, then invoke the shortcut from a non-file-manager app. Finally alternate Ctrl/Alt/Win chords, Ctrl+G, and Ctrl+Alt+V before typing in Explorer/Desktop. | A single selected folder is always the Quick Find scope. Without exactly one selected folder, Explorer and Desktop use the current in-place folder (including the freshly navigated Explorer path); a non-file-manager context falls back to Desktop. Elevated capture behaves the same. Modifier-key releases never leave direct typing permanently unable to start Quick Find. |
| Explorer path monitoring | Keep the FileJump picker open, switch to Explorer, and navigate through several folders using double-click, Back/Forward, the address bar, and—on Windows 11—different tabs. Repeat with several Explorer windows. Close the picker or move foreground away while navigation is still settling. | Each newly active folder appears in the picker once, without UI freezing or a burst of duplicate refreshes. Closing/replacing the picker or Explorer target prevents late results from updating it. |
| Desktop copy/move target | Put recognizable text or an image on the clipboard. On the desktop, select one file, multiple files, one folder, and a mixed file/folder set; invoke ClipboardX Copy To and Move To for each case. Cancel the target picker instead of modifying the files when only testing capture. | Target picker appears without replacing the existing clipboard, adding a clipboard-history entry, or playing internal copy-start/copy-success sounds. No multi-second pause occurs before the picker. |
| Explorer copy/move target | Repeat the Copy To/Move To capture from a normal Explorer window, including a Win11 tabbed window if available. | Selected sources reach the target picker once; no duplicate sound/history entry appears. |
| Quick Find / Ctrl+G metadata after copy or move | Favorite one selected item and note its frequent count. Copy it once, then move it once; include a name collision and choose a renamed destination. | Copy increments the source only and does not clone favorite/frequent metadata. Move removes the old path metadata, preserves the favorite (and Ctrl+G phrase/source label), increments the count at the actual renamed destination, and refreshes the originating panel. Canceled/skipped items do not increment. |
| Elevated broker | Enable run-as-administrator for ClipboardX while Explorer remains unelevated, then repeat desktop and Explorer capture. | The unelevated helper returns the selection, its temporary fallback (if needed) is suppressed by the main process, and the picker opens normally. |
| Empty Explorer selection | Invoke Copy To/Move To with no selected item on desktop and in Explorer. | ClipboardX reports that no source is selected; the clipboard and history remain unchanged. |

## Pass Criteria

- No crash or visible long freeze.
- Popup open, search, single paste, FIFO/LIFO queue paste, paste all, delete/dedup, and file dialog jump all work.
- FIFO order is oldest queued first.
- LIFO order is newest queued first.
- Queue badges and list ordering stay consistent after paste, delete, and dedup.
- Explorer/desktop source capture does not create synthetic clipboard history or notification sounds.
- Explorer navigation monitoring remains responsive when a path read takes longer than one 600ms interval, with no concurrent refresh burst.
- No persistent files are created outside normal ClipboardX data/log/temp behavior.

## Out Of Scope

These checks are intentionally not covered by this quick smoke test:

- installer and update flows;
- all custom file-dialog rules;
- every supported third-party file manager;
- real clipboard-lock contention from other apps;
- multi-monitor DPI edge cases.
