# Remote PE Export Reader Design

> Date: 2026-08-27
>
> Status: approved in chat; implementation not started

## Context

`ShellDialogInjectionSession` owns one target-process handle and currently also
contains the byte-level parser used to locate exports in a remote module. The
parser is needed when a 64-bit ClipboardX process injects the 32-bit native bridge
into a 32-bit file-dialog host; the same-architecture path continues to calculate
an RVA from a locally loaded module.

The current parser is about 110 lines inside a class that also opens processes,
allocates and writes remote memory, loads modules, creates remote threads, reads
results, enumerates modules, and releases handles. It has no direct automated
tests. This makes PE-format correctness and remote-process lifetime behavior
change together even though they are separate responsibilities.

The Microsoft PE/COFF specification defines the export name pointer and ordinal
tables as parallel arrays, with the ordinal providing an unbiased index into the
export address table. It also distinguishes a direct export RVA from a forwarder
RVA by whether that RVA lies inside the export data-directory range:

- <https://learn.microsoft.com/en-us/windows/win32/debug/pe-format>

The current parser does not retain the export-directory size and therefore cannot
make that distinction. For intended ClipboardX exports and the locally inspected
32-bit `kernel32!LoadLibraryW`, the target is currently a direct export. The new
boundary must nevertheless avoid treating forwarder text as executable code.

## Goals

1. Give remote PE export inspection one class with a format-focused contract.
2. Make PE32 and PE32+ parsing testable with synthetic remote memory.
3. Keep process handles, module enumeration, memory allocation, remote threads,
   and logging policy in `ShellDialogInjectionSession`.
4. Preserve the native ABI, native DLL names, export names, same-architecture
   local-RVA path, wait durations, and caller-facing boolean fallback behavior.
5. Reject malformed, out-of-range, unreadable, and forwarded results safely.

## Non-Goals

- Resolving forwarded exports recursively across remote modules.
- Changing `ClipboardXShellNavigate.dll` or `ClipboardXShellNavigate32.dll`.
- Replacing raw handles with safe-handle types.
- Changing injection permissions, timeouts, cancellation, logging destinations,
  or fallback strategy order.
- Refactoring file-dialog detection or picker refresh/navigation in the same
  implementation change.

## Selected Design

### `IRemoteMemoryReader` and `RemoteProcessMemoryReader`

Add an internal, minimal read-only abstraction in the Shell-dialog injection
feature directory:

```csharp
internal interface IRemoteMemoryReader
{
    bool TryRead(IntPtr address, byte[] destination);
}
```

It represents only the capability required by the PE reader. It does not expose a
process handle, allocation, write, module, or thread operation.

`RemoteProcessMemoryReader` is an internal sealed production adapter. It receives
the session's target-process handle, does not close or otherwise own that handle,
and implements reads with `ReadProcessMemory`. A read succeeds only when the API
succeeds and reports exactly the destination length. Synthetic tests provide an
in-memory implementation. The session remains the sole owner that closes the
process handle.

### `RemotePeExportReader`

Add an internal sealed class constructed with `IRemoteMemoryReader`. Its only
operation is:

```csharp
RemotePeExportLookupResult FindByName(
    IntPtr moduleBase,
    string exportName);
```

The reader:

1. validates the DOS signature and reads `e_lfanew`;
2. validates the PE signature and optional-header magic;
3. locates the export data-directory entry for PE32 or PE32+;
4. reads the export directory, including both RVA and size;
5. validates counts and table-address arithmetic before allocating buffers;
6. reads the name-pointer and ordinal tables;
7. compares null-terminated ASCII export names exactly and case-sensitively;
8. validates the selected ordinal against the export address-table entry count;
9. classifies the selected RVA as a direct address or forwarder according to the
   export data-directory range.

The reader has no dependency on WPF, `ShellNavigateLog`, module enumeration, or
remote-thread operations.

### Result Contract

Use an explicit internal result instead of overloading `IntPtr.Zero` with every
failure reason:

```csharp
internal enum RemotePeExportLookupStatus
{
    Found,
    Forwarded,
    NotFound,
    InvalidImage,
    ReadFailed,
}

internal readonly record struct RemotePeExportLookupResult
{
    public RemotePeExportLookupStatus Status { get; }
    public IntPtr Address { get; }
    public string? Forwarder { get; }

    private RemotePeExportLookupResult(
        RemotePeExportLookupStatus status,
        IntPtr address,
        string? forwarder)
    {
        Status = status;
        Address = address;
        Forwarder = forwarder;
    }

    public static RemotePeExportLookupResult Found(IntPtr address) =>
        address == IntPtr.Zero
            ? throw new ArgumentOutOfRangeException(nameof(address))
            : new(RemotePeExportLookupStatus.Found, address, null);

    public static RemotePeExportLookupResult Forwarded(string forwarder) =>
        string.IsNullOrEmpty(forwarder)
            ? throw new ArgumentException("Forwarder is required.", nameof(forwarder))
            : new(RemotePeExportLookupStatus.Forwarded, IntPtr.Zero, forwarder);

    public static RemotePeExportLookupResult Failure(
        RemotePeExportLookupStatus status)
    {
        if (status is RemotePeExportLookupStatus.Found
            or RemotePeExportLookupStatus.Forwarded)
            throw new ArgumentOutOfRangeException(nameof(status));
        return new(status, IntPtr.Zero, null);
    }
}
```

Invariants:

- `Found` has a non-zero `Address` and no forwarder text.
- `Forwarded` has forwarder text and a zero address.
- all other states have a zero address and no forwarder text.
- malformed sizes, counts, ordinals, offsets, integer overflow, unterminated
  names, and invalid signatures return a failure status rather than throwing.

The constructor is private and the three named factories enforce these
invariants. `Failure` accepts only `NotFound`, `InvalidImage`, or `ReadFailed`.

## Integration With `ShellDialogInjectionSession`

`ShellDialogInjectionSession` remains the facade used by
`ShellDialogDeepNavigate`.

- `ResolveExport` keeps the same signature and same-architecture behavior.
- Cross-architecture lookup delegates to `RemotePeExportReader`.
- `FindCrossArchitectureExport` also delegates to the reader, preserving the x86
  decorated-name fallback used by the navigation export.
- A `Found` result returns its address.
- `Forwarded`, `NotFound`, `InvalidImage`, and `ReadFailed` return
  `IntPtr.Zero`; the session may emit a concise diagnostic but does not make the
  format reader responsible for logging.

The unsupported forwarder case is deliberately fail-closed. Returning the address
of the forwarder string, as the current parser can do, is not a valid executable
target. Recursive forwarder resolution is separate behavioral work.

After extraction, the session should contain remote-process lifecycle and Win32
mechanics, not DOS/PE header offsets or export-table traversal.

## Data Flow

```text
ShellDialogDeepNavigate
        |
        v
ShellDialogInjectionSession.ResolveExport
        |
        +-- same architecture --> local DLL RVA mapping
        |
        `-- cross architecture --> RemotePeExportReader
                                      |
                                      v
                               IRemoteMemoryReader
                                      |
                                      v
                              ReadProcessMemory
```

The reader never retains a module base or result between calls. The session owns
the process handle for the entire lookup and disposes it using the existing
lifecycle.

## Defensive Bounds

The implementation must define small, explicit upper bounds before allocating or
reading variable-size data. At minimum:

- treat zero named exports as `NotFound`, and reject a name count whose pointer
  or ordinal table byte length overflows an `int` or exceeds 65,536 entries;
- reject an ordinal outside the export address-table entry count;
- reject address addition that overflows the signed native-address range;
- read `SizeOfImage` and require headers, the complete export-directory range,
  tables, strings, function entries, and direct function RVAs to remain inside
  both the 32-bit RVA space and the mapped image;
- cap each export-name and forwarder-string read at 1,024 bytes and require a
  null terminator;
- if an exact block read crosses an unreadable boundary, fall back to bounded
  byte reads so a terminator before that boundary remains valid;
- stop forwarder text at the export-directory end even when the image contains
  readable bytes beyond it;
- require a non-zero export RVA and sufficient optional-header data for the
  selected PE format;
- classify a forwarder only with a non-overflowing export-directory end address.

These checks are parser safety, not a new recovery strategy. Invalid data remains
a failed lookup and follows the existing navigation fallback.

## Testing Strategy

Add focused tests under `tests/ClipboardX.Tests/FileJump/` using a synthetic
address-space reader. Tests must cover:

1. direct named export in PE32;
2. direct named export in PE32+;
3. exact, case-sensitive name matching and a missing name;
4. invalid DOS and PE signatures;
5. unsupported optional-header magic and absent export directory;
6. read failure at each structural stage, represented with table-driven cases
   where practical;
7. zero, size-overflowing, and over-limit name counts;
8. ordinal outside the export address table;
9. unterminated/over-limit export name;
10. forwarder RVA recognition and forwarder string extraction;
11. forwarder text read failure or missing terminator;
12. address-addition overflow;
13. `SizeOfImage`/RVA range rejection, a terminator immediately before an
    unreadable boundary, and a forwarder terminator outside the export range.

Existing `ShellDialogNavigatePayloadCodecTests` continue to cover the managed/
native payload ABI. No test should inject into a live process as part of the
ordinary unit suite.

## Verification Matrix

### Automated

- new `RemotePeExportReader` focused tests;
- all Shell-dialog injection and FileJump-focused tests;
- complete `ClipboardX.Tests` suite;
- Full, ClipboardOnly, and FileJumpOnly Release builds;
- complete solution Release build;
- `git diff --check` and native DLL output-location check.

### Manual Windows Regression

- x64 Open and Save dialogs navigate and report current folders;
- an available 32-bit application exercises x64-to-x86 DLL loading and both
  ClipboardX native exports;
- missing DLL, access denied, closed dialog, and unsupported lookup fail into the
  existing navigation fallback without a crash or hang;
- repeated navigation and picker close/open cycles do not leave target dialogs or
  ClipboardX unresponsive.

The implementation can be committed after automated verification. The manual
matrix remains explicitly pending unless it is actually executed.

## Follow-On Boundaries

This change intentionally leaves two audited candidates for later phases:

1. split `FileDialogJumpHelper.Detection` into classification policy and
   HWND/ancestor/popup resolution while preserving its static facade;
2. model picker commit intent before extracting asynchronous navigation and
   external-refresh coordination from `RefreshNavigation`.

Neither is part of the remote PE reader implementation.
