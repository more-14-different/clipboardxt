# Shell Dialog Injection Structure

> Last updated: 2026-08-27

This note defines the managed boundary around the native Shell-dialog bridge used
by FileJump. The runtime DLL names and exported native ABI are unchanged.

## Dependency Direction

```text
FileDialogJumpHelper / current-folder detection
                     |
                     v
          ShellDialogDeepNavigate
             /               \
            v                 v
payload encode/decode   target-process session
                              |
                              v
                 Win32 memory/module/thread APIs
                              |
                              v
             ClipboardXShellNavigate(32).dll
```

## Responsibilities

- `ShellDialogDeepNavigate` is the command coordinator. It validates the dialog
  and path, selects the target-architecture DLL and export, applies the existing
  32-to-64 restriction, interprets the remote exit code, and preserves the
  caller-facing `bool` fallback contract.
- `ShellDialogInjectionSession` owns exactly one target-process handle. It detects
  target architecture, loads/finds the remote DLL, resolves same- and cross-
  architecture exports, owns remote allocations and threads, reads result memory,
  and releases every acquired handle/allocation on all return paths.
- `ShellDialogNavigatePayloadCodec` owns the byte-level managed/native ABI:
  pointer-width-dependent offsets, fixed `WCHAR[520]` storage, truncation with a
  trailing null, and current-folder decoding. It has no WPF or Win32 dependency.

All three types remain internal and keep the existing `ClipboardManager`
namespace. Moving them into `Features/FileJump/ShellDialogInjection/` therefore
does not change call sites or assembly boundaries.

## Preserved Runtime Contract

- navigation export: `ClipboardX_RemoteNavigate`;
- current-folder export: `ClipboardX_RemoteReadCurrentFolder`;
- x86 decorated navigation fallback: `_ClipboardX_RemoteNavigate@4`;
- target DLLs: `ClipboardXShellNavigate.dll` and
  `ClipboardXShellNavigate32.dll`, discovered beside the managed executable;
- payload capacity: one target-width `HWND` followed by `WCHAR[520]`;
- remote navigation/read waits: 15 seconds and 10 seconds respectively;
- unsupported 32-bit caller to 64-bit target still returns failure so
  `FileDialogJumpHelper` can use its established fallback path.

## Verification Checklist

### Automated

- payload length and path offset for 32- and 64-bit targets;
- UTF-16 path round-trip and 519-character truncation/null termination;
- zero-initialized read payload and architecture-specific result decoding;
- empty/truncated result rejection;
- FileJump-focused tests, full test suite, Full/ClipboardOnly/FileJumpOnly builds,
  and full solution build.

### Manual Windows Matrix

- standard x64 Open and Save dialogs navigate to the selected directory;
- current-folder detection/auto-sync still reads the active dialog directory;
- a 32-bit target dialog, when available, exercises the x64-to-x86 PE export path;
- access-denied, missing native DLL, invalid/closed dialog, and native failure all
  return to the existing non-injection fallback without crashing or leaking a
  visible helper process;
- repeated navigation and picker open/close cycles do not leave the target dialog
  hung or ClipboardX unresponsive.

## Deliberately Deferred

`ShellDialogInjectionSession` is now a cohesive remote-process mechanism, but its
cross-architecture PE export reader is still a separable sub-boundary. A later
change may extract and test that parser against synthetic PE memory. Changing
timeout/cancellation behavior, adopting safe-handle wrappers, or changing the
native ABI is also separate behavioral work and requires dedicated runtime tests.
