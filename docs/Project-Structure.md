# Project Structure

The repository separates buildable products from repository-level tooling and packaging:

```text
clipboardx/
├─ src/
│  ├─ ClipboardX.Windows/
│  ├─ ClipboardX.Core/
│  └─ ClipboardX.Mac/
├─ tests/
│  └─ ClipboardX.Tests/
├─ native/
├─ packaging/windows/
├─ tools/
├─ scripts/
└─ docs/
```

## Boundaries

- `src/ClipboardX.Windows/` is the main WPF project. Its project directory is also its default MSBuild source boundary; repository-level projects and artifacts must not be pulled into it with broad compile globs.
- `Presentation/` groups WPF files by window or shared UI component. Partial files for one window stay together.
- `Features/` contains cohesive Windows product capabilities that already have a clear ownership boundary. `Features/FileJump/ExplorerPathResolution/` separates Shell catalog, single-window resolution, and merge policy from the general multi-manager collector. `Features/FileJump/ShellDialogInjection/` separates command coordination, remote-process ownership, and the native payload ABI. Moving a file here must not imply a namespace or assembly change.
- `Services/` contains application services. Cohesive state machines and policies use a capability directory such as `BatchPaste/`, `Clipboard/`, `ExplorerSelection/`, `FileJump/`, `Foreground/`, `Keyboard/`, `Navigation/`, `Paste/`, `Popup/`, `Preview/`, or `Search/`; new generic catch-all directories should be avoided.
- `Platform/Windows/` contains Windows-only interop and platform mechanisms. Shell COM ABI and desktop-view access live under `Platform/Windows/Shell/`, separate from selection policy and clipboard fallback behavior.
- `Infrastructure/` contains deployment and other non-UI application infrastructure.
- `src/ClipboardX.Core/` is currently consumed by `ClipboardX.Mac`; the Windows history/search implementation remains separate.
- `tests/ClipboardX.Tests/` tests the Windows project and should gradually mirror its feature/component groupings.
- `native/`, `packaging/`, `tools/`, and `scripts/` remain repository-level because they are not source inputs of the WPF project.

## Change Rules

1. Keep path-only moves separate from namespace changes and behavior changes.
2. Update the solution, project references, XAML resource URIs, release workflow, packaging scripts, tools, and documentation in the same path-migration change.
3. Preserve the runtime output contract for native DLLs and the `Sounds/` directory.
4. Do not create a new class library solely to make the directory tree look cleaner. Add a project boundary only when ownership and dependency direction are enforceable.
5. Keep all partial files for a class in one component directory until behavior has been extracted into independent types.
6. Do not retain empty partial classes as category markers. Directory names and structure documents carry that information without adding compile units.

## Living Engineering Notes

- `Performance-Tuning-Backlog.md` records measured or code-backed optimization opportunities that are intentionally deferred to separately scoped work.
- `Paste-Latency-Baseline.md` is the focused architecture and measurement baseline for clipboard and file-jump paste latency.
- `Explorer-Selection-Structure.md` records the Shell/automation/clipboard fallback boundaries used by Explorer copy-to and move-to commands.
- `Explorer-Path-Monitoring-Structure.md` records the background STA, single-flight and Shell path-resolution boundaries used while a FileJump picker follows Explorer navigation.
- `Shell-Dialog-Injection-Structure.md` records the managed/native ABI, target-process ownership, fallback invariants, and runtime regression matrix for native Shell-dialog navigation.
- `FileDialogJumpPickerWindow-Structure.md` maps picker partial files and the extracted hint/hotkey/command boundaries.

## Validation Checklist

- Build `Full`.
- Build `ClipboardOnly`.
- Build `FileJumpOnly`.
- Run `ClipboardX.Tests`.
- Build the solution so `ClipboardX.Core`, `ClipboardX.Mac`, and tools are covered.
- When rebuilding the solution after switching `ClipboardXProduct` variants,
  shut down reused build servers and use solution-level `-m:1`; the Windows
  project is instantiated both directly and through the test reference with
  different properties, and parallel WPF rebuilds can race on its shared `obj`.
- Verify WPF resource dictionaries and the output `Sounds/` layout.
- Verify native DLL discovery for non-clipboard builds.
- Validate publish output and Inno Setup paths before a release.
