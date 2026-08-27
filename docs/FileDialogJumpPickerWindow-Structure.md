# FileDialogJumpPickerWindow Structure

> Last updated: 2026-08-27

`FileDialogJumpPickerWindow` keeps WPF coordination in responsibility-named partial
files and delegates presentation-independent decisions to FileJump services.
`FileDialogJumpPickerWindow.xaml.cs` remains constructor/initialization code; shared
fields live in `State.cs`, not in whichever partial happens to use them first.

## Presentation File Map

| File group | Responsibility |
|---|---|
| `xaml.cs`, `State.cs`, `Lifecycle.cs` | Construction and initial binding, shared window state, and WPF lifecycle/cleanup. |
| `Hooks.cs`, `Hooks.Keyboard.cs` | Mouse/keyboard/WinEvent hook installation, callbacks, dismissal, and external editable-focus detection. |
| `Keyboard.cs` | Capture one modifier snapshot, resolve a command, apply it, schedule search refresh, and map printable keys. |
| `Search.Editor.cs`, `Search.Filter.cs`, `Search.Mouse.cs` | Inline editor behavior, candidate filtering/Everything query, and search mouse selection. |
| `Preview.cs` | Detail popup visibility, content synchronization, highlight rendering, and popup placement. |
| `FooterHints.cs` | Bind the prebuilt hint model to WPF controls and toggle the complete help popup. |
| `Filter.cs` | Filter-tab cycling/selection and restoration of the selected path. |
| `Placement.cs`, `Placement.DockFollow.cs` | Initial placement, DPI-aware positioning, focus scheduling, dock following, and owner movement hooks. |
| `ListInteraction.cs`, `ListInteraction.Favorites.cs` | List mouse/selection movement and favorite/recent/phrase management. |
| `RefreshNavigation.cs`, `RefreshNavigation.External.cs`, `RefreshNavigation.ListRefresh.cs` | Commit/navigation, external candidate updates, deferred refresh, and list equivalence/selection restoration. |

There is intentionally no empty `Search.cs` category marker. The directory and
the responsibility-named partials provide that grouping without adding a compile
unit.

## Extracted Class Boundaries

- `Services/FileJump/FileJumpPickerHotkeyMatcher.cs` captures physical modifier
  state once per hook event and owns FileJump panel/action-hotkey matching. Tests
  exercise constructed snapshots without invoking Win32.
- `Services/FileJump/FileJumpPickerHintCatalog.cs` builds mode-dependent primary,
  footer, and expanded-help models. It does not reference WPF controls.
- `Services/FileJump/FileJumpPickerKeyCommandResolver.cs` remains the pure mapping
  from key context to semantic command. The window applies the returned command.

The dependency direction is therefore:

```text
WPF event/hook -> modifier snapshot -> command resolver -> WPF command application
WPF initialization -> hint catalog -> WPF ItemsSource/Text binding
```

## Preserved Behavior

- target-folder, standalone, ordinary dialog, and sticky dialog modes keep their
  existing primary actions, shortcut visibility, subtitle, and five help groups;
- action hotkeys still require the configured key and exact Ctrl/Shift/Alt/Win
  state; the panel modifier keeps its established Ctrl/Alt/Win/Caps rules;
- preview and filter methods keep their existing XAML handler names, so XAML has
  no event-wiring migration;
- runtime localization coverage follows Chinese literals moved from Presentation
  into the hint catalog.

## Verification Checklist

### Automated

- hint catalog tests cover target-folder, standalone, and sticky-dialog modes;
- hotkey matcher tests cover display names, panel rules, key mismatch, and exact
  modifier matching;
- localization coverage scans the extracted hint catalog;
- FileJump-focused tests, complete tests, Full/ClipboardOnly/FileJumpOnly builds,
  and the complete solution build pass.

### Manual

- open each picker mode and compare the primary/footer/expanded help content;
- use F1 while moving selection and verify the detail popup follows or closes;
- cycle All/Favorites/Recent with Tab and Alt+1…3 and verify the selected path is
  restored when still present;
- exercise configured favorite/edit/remove hotkeys, including a no-modifier
  remove key while search text is present.

## Change Rules

- Do not put shared state or unrelated handlers back into a convenient partial.
- Name a partial after the WPF responsibility actually contained in it.
- Extract a class only when behavior can be expressed without direct control
  access or when it owns a real resource/lifecycle boundary.
- Do not retain empty partial classes as category markers.
