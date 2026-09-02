# Shell Dialog Injection Structure

> Last updated: 2026-09-02

This note defines the managed boundary around the native Shell-dialog bridge used
by FileJump. Runtime DLL names remain stable; the release export extends the native
ABI with an explicit module-lifetime operation.

## Dependency Direction

```text
FileDialogJumpHelper / current-folder detection
                     |
                     v
          ShellDialogDeepNavigate
             /               \
            v                 v
payload encode/decode   target-process session
                         /                 \
                        v                   v
            remote PE export reader   module/thread/lifetime
                        |                   |
                        v                   v
             exact-read capability   Win32 process APIs
                        |
                        v
             process-memory adapter
                        |
                        v
               ReadProcessMemory

The session ultimately invokes `ClipboardXShellNavigate(32).dll`; the PE reader
does not depend on the session, Win32, WPF, logging, modules, or remote threads.
```

## Responsibilities

- `ShellDialogDeepNavigate` is the command coordinator. It validates the dialog
  and path, selects the target-architecture DLL and export, applies the existing
  32-to-64 restriction, interprets the remote exit code, and preserves the
  caller-facing `bool` fallback contract.
- `ShellDialogInjectionSession` owns exactly one target-process handle. It detects
  target architecture, loads/finds the remote DLL, resolves same- and cross-
  architecture exports through the reader, owns remote allocations and threads,
  reads result memory through the adapter, and owns one module reference per
  session. Completed calls release that reference through the native release
  export; timed-out calls deliberately retain remote memory and the module rather
  than risking use-after-free in the target process.
- `ShellDialogNavigatePayloadCodec` owns the byte-level managed/native ABI:
  pointer-width-dependent offsets, fixed `WCHAR[520]` storage, truncation with a
  trailing null, and current-folder decoding. It has no WPF or Win32 dependency.
- `RemotePeExportReader` owns DOS, PE32/PE32+, export-directory, name/ordinal and
  function-table parsing. It validates remote sizes and arithmetic before
  allocation, constrains every RVA to `SizeOfImage`, caps names at 65,536 and
  strings at 1,024 bytes, and returns an explicit lookup result instead of
  logging or throwing for untrusted bytes.
- `RemotePeExportLookupResult` distinguishes direct, forwarded, missing, malformed
  and unreadable exports while enforcing address/forwarder invariants.
- `IRemoteMemoryReader` is the format reader's only external capability.
  `RemoteProcessMemoryReader` implements it with exact-length
  `ReadProcessMemory` calls and does not own or close the session's process handle.

All types remain internal and keep the existing `ClipboardManager`
namespace. Moving them into `Features/FileJump/ShellDialogInjection/` therefore
does not change call sites or assembly boundaries.

## Preserved Runtime Contract

- navigation export: `ClipboardX_RemoteNavigate`;
- current-folder export: `ClipboardX_RemoteReadCurrentFolder`;
- release export: `ClipboardX_RemoteRelease`, which uses
  `FreeLibraryAndExitThread` so its remote thread cannot return into unmapped code;
- x86 decorated navigation fallback: `_ClipboardX_RemoteNavigate@4`;
- target DLLs: `ClipboardXShellNavigate.dll` and
  `ClipboardXShellNavigate32.dll`, discovered beside the managed executable;
- payload capacity: one target-width `HWND` followed by `WCHAR[520]`;
- remote navigation/read waits: 15 seconds and 10 seconds respectively;
- successful native hook work crosses a synchronous dialog-thread barrier before
  the exported call returns, so no hook callback remains in the DLL at release;
- hook or barrier timeouts return a dedicated unsafe-to-unload status; the managed
  lease then keeps the module mapped instead of risking a callback into freed code;
- a legacy module already resident in a target process is reused without acquiring
  another reference, preventing repeated leaks until that host naturally restarts;
- unsupported 32-bit caller to 64-bit target still returns failure so
  `FileDialogJumpHelper` can use its established fallback path.

## Verification Checklist

### Automated

- payload length and path offset for 32- and 64-bit targets;
- UTF-16 path round-trip and 519-character truncation/null termination;
- zero-initialized read payload and architecture-specific result decoding;
- empty/truncated result rejection;
- synthetic PE32/PE32+ direct export resolution and case-sensitive lookup;
- malformed signatures, headers, counts, ordinals, tables, bounded strings and
  address/image-boundary rejection without remote allocations;
- adaptive exact reads for a terminator at a readable boundary and strict
  forwarder termination inside the export-directory range;
- forwarded-export classification that returns text but no executable address;
- exact current-process memory reads through the non-owning Win32 adapter;
- session-owned module-reference release in the current process, including the
  native `FreeLibraryAndExitThread` export;
- FileJump-focused tests, full test suite, Full/ClipboardOnly/FileJumpOnly builds,
  and full solution build.

### Manual Windows Matrix

Status: pending; the automated suite and build matrix do not substitute for
interactive x64/x86 dialog injection checks.

- standard x64 Open and Save dialogs navigate to the selected directory;
- current-folder detection/auto-sync still reads the active dialog directory;
- a 32-bit target dialog, when available, exercises the x64-to-x86 PE export path;
- access-denied, missing native DLL, invalid/closed dialog, and native failure all
  return to the existing non-injection fallback without crashing or leaking a
  visible helper process;
- repeated navigation and picker open/close cycles do not leave the target dialog
  hung or ClipboardX unresponsive.

## Deliberately Deferred

Cross-architecture PE inspection is now separated and synthetic-memory tested.
Recursive forwarded-export resolution remains deferred; forwarded exports fail
closed rather than treating their text as executable code. Timeout/cancellation
behavior, safe-handle adoption, and native ABI changes are also separate
behavioral work and require dedicated runtime tests.
