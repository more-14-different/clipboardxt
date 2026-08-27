# Explorer Path Monitoring Implementation Plan

> **For agentic workers:** Execute this plan task-by-task. Every behavioral/refactoring task follows RED → GREEN → REFACTOR, and every checkbox records evidence rather than intent.

**Goal:** Move Explorer path monitoring off the WPF UI thread, enforce one in-flight fresh read, eliminate duplicate reads, and split Shell enumeration, path resolution, polling state, and Popup coordination into clearly named classes/files.

**Architecture:** `ExplorerShellWindowCatalog` owns Shell COM enumeration/cache; `ExplorerWindowPathResolver` owns HWND matching plus UIA merge; `ExplorerPathPollSession` owns deterministic generation/single-flight state; `ExplorerPathPollCoordinator` owns timer, STA worker, validation and callbacks. `FileManagerPathCollector` remains a compatibility facade, and `PopupWindow` becomes a thin UI adapter.

**Tech Stack:** C# 12, .NET 8, WPF Dispatcher, Windows Shell COM, UI Automation, xUnit

**Spec:** `docs/superpowers/specs/2026-08-27-explorer-path-monitoring-design.md`

## Global Constraints

- Keep the initial reliability fallback interval at exactly 600ms.
- Never execute a fresh Shell COM/UIA Explorer path read synchronously on the WPF Dispatcher.
- Permit at most one fresh read in flight per coordinator; do not queue concurrent COM work.
- Ignore late completion after stop, target replacement, invalid HWND, foreground change, or picker closure.
- The first valid read establishes a baseline and does not trigger a duplicate candidate refresh.
- A changed path refreshes candidates once without restarting monitoring.
- Preserve Full, ClipboardOnly, and FileJumpOnly build compatibility.
- Keep current namespaces during the directory/file split.

---

### Task 1: Replace the tracker with a generation-bound poll session

**Files:**
- Create: `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollSession.cs`
- Create: `tests/ClipboardX.Tests/FileJump/ExplorerPathPollSessionTests.cs`
- Keep temporarily: `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollTracker.cs` and its test until Task 4 replaces the Popup consumer

**Interfaces:**
- Produces: `ExplorerPathReadLease(long Generation, IntPtr TargetHwnd)`
- Produces: `ExplorerPathObservationKind { Rejected, Unavailable, Baseline, Unchanged, Changed }`
- Produces: `ExplorerPathObservation(ExplorerPathObservationKind Kind, string? Path)`
- Produces: `ExplorerPathPollSession.Start`, `Stop`, `TryBeginRead`, and `Complete`

- [x] **Step 1: Write failing session tests**

```csharp
[Fact]
public void TryBeginRead_AllowsOnlyOneLeaseUntilCompletion()
{
    var session = new ExplorerPathPollSession();
    session.Start(new IntPtr(42));

    Assert.True(session.TryBeginRead(out var lease));
    Assert.False(session.TryBeginRead(out _));
    Assert.Equal(new IntPtr(42), lease.TargetHwnd);
}

[Fact]
public void Complete_FirstPathIsBaselineAndSecondDifferentPathIsChanged()
{
    var session = new ExplorerPathPollSession();
    session.Start(new IntPtr(42));
    session.TryBeginRead(out var first);

    Assert.Equal(ExplorerPathObservationKind.Baseline,
        session.Complete(first, @"C:\First").Kind);

    session.TryBeginRead(out var second);
    var changed = session.Complete(second, @"D:\Second");
    Assert.Equal(ExplorerPathObservationKind.Changed, changed.Kind);
    Assert.Equal(@"D:\Second", changed.Path);
}
```

Also cover unavailable results, case-only equality, stop invalidation, and target replacement.

- [x] **Step 2: Run focused tests and verify RED because the new session types do not exist**

Run:

```powershell
dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj -c Release --no-restore --nologo --filter FullyQualifiedName~ExplorerPathPollSessionTests
```

- [x] **Step 3: Implement the minimal pure state machine**

```csharp
internal readonly record struct ExplorerPathReadLease(long Generation, IntPtr TargetHwnd);

internal enum ExplorerPathObservationKind
{
    Rejected,
    Unavailable,
    Baseline,
    Unchanged,
    Changed,
}

internal readonly record struct ExplorerPathObservation(
    ExplorerPathObservationKind Kind,
    string? Path);
```

`Complete` must validate generation and target before clearing `_readInFlight`; unavailable results release the current lease but retain the last valid path.

- [x] **Step 4: Run focused tests and verify GREEN**

- [x] **Step 5: Commit the independently reviewable state extraction**

```powershell
git add -- src/ClipboardX.Windows/Services/FileJump tests/ClipboardX.Tests/FileJump
git commit -m "refactor: model explorer path polling session"
git push
```

---

### Task 2: Add a background STA single-flight coordinator

**Files:**
- Move: `src/ClipboardX.Windows/Presentation/Popup/FileJumpRepeatingTimer.cs` → `src/ClipboardX.Windows/Services/FileJump/FileJumpRepeatingTimer.cs`
- Create: `src/ClipboardX.Windows/Services/FileJump/ExplorerPathReadWorker.cs`
- Create: `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollCoordinator.cs`
- Create: `tests/ClipboardX.Tests/FileJump/ExplorerPathPollCoordinatorTests.cs`
- Create: `tests/ClipboardX.Tests/FileJump/ExplorerPathReadWorkerTests.cs`
- Modify: `tests/ClipboardX.Tests/FileJump/FileJumpRepeatingTimerTests.cs`

**Interfaces:**
- Consumes: `ExplorerPathPollSession`
- Produces: `IExplorerPathReadWorker.Schedule(Action)` and `Dispose()`
- Produces: `ExplorerPathReadTrigger { Baseline, Timer, NavigationHint }`
- Produces: `ExplorerPathPollCoordinator.Start`, `Stop`, `RequestRead`, and `Dispose`

- [x] **Step 1: Write failing coordinator tests with fake timer and worker**

```csharp
[Fact]
public void Start_UsesSixHundredMillisecondsAndSchedulesBaselineOffThread()
{
    var fixture = new CoordinatorFixture();

    fixture.Coordinator.Start(new IntPtr(42));

    Assert.Equal(TimeSpan.FromMilliseconds(600), fixture.Timer.Interval);
    Assert.Single(fixture.Worker.Pending);
    Assert.Equal(0, fixture.ReadCount);
}

[Fact]
public void TimerWhileReadInFlight_DoesNotScheduleAnotherWorker()
{
    var fixture = new CoordinatorFixture();
    fixture.Coordinator.Start(new IntPtr(42));

    fixture.Timer.Fire();

    Assert.Single(fixture.Worker.Pending);
}
```

Also cover baseline suppression, one changed callback, stale completion, foreground mismatch, invalid window, stopped picker, and no timer restart after change.

- [x] **Step 2: Run focused tests and verify RED because coordinator/worker types do not exist**

- [x] **Step 3: Implement the coordinator using injected boundaries**

```csharp
internal sealed class ExplorerPathPollCoordinator : IDisposable
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(600);

    public void Start(IntPtr explorerHwnd);
    public void Stop();
    public void RequestRead(ExplorerPathReadTrigger trigger);
    public void Dispose();
}
```

Inject `Func<IntPtr, bool> canMonitor`, `Func<IntPtr, string?> readFreshPath`, `Action<Action> dispatch`, `Action<IntPtr, string> pathChanged`, a repeating timer, and a worker. Production construction uses Win32/Dispatcher adapters supplied by `PopupWindow`.

- [x] **Step 4: Implement `ExplorerPathReadWorker` with one persistent background STA thread**

The worker owns a bounded single-slot queue, creates its thread once, calls `SetApartmentState(ApartmentState.STA)` before `Start`, rejects scheduling after disposal, and drains no additional work after disposal. The coordinator remains the authority that prevents more than one scheduled read.

- [x] **Step 5: Run coordinator, worker, timer, and session tests and verify GREEN**

- [x] **Step 6: Commit and push the monitoring mechanism**

```powershell
git add -- src/ClipboardX.Windows/Services/FileJump tests/ClipboardX.Tests/FileJump src/ClipboardX.Windows/Presentation/Popup/FileJumpRepeatingTimer.cs
git commit -m "refactor: coordinate explorer path reads off ui thread"
git push
```

---

### Task 3: Extract Shell window catalog and Explorer path resolver

**Files:**
- Create: `src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/ExplorerShellWindowCatalog.cs`
- Create: `src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/ExplorerWindowPathResolver.cs`
- Create: `src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/ExplorerPathMergePolicy.cs`
- Delete: `src/ClipboardX.Windows/Features/FileJump/FileManagerPathCollector.ExplorerShell.cs`
- Modify: `src/ClipboardX.Windows/Features/FileJump/FileManagerPathCollector.WindowResolution.cs`
- Modify: `src/ClipboardX.Windows/Features/FileJump/FileManagerPathCollector.Candidates.cs`
- Create: `tests/ClipboardX.Tests/FileJump/ExplorerPathMergePolicyTests.cs`
- Create: `tests/ClipboardX.Tests/FileJump/ExplorerWindowPathResolverTests.cs`
- Modify: `tests/ClipboardX.Tests/FileManagerPathCollectorExplorerTests.cs`

**Interfaces:**
- Produces: `ExplorerShellWindowEntry(IntPtr ReportedHwnd, string Path)`
- Produces: `ExplorerShellWindowCatalog.GetEntries(bool allowBlockingRefresh, bool allowStaleCache, out bool cacheHit)` and `GetFreshEntries()`
- Produces: `ExplorerPathResolveOptions(bool AllowBlockingRefresh, bool AllowStaleCache, bool AllowUiAutomation, bool Fresh)`
- Produces: `ExplorerWindowPathResolver.Resolve(IntPtr, ExplorerPathResolveOptions, IReadOnlyList<ExplorerShellWindowEntry>? prebuiltEntries = null)`
- Keeps: `FileManagerPathCollector.MergeExplorerComPathWithUiPath` as a temporary test/API compatibility delegate

- [x] **Step 1: Write failing merge-policy and resolver-selection tests**

```csharp
[Fact]
public void Resolve_ExactComMatchSkipsUiAutomation()
{
    var uiaCalls = 0;
    var resolver = ResolverWithEntries(
        [new ExplorerShellWindowEntry(new IntPtr(42), @"C:\Exact")],
        _ => { uiaCalls++; return @"D:\UI"; });

    var result = resolver.Resolve(new IntPtr(42), ExplorerPathResolveOptions.FreshRead);

    Assert.Equal(@"C:\Exact", result);
    Assert.Equal(0, uiaCalls);
}
```

Use injected HWND relationship functions in resolver tests so match scoring is deterministic without real windows. Port existing merge cases to `ExplorerPathMergePolicyTests` before moving production logic.

- [x] **Step 2: Run focused tests and verify RED because the extracted classes do not exist**

- [x] **Step 3: Move COM enumeration/cache into `ExplorerShellWindowCatalog` without semantic change**

Move ProgID activation, `Windows` reflection, entry reading, cache timestamps/locks, and COM release together. Do not leave forwarding cache fields in `FileManagerPathCollector`.

- [x] **Step 4: Move match scoring, UIA fallback, and merge orchestration into `ExplorerWindowPathResolver`**

```csharp
internal readonly record struct ExplorerPathResolveOptions(
    bool AllowBlockingRefresh,
    bool AllowStaleCache,
    bool AllowUiAutomation,
    bool Fresh)
{
    public static ExplorerPathResolveOptions FreshRead => new(true, false, true, true);
}
```

- [x] **Step 5: Delegate existing collector call sites to one shared resolver instance**

Candidate collection reuses a single immutable catalog snapshot; `TryGetFolderForWindow(fresh: true)` calls `Resolve(...FreshRead)`; non-Explorer manager behavior remains in the collector.

- [x] **Step 6: Run resolver, collector, and candidate tests and verify GREEN**

- [x] **Step 7: Confirm the broad partial file is deleted and commit/push**

```powershell
fd -a "FileManagerPathCollector.ExplorerShell.cs" src/ClipboardX.Windows
git add -- src/ClipboardX.Windows/Features/FileJump tests/ClipboardX.Tests
git commit -m "refactor: separate explorer path resolution"
git push
```

---

### Task 4: Integrate monitoring through a thin Popup adapter

**Files:**
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.State.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ForegroundWatcher.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpPicker.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsCleanup.cs`
- Delete: `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollTracker.cs`
- Delete: `tests/ClipboardX.Tests/FileJump/ExplorerPathPollTrackerTests.cs`
- Modify: `tests/ClipboardX.Tests/FileJump/ExplorerPathPollCoordinatorTests.cs`
- Create: `tests/ClipboardX.Tests/FileJump/PopupExplorerPathMonitoringStructureTests.cs`

**Interfaces:**
- Consumes: `ExplorerPathPollCoordinator`
- Produces: Popup-only `RefreshPickerCandidatesForExternalFolder(IntPtr)` callback

- [x] **Step 1: Add a failing structural regression test or source assertion proving Popup no longer directly performs a fresh poll read**

```csharp
[Fact]
public void ExternalRefresh_DelegatesPollingAndDoesNotCallFreshResolverDirectly()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory != null
           && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
        directory = directory.Parent;
    Assert.NotNull(directory);

    var source = File.ReadAllText(Path.Combine(
        directory.FullName,
        "src", "ClipboardX.Windows", "Presentation", "Popup",
        "PopupWindow.FileJumpExternalRefresh.cs"));
    Assert.DoesNotContain("TryGetFolderForWindow(poll.TargetHwnd, fresh: true)", source);
    Assert.DoesNotContain("ExplorerPathPollTick", source);
}
```

Prefer a behavioral seam over a source assertion if the existing test project can instantiate the adapter without WPF startup.

- [x] **Step 2: Run the focused test and verify RED against the current Popup implementation**

- [x] **Step 3: Replace timer/tracker fields with one coordinator and explicit initialization/disposal**

The `canMonitor` adapter verifies picker presence, target HWND validity, and foreground equality. The resolver delegate calls the new resolver fresh API only from the coordinator worker.

- [x] **Step 4: Split refresh from monitoring start**

Foreground entry performs both candidate refresh and monitor start. A changed-path callback performs candidate refresh only. Third-party managers retain one-time refresh but do not start the Explorer-specific monitor.

- [x] **Step 5: Run FileJump/foreground/picker tests and verify GREEN**

- [x] **Step 6: Review the final file responsibilities and commit/push**

```powershell
git add -- src/ClipboardX.Windows/Presentation/Popup tests/ClipboardX.Tests/FileJump
git commit -m "refactor: delegate explorer path monitoring from popup"
git push
```

---

### Task 4b: Remove the remaining AutoSync UI-thread path read found by completion audit

**Files:**
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpExternalFolderResolver.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.State.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoSync.cs`
- Create: `tests/ClipboardX.Tests/FileJump/FileJumpExternalFolderResolverTests.cs`
- Modify: `tests/ClipboardX.Tests/FileJump/PopupExplorerPathMonitoringStructureTests.cs`

**Interfaces:**
- Produces: `FileJumpExternalFolderResolver.Resolve(IntPtr previousHwnd, IntPtr popupHwnd, string? recentFolder)`
- Preserves: cached manager recognition, fresh path preference, and recent-folder fallback

- [x] **Step 1: Write failing policy and structural tests**

The structural test rejects any direct `TryGetFolderForWindow` call in `PopupWindow.FileJumpAutoSync.cs`; policy tests cover invalid/self/file-dialog windows, cached recognition, fresh preference and recent fallback.

- [x] **Step 2: Verify RED because the resolver type is absent**

- [x] **Step 3: Move both cached and fresh resolution into the existing background STA collect phase**

Capture only immutable UI-owned settings/snapshots before starting the thread. The new resolver owns platform-read policy; Popup owns thread launch and result application.

- [x] **Step 4: Run resolver, structural and FileJump tests and verify GREEN**

- [x] **Step 5: Commit and push the completion-audit correction**

```powershell
git add -- src/ClipboardX.Windows/Services/FileJump/FileJumpExternalFolderResolver.cs src/ClipboardX.Windows/Presentation/Popup tests/ClipboardX.Tests/FileJump docs/superpowers/plans/2026-08-27-explorer-path-monitoring.md
git commit -m "refactor: resolve file jump external folders off ui thread"
git push
```

---

### Task 5: Documentation and release-grade verification

**Files:**
- Create: `docs/Explorer-Path-Monitoring-Structure.md`
- Modify: `docs/Project-Structure.md`
- Modify: `docs/Performance-Tuning-Backlog.md`
- Modify: `docs/Manual-Smoke-Test.md`
- Modify: this plan

**Interfaces:**
- Documents final ownership, thread/apartment contract, event-hint boundary, measured automated evidence, and the remaining manual Windows matrix.

- [x] **Step 1: Run all FileJump-focused tests**

```powershell
dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj -c Release --no-restore --nologo --filter FullyQualifiedName~FileJump
```

- [x] **Step 2: Run the complete Release test suite**

```powershell
dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj -c Release --no-restore --nologo
```

- [x] **Step 3: Build all three product variants**

```powershell
dotnet build src/ClipboardX.Windows/ClipboardX.Windows.csproj -c Release --no-restore --nologo -p:ClipboardXProduct=Full
dotnet build src/ClipboardX.Windows/ClipboardX.Windows.csproj -c Release --no-restore --nologo -p:ClipboardXProduct=ClipboardOnly
dotnet build src/ClipboardX.Windows/ClipboardX.Windows.csproj -c Release --no-restore --nologo -p:ClipboardXProduct=FileJumpOnly
```

- [x] **Step 4: Build the complete solution**

```powershell
dotnet build clipboardx.sln -c Release --no-restore --nologo
```

- [x] **Step 5: Update architecture, backlog, and smoke-test documents**

Record that UI-thread fresh reads and duplicate restarts are removed; retain event-driven navigation and interactive latency measurements as separately gated follow-up work.

- [x] **Step 6: Review `git diff --check`, `git status --short`, the complete diff, and current file sizes/responsibilities**

- [ ] **Step 7: Execute or explicitly leave pending the manual Windows matrix**

Test one/many Explorer windows, Windows 11 tabs, a blocked resolver, picker closure during a read, and foreground loss. Never mark this checkbox complete without observed runtime evidence.

  Status on 2026-08-27: explicitly pending interactive Windows validation; automated worker/session/structure coverage is recorded separately and is not substituted for this checkbox.

- [x] **Step 8: Commit and push verified documentation**

```powershell
git add -- docs
git commit -m "docs: document explorer path monitoring boundaries"
git push
```
