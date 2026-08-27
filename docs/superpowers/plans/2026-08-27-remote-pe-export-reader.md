# Remote PE Export Reader Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Extract remote PE export inspection from `ShellDialogInjectionSession` into a bounded, synthetic-memory-tested reader while preserving Shell-dialog injection behavior.

**Architecture:** `RemotePeExportReader` consumes only `IRemoteMemoryReader` and returns an invariant-preserving lookup result. `RemoteProcessMemoryReader` is a non-owning `ReadProcessMemory` adapter; `ShellDialogInjectionSession` remains the process/module/thread lifecycle owner and delegates cross-architecture parsing to the reader.

**Tech Stack:** C# 12, .NET 8, Windows P/Invoke, xUnit, WPF solution build matrix.

**Spec:** `docs/superpowers/specs/2026-08-27-remote-pe-export-reader-design.md`

## Global Constraints

- Keep `ClipboardX_RemoteNavigate`, `ClipboardX_RemoteReadCurrentFolder`, and `_ClipboardX_RemoteNavigate@4` unchanged.
- Keep `ClipboardXShellNavigate.dll` and `ClipboardXShellNavigate32.dll` beside the managed executable.
- Keep the same-architecture local-DLL RVA path and 15/10 second remote-call waits unchanged.
- `ShellDialogInjectionSession` remains the sole owner that closes the process handle.
- The production memory reader is non-owning and succeeds only after an exact-length read.
- Export-name tables are capped at 65,536 entries; export and forwarder strings are capped at 1,024 bytes and must be null terminated.
- Forwarded exports are identified and fail closed; recursive forwarder resolution is out of scope.
- File-dialog detection and picker refresh/navigation are not modified in this implementation.
- Use `apply_patch` for source and document edits; preserve unrelated worktree changes if any appear.

## File Map

- Create `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/IRemoteMemoryReader.cs`: minimal exact-read capability.
- Create `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportLookupResult.cs`: status/result contract and invariant-enforcing factories.
- Create `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportReader.cs`: DOS/PE/export-table parsing only.
- Create `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemoteProcessMemoryReader.cs`: non-owning `ReadProcessMemory` adapter.
- Modify `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/ShellDialogInjectionSession.cs`: construct the reader, delegate cross-architecture lookups and payload readback, remove PE offsets/parser and the local `ReadProcessMemory` declaration.
- Create `tests/ClipboardX.Tests/FileJump/RemotePeExportReaderTests.cs`: synthetic PE32/PE32+ and malformed-image tests.
- Create `tests/ClipboardX.Tests/FileJump/RemoteProcessMemoryReaderTests.cs`: exact native-memory adapter test against the current process.
- Modify `docs/Shell-Dialog-Injection-Structure.md`: document the new format/platform boundary and completed deferred item.
- Modify `docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md`: check completed steps as evidence accumulates.

---

### Task 1: Result Contract and Direct PE32/PE32+ Lookup

**Files:**
- Create: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/IRemoteMemoryReader.cs`
- Create: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportLookupResult.cs`
- Create: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportReader.cs`
- Create: `tests/ClipboardX.Tests/FileJump/RemotePeExportReaderTests.cs`

**Interfaces:**
- Consumes: `IRemoteMemoryReader.TryRead(IntPtr address, byte[] destination)`.
- Produces: `RemotePeExportReader.FindByName(IntPtr moduleBase, string exportName)` returning `RemotePeExportLookupResult`.
- Produces statuses: `Found`, `Forwarded`, `NotFound`, `InvalidImage`, `ReadFailed`.

- [x] **Step 1: Add direct-lookup tests and a synthetic address space**

Create a test-local reader backed by one byte array. It maps arbitrary reads from
`0x10000000` into that array and can mark an exact RVA as unreadable:

```csharp
private sealed class SyntheticRemoteMemory : IRemoteMemoryReader
{
    private const long BaseValue = 0x10000000;
    private readonly byte[] _image = new byte[0x4000];
    private readonly HashSet<long> _failedAddresses = [];

    public IntPtr ModuleBase => new(BaseValue);
    public Span<byte> Image => _image;

    public bool TryRead(IntPtr address, byte[] destination)
    {
        var absolute = address.ToInt64();
        if (_failedAddresses.Contains(absolute)) return false;
        var offset = absolute - BaseValue;
        if (offset < 0 || offset > _image.Length - destination.Length) return false;
        _image.AsSpan((int)offset, destination.Length).CopyTo(destination);
        return true;
    }

    public void FailAtRva(uint rva) => _failedAddresses.Add(BaseValue + rva);
}
```

Add `BuildImage(bool pe32Plus, string exportName, uint functionRva)` which writes:

- `MZ` at RVA `0x0000`, `e_lfanew = 0x80` at DOS offset 60;
- `PE\0\0` and a COFF optional-header size at RVA `0x0080`;
- optional-header magic `0x10B` or `0x20B`;
- export data-directory RVA `0x400`, size `0x100`, at optional-header offset 96 or 112;
- one function, one name pointer and one ordinal in the export directory;
- function/name/ordinal tables at RVAs `0x700`, `0x500`, and `0x600`;
- the ASCII export name at RVA `0x800` and direct function RVA `0x2000`.

Tests:

```csharp
[Theory]
[InlineData(false)]
[InlineData(true)]
public void FindByName_ReturnsDirectAddress_ForPe32AndPe32Plus(bool pe32Plus)
{
    var memory = BuildImage(pe32Plus, "TargetExport", 0x2000);
    var reader = new RemotePeExportReader(memory);

    var result = reader.FindByName(memory.ModuleBase, "TargetExport");

    Assert.Equal(RemotePeExportLookupStatus.Found, result.Status);
    Assert.Equal(new IntPtr(memory.ModuleBase.ToInt64() + 0x2000), result.Address);
    Assert.Null(result.Forwarder);
}

[Fact]
public void FindByName_IsCaseSensitive_AndReturnsNotFound()
{
    var memory = BuildImage(false, "TargetExport", 0x2000);
    var result = new RemotePeExportReader(memory)
        .FindByName(memory.ModuleBase, "targetexport");

    Assert.Equal(RemotePeExportLookupStatus.NotFound, result.Status);
    Assert.Equal(IntPtr.Zero, result.Address);
}
```

Also test result factories reject a zero found address, empty forwarder, and
`Failure(Found)`/`Failure(Forwarded)`.

- [x] **Step 2: Run the focused tests and capture the expected red state**

Run:

```powershell
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-restore --filter FullyQualifiedName~RemotePeExportReaderTests --nologo
```

Expected: compilation fails because `IRemoteMemoryReader`,
`RemotePeExportReader`, and the lookup result types do not exist.

- [x] **Step 3: Implement the result and reader skeleton**

`IRemoteMemoryReader.cs`:

```csharp
namespace ClipboardManager;

internal interface IRemoteMemoryReader
{
    bool TryRead(IntPtr address, byte[] destination);
}
```

`RemotePeExportLookupResult.cs` must use the exact status names from the spec and
a private constructor. `Found`, `Forwarded`, and `Failure` enforce the documented
invariants; `Failure` accepts only `NotFound`, `InvalidImage`, and `ReadFailed`.

Implement `RemotePeExportReader` with these constants and helpers:

```csharp
private const int DosHeaderSize = 64;
private const int PeAndCoffHeaderSize = 24;
private const int ExportDirectorySize = 40;
private const int MaxOptionalHeaderSize = 4096;
private const uint MaxExportNames = 65_536;
private const int MaxAsciiStringBytes = 1024;

private bool TryRead(IntPtr address, int length, out byte[] bytes);
private static bool TryAdd(IntPtr baseAddress, uint offset, out IntPtr address);
private static RemotePeExportLookupResult Invalid();
private static RemotePeExportLookupResult ReadFailed();
```

For the initial green state, implement valid PE32/PE32+ parsing, table reads,
exact null-terminated ASCII comparison, ordinal lookup, direct address creation,
and `NotFound`. Read the 24-byte PE/COFF header first, obtain
`SizeOfOptionalHeader` at offset 20, then read exactly that many optional-header
bytes. Do not yet implement all malformed/bounds/forwarder cases in Task 2.

- [x] **Step 4: Run the focused tests and verify green**

Run the same focused command. Expected: all Task 1 tests pass with zero failures.

- [x] **Step 5: Commit the independently working parser core**

```powershell
git add -- 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/IRemoteMemoryReader.cs' 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportLookupResult.cs' 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportReader.cs' 'tests/ClipboardX.Tests/FileJump/RemotePeExportReaderTests.cs' 'docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md'
git commit -m 'refactor: extract remote pe export reader'
```

---

### Task 2: Malformed Image Bounds and Forwarder Classification

**Files:**
- Modify: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportReader.cs`
- Modify: `tests/ClipboardX.Tests/FileJump/RemotePeExportReaderTests.cs`

**Interfaces:**
- Consumes and preserves Task 1 signatures.
- Produces deterministic `InvalidImage`, `ReadFailed`, and `Forwarded` results
  without throwing for untrusted remote bytes.

- [x] **Step 1: Add failing defensive-format tests**

Extend the synthetic fixture with `WriteUInt16`, `WriteUInt32`, `WriteInt32`,
`WriteAscii`, and raw span access. Add tests covering:

```csharp
[Theory]
[InlineData(0x0000u)]
[InlineData(65_537u)]
[InlineData(uint.MaxValue)]
public void FindByName_RejectsInvalidNameCounts(uint count)
{
    var memory = BuildImage(false, "TargetExport", 0x2000);
    memory.WriteUInt32(0x400 + 24, count);

    var result = new RemotePeExportReader(memory)
        .FindByName(memory.ModuleBase, "TargetExport");

    Assert.Equal(
        count == 0
            ? RemotePeExportLookupStatus.NotFound
            : RemotePeExportLookupStatus.InvalidImage,
        result.Status);
}

[Fact]
public void FindByName_RecognizesForwarderInsideExportDirectory()
{
    var memory = BuildImage(false, "TargetExport", 0x450);
    memory.WriteAscii(0x450, "KERNELBASE.TargetExport", nullTerminate: true);

    var result = new RemotePeExportReader(memory)
        .FindByName(memory.ModuleBase, "TargetExport");

    Assert.Equal(RemotePeExportLookupStatus.Forwarded, result.Status);
    Assert.Equal("KERNELBASE.TargetExport", result.Forwarder);
    Assert.Equal(IntPtr.Zero, result.Address);
}
```

Add separate tests for invalid MZ, invalid PE signature, negative `e_lfanew`,
unsupported optional magic, too-small/over-limit optional header, zero export RVA
or size, failed reads at DOS/PE/optional/export/table/name/function/forwarder
locations, ordinal `>= NumberOfFunctions`, unterminated 1,024-byte name and
forwarder, export range overflow, and module-address addition overflow.

- [x] **Step 2: Run focused tests and verify the new cases fail**

Run the Task 1 focused command. Expected: new cases fail because the initial
reader does not yet distinguish every malformed/read/forwarder condition.

- [x] **Step 3: Implement all defensive checks in one format boundary**

Implement these exact status rules:

- failed `IRemoteMemoryReader.TryRead` at any required address → `ReadFailed`;
- valid image with zero named exports or no exact name → `NotFound`;
- malformed signature/header/size/count/address/ordinal/string → `InvalidImage`;
- function RVA in `[exportRva, exportRva + exportSize)` with valid ASCII target →
  `Forwarded`;
- valid function RVA outside that range and non-zero checked address → `Found`.

Use checked arithmetic before buffer allocation. Read ASCII strings in bounded
chunks without reading more than 1,024 bytes and require a null byte. Do not catch
`OutOfMemoryException`; prevent oversized allocations through count and checked
length validation.

- [x] **Step 4: Verify focused green and run all Shell-dialog tests**

```powershell
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-restore --filter 'FullyQualifiedName~RemotePeExportReaderTests|FullyQualifiedName~ShellDialogNavigatePayloadCodecTests' --nologo
```

Expected: zero failed tests.

- [x] **Step 5: Commit the defensive parser behavior**

```powershell
git add -- 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemotePeExportReader.cs' 'tests/ClipboardX.Tests/FileJump/RemotePeExportReaderTests.cs' 'docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md'
git commit -m 'test: harden remote pe export parsing'
```

---

### Task 3: Production Memory Adapter and Session Delegation

**Files:**
- Create: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemoteProcessMemoryReader.cs`
- Modify: `src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/ShellDialogInjectionSession.cs`
- Create: `tests/ClipboardX.Tests/FileJump/RemoteProcessMemoryReaderTests.cs`

**Interfaces:**
- Consumes: Task 1 reader/result contract.
- Produces: `RemoteProcessMemoryReader(IntPtr processHandle)` implementing exact
  reads without owning the handle.
- Preserves: `ShellDialogInjectionSession.ResolveExport` and
  `FindCrossArchitectureExport` signatures used by `ShellDialogDeepNavigate`.

- [x] **Step 1: Add a failing exact-read adapter test**

Use current-process unmanaged memory so the ordinary test suite does not inject
or open another process:

```csharp
[Fact]
public void TryRead_CopiesExactBytes_FromNonOwnedProcessHandle()
{
    var expected = new byte[] { 0x10, 0x20, 0x30, 0x40 };
    var address = Marshal.AllocHGlobal(expected.Length);
    try
    {
        Marshal.Copy(expected, 0, address, expected.Length);
        using var process = Process.GetCurrentProcess();
        var reader = new RemoteProcessMemoryReader(process.Handle);
        var actual = new byte[expected.Length];

        Assert.True(reader.TryRead(address, actual));
        Assert.Equal(expected, actual);
    }
    finally
    {
        Marshal.FreeHGlobal(address);
    }
}
```

- [x] **Step 2: Run adapter test and verify red**

```powershell
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-restore --filter FullyQualifiedName~RemoteProcessMemoryReaderTests --nologo
```

Expected: compilation fails because `RemoteProcessMemoryReader` does not exist.

- [x] **Step 3: Implement the non-owning adapter**

`TryRead` returns false for a zero process handle, zero address, or zero-length
destination. Otherwise call `ReadProcessMemory`, requiring both a true return and
`bytesRead == destination.Length`. Keep the P/Invoke declaration in this class;
do not add `IDisposable` and do not close the handle.

- [x] **Step 4: Delegate session reads and cross-architecture lookup**

In `ShellDialogInjectionSession`:

```csharp
private readonly RemoteProcessMemoryReader _memoryReader;
private readonly RemotePeExportReader _peExportReader;
```

Initialize both from `_processHandle` in the private constructor. Replace the old
`FindExportInRemoteModule` body with a call to `FindByName`. Return `Address` only
for `Found`; return zero for every other status and log a concise forwarded target
when status is `Forwarded`. Reuse `_memoryReader.TryRead` for payload readback in
`TryInvoke`. Delete DOS/PE parsing and the session-local `ReadProcessMemory`
P/Invoke, while retaining module enumeration and all other lifecycle methods.

- [x] **Step 5: Run adapter, parser, payload, and FileJump-focused tests**

```powershell
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-restore --filter 'FullyQualifiedName~RemoteProcessMemoryReaderTests|FullyQualifiedName~RemotePeExportReaderTests|FullyQualifiedName~ShellDialogNavigatePayloadCodecTests|FullyQualifiedName~FileJump' --nologo
```

Expected: zero failed tests.

- [x] **Step 6: Confirm the session no longer contains PE-format parsing**

```powershell
rg -n 'dosHeader|peHeader|exportDirectory|addressOfFunctions|nameRvas|ordinals' 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/ShellDialogInjectionSession.cs'
```

Expected: no matches and `rg` exit code 1.

- [x] **Step 7: Commit the production integration**

```powershell
git add -- 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/RemoteProcessMemoryReader.cs' 'src/ClipboardX.Windows/Features/FileJump/ShellDialogInjection/ShellDialogInjectionSession.cs' 'tests/ClipboardX.Tests/FileJump/RemoteProcessMemoryReaderTests.cs' 'docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md'
git commit -m 'refactor: delegate remote process export reads'
```

---

### Task 4: Structure Documentation and Full Verification

**Files:**
- Modify: `docs/Shell-Dialog-Injection-Structure.md`
- Modify: `docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md`

**Interfaces:**
- Consumes: completed reader/session boundary from Tasks 1–3.
- Produces: current architecture map, automated evidence, and explicit manual
  Windows regression status.

- [x] **Step 1: Update the structure document**

Add `RemotePeExportReader`, `RemotePeExportLookupResult`, and the non-owning
`RemoteProcessMemoryReader` to responsibilities and dependency direction. Replace
the deferred PE-parser paragraph with the completed boundary and leave recursive
forwarder resolution, safe handles, timeout/cancellation, and native ABI changes
explicitly deferred.

- [x] **Step 1a: Resolve independent code-review findings**

Add regression tests and harden the reader so default result values preserve
their invariant, `SizeOfImage` bounds every RVA range, forwarders cannot read
past the export directory, an exact block-read failure can fall back to bounded
byte reads, lookup buffers are reused, and native address addition checks the
active pointer width before constructing `IntPtr`.

- [x] **Step 2: Run fresh focused and complete tests**

```powershell
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-restore --filter 'FullyQualifiedName~RemotePeExport|FullyQualifiedName~RemoteProcessMemoryReader|FullyQualifiedName~ShellDialog|FullyQualifiedName~FileJump' --nologo
dotnet test 'tests/ClipboardX.Tests/ClipboardX.Tests.csproj' -c Release --no-build --nologo
```

Expected: both commands exit 0 with zero failed tests. Confirm ClipboardX is not
running before the complete suite because it owns a fixed named pipe used by an
existing test.

- [x] **Step 3: Run the complete build matrix serially**

```powershell
dotnet build 'src/ClipboardX.Windows/ClipboardX.Windows.csproj' -c Release --no-restore --nologo
dotnet build 'src/ClipboardX.Windows/ClipboardX.Windows.csproj' -c Release --no-restore --nologo -p:ClipboardXProduct=ClipboardOnly
dotnet build 'src/ClipboardX.Windows/ClipboardX.Windows.csproj' -c Release --no-restore --nologo -p:ClipboardXProduct=FileJumpOnly
dotnet build 'clipboardx.sln' -c Release --no-restore --nologo
```

Expected: every build exits 0 with zero warnings and zero errors. If only the
solution build encounters a transient compiler-server file lock, inspect the
locking PID, run `dotnet build-server shutdown`, and rerun the exact solution
command once.

- [x] **Step 4: Verify output/native/layout and diff hygiene**

```powershell
$output = 'src/ClipboardX.Windows/bin/Release/net8.0-windows10.0.19041.0'
Test-Path -LiteralPath (Join-Path $output 'ClipboardXShellNavigate.dll')
Test-Path -LiteralPath (Join-Path $output 'ClipboardXShellNavigate32.dll')
git diff --check
git status --short --branch
```

Expected: both native DLL checks return `True`, diff check exits 0, and status
contains only this task's documentation/plan updates.

- [x] **Step 5: Record the manual status accurately**

Leave the design document's x64/x86 Open/Save dialog matrix marked pending unless
those interactions were actually executed. Do not infer runtime injection success
from unit tests or builds.

Final automated evidence: FileJump/Shell-dialog focused tests passed 164/164,
the complete suite passed 790/790, and the Full/ClipboardOnly/FileJumpOnly plus
solution Release builds completed with zero warnings and zero errors. The x86
test assembly also compiles cleanly; its testhost could not run because this
machine does not have the .NET 8 x86 runtime installed. The interactive dialog
matrix therefore remains pending.

- [x] **Step 6: Commit documentation and completed plan evidence**

```powershell
git add -- 'docs/Shell-Dialog-Injection-Structure.md' 'docs/superpowers/plans/2026-08-27-remote-pe-export-reader.md'
git commit -m 'docs: document remote pe export boundary'
```

- [x] **Step 7: Push commits serially and confirm a clean synchronized branch**

```powershell
git push origin main
git status --short --branch
```

Expected: push updates `origin/main`; final status is `## main...origin/main` with
no file entries.
