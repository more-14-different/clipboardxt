# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Build & Run

- **Development:** `dotnet run --project src/ClipboardX.Windows/ClipboardX.Windows.csproj` (requires .NET 8 SDK, Windows)
- **Release publish (framework-dependent):** `dotnet publish src/ClipboardX.Windows/ClipboardX.Windows.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -o ./out/fdd`
- **Release publish (self-contained):** add `-p:SelfContained=true -p:EnableCompressionInSingleFile=true -o ./out/sc`
- **Native DLLs:** `powershell -ExecutionPolicy Bypass -File native/ShellNavigate/build.ps1` (requires MSVC Build Tools)
- **Tests:** `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj`

## Product Flavors

Controlled by MSBuild property `ClipboardXProduct` (default `Full`):

| Flavor | Output | Defines |
|--------|--------|---------|
| `Full` | `ClipboardX.exe` | `CLIPX_FULL`, `CLIPX_CLIPBOARD`, `CLIPX_FILEJUMP` |
| `ClipboardOnly` | `ClipboardX-clipboard.exe` | `CLIPX_CLIPBOARD` |
| `FileJumpOnly` | `ClipboardX-filejump.exe` | `CLIPX_FILEJUMP` |

Conditional compilation (`#if CLIPX_CLIPBOARD`, `#if CLIPX_FILEJUMP`) gates features throughout the codebase. When modifying code, be aware that some files compile to multiple flavors.

## Architecture

**Windows system tray utility** -- not a standard WPF app. Uses `ShutdownMode="OnExplicitShutdown"`, a system tray `NotifyIcon`, and a non-activating popup (`WS_EX_NOACTIVATE`) that appears on hotkey press without stealing focus.

### Entry flow
`App.OnStartup()` → `AppPaths.Initialize()` → `AppSettings.Load()` → mutex check → theme → `PopupWindow` creation → global hotkeys → tray icon → background update check.

### Core subsystems
- **Clipboard history:** `ClipboardHistoryStore` (SQLite/WAL at `Data/clipboard_history.db`), `ClipboardEntry`, `ClipboardGate`
- **PopupWindow** (`src/ClipboardX.Windows/Presentation/Popup/PopupWindow.xaml.cs`, ~264KB): Central UI with low-level keyboard/mouse hooks. Split into partial classes: `PopupWindow.KeyboardHook.cs`, `PopupWindow.MouseHook.cs`
- **File dialog jump:** `src/ClipboardX.Windows/Features/FileJump/FileDialogJumpHelper` + `FileManagerPathCollector` -- multi-strategy path reading from Explorer (COM `Shell.Application.Windows`), Total Commander (messages), XYplorer (WM_COPYDATA), Directory Opus, WPS, and generic `#32770` dialogs via UI Automation
- **Shell injection:** `src/ClipboardX.Windows/Features/FileJump/ShellDialogDeepNavigate` injects native DLL into `#32770` dialogs to call `IShellBrowser::BrowseObject` for deep navigation. The native C++ DLL is at `native/ShellNavigate/ClipboardXShellNavigate.cpp`
- **Everything IPC:** `src/ClipboardX.Windows/Services/ExplorerQuickFind/EverythingIpc` + `src/ClipboardX.Windows/Services/ExplorerQuickFind/ExplorerQuickFindController` -- uses voidtools `Everything64.dll` SDK for fast file search from Explorer
- **Settings:** `src/ClipboardX.Windows/Models/AppSettings.cs` (~36KB) -- JSON persistence, `ShallowCopy()` for change tracking, `Load()` with migration

### Repository layout

- `src/ClipboardX.Windows/` -- main WPF product; UI partial families are grouped by component under `Presentation/`.
- `src/ClipboardX.Core/` -- cross-platform storage/search types currently consumed by the Mac project.
- `src/ClipboardX.Mac/` -- Avalonia macOS application.
- `tests/ClipboardX.Tests/` -- Windows application tests.
- `native/` -- native Everything SDK and ShellNavigate code.
- `packaging/windows/` -- Inno Setup packaging.
- `tools/` and `scripts/` -- development utilities and operational scripts.

Keep namespaces stable when moving files. A directory move and a class/namespace refactor should be separate changes.

## Data Storage

- **Portable mode:** `Data\` folder next to exe (default)
- **Installed mode:** `%LocalAppData%\ClipboardX\`
- SQLite WAL for clipboard history, JSON for settings and custom file dialog rules

## Cross-platform projects

`src/ClipboardX.Mac/` is a separate Avalonia application and references `src/ClipboardX.Core/`. The Windows WPF project does not currently reference `ClipboardX.Core`; do not assume the two history-store implementations are interchangeable. File dialog jump remains Windows-only.

## Release Process

1. Update version in `src/ClipboardX.Windows/ClipboardX.Windows.csproj` `<Version>`
2. Update `CHANGELOG.md` with new version entry (GitHub Release auto-extracts from this)
3. Update `README.md` version history section
4. Commit, tag `v*`, push tag → triggers `.github/workflows/release.yml` CI
5. CI builds all 3 flavors, creates installers via Inno Setup, publishes GitHub Release
