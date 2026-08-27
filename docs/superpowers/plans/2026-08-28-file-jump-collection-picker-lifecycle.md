# FileJump Candidate Collection and Picker Lifecycle Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Extract FileJump candidate collection and picker-open lifetime from `PopupWindow` into independently tested coordinators while preserving manual hotkey, automatic foreground, quick-first, delayed-full, and picker-close behavior.

**Architecture:** A synchronous worker performs quick/full/quiet collection on coordinator-owned STA threads. One coordinator owns independent Hotkey and AutoForeground collection lifetimes; another owns only picker-open delay and authorization. `PopupWindow` retains WPF windows, HWND validation, settings, navigation, retries, and user-facing policy.

**Tech Stack:** C# 12, .NET 8, WPF Dispatcher/DispatcherTimer, Win32/Shell COM/UI Automation adapters, xUnit, PowerShell 7, Git.

**Spec:** `docs/superpowers/specs/2026-08-28-file-jump-collection-picker-lifecycle-design.md`

## Global Constraints

- Preserve Hotkey and AutoForeground as independent latest-operation channels.
- Preserve quick threshold 2, post-open delay 900ms, quiet period 420ms, polling step 60ms, and quiet upper bound 5000ms.
- Do not force-abort COM/UIA work; use thread-safe tokens and `shouldAbort`, then discard stale results.
- Services must not reference `PopupWindow`, `FileDialogJumpPickerWindow`, Dispatcher types, mutable `AppSettings`, or WPF controls.
- `PopupWindow` retains HWND/focus/root validation, settings, double-tap, retry, auto-navigation, Window construction, Show/Close, and MRU effects.
- Do not change shortcuts, settings, timing constants, external refresh, Explorer polling, folder tracking, or picker RefreshNavigation behavior.
- Keep Full, ClipboardOnly, and FileJumpOnly compilation compatible.
- Use `apply_patch` for source edits and PowerShell-native commands.

## File Map

| File | Final responsibility |
|---|---|
| `Services/FileJump/FileJumpCandidateCollectionRequest.cs` | Immutable channel, ticket, HWND, and directory snapshots. |
| `Services/FileJump/FileJumpCandidateCollectionResult.cs` | Immutable phase/outcome/candidates/failure result. |
| `Services/FileJump/FileJumpCandidateCollectionWorker.cs` | Synchronous quick/full/quiet collection. |
| `Services/FileJump/FileJumpCandidateCollectionCoordinator.cs` | STA execution, two-channel admission, UI posting, deferred full collection, and stop. |
| `Services/FileJump/FileJumpHotkeyResultAdmissionPolicy.cs` | Pure UI-current admission from revalidated dialog/root, foreground, and active-picker facts. |
| `Services/FileJump/FileJumpPickerOpenCoordinator.cs` | Delay replacement and Idle/Delayed/Opening/Active/Stopped authorization. |
| `Services/FileJump/FileJumpPickerLifetimeSession.cs` | Exact open/collection lifetime association scoped to one opaque picker identity. |
| `PopupWindow.FileJumpHotkey.cs` | Manual trigger and double-tap/direct/open policy. |
| `PopupWindow.FileJumpAutoOpen.cs` | Automatic trigger, retry, auto-navigation, and open policy. |
| `PopupWindow.FileJumpPickerLifecycle.cs` | Picker construction, Show/Closed, and coordinator adapters. |
| `PopupWindow.FileJumpTargetSelection.cs` | Dialog target and preferred candidate selection. |

Delete `PopupWindow.FileJumpFullCollect.cs`; replace `PopupWindow.FileJumpPicker.cs` with the two responsibility-named files above.

---

### Task 1: Make operation tokens thread-safe

**Files:**
- Modify: `src/ClipboardX.Windows/Services/FileJump/LatestOperationTracker.cs`
- Modify: `tests/ClipboardX.Tests/FileJump/LatestOperationTrackerTests.cs`

**Interfaces:**
- Produces: unchanged `Current`, `Advance()`, and `IsCurrent(int)` signatures with atomic storage.

- [ ] **Step 1: Add the failing concurrency test**

```csharp
[Fact]
public void Advance_IsAtomicAcrossConcurrentCallers()
{
    const int count = 20_000;
    var tracker = new LatestOperationTracker();
    Parallel.For(0, count, _ => tracker.Advance());
    Assert.Equal(count, tracker.Current);
    Assert.True(tracker.IsCurrent(count));
}
```

- [ ] **Step 2: Demonstrate the old race contract**

```powershell
1..5 | ForEach-Object { dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~LatestOperationTrackerTests.Advance_IsAtomicAcrossConcurrentCallers" }
```

Expected before implementation: at least one run fails because increments are lost.

- [ ] **Step 3: Implement atomic storage**

```csharp
using System.Threading;

namespace ClipboardManager;

internal sealed class LatestOperationTracker
{
    private int _current;
    public int Current => Volatile.Read(ref _current);
    public int Advance() => Interlocked.Increment(ref _current);
    public bool IsCurrent(int token) => token == Volatile.Read(ref _current);
}
```

- [ ] **Step 4: Run the tracker tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~LatestOperationTrackerTests"
```

Expected: all selected tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Services/FileJump/LatestOperationTracker.cs" "tests/ClipboardX.Tests/FileJump/LatestOperationTrackerTests.cs"
git commit -m "fix: make operation tokens thread safe"
```

---

### Task 2: Extract immutable collection contracts and synchronous worker

**Files:**
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionRequest.cs`
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionResult.cs`
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionWorker.cs`
- Create: `tests/ClipboardX.Tests/FileJump/FileJumpCandidateCollectionWorkerTests.cs`

**Interfaces:**
- Produces: request/ticket/channel and result phase/outcome/failure contracts.
- Produces: `CollectInitial(request, ticket, shouldAbort)` and `CollectDeferredFull(request, ticket, shouldAbort)`.

- [ ] **Step 1: Write failing worker tests**

Add these two exact baseline tests:

```csharp
[Fact]
public void CollectInitial_WhenQuickReturnsTwo_ProducesInitialWithoutFullCollect()
{
    var calls = new List<bool>();
    var worker = CreateWorker((_, quick, _) =>
    {
        calls.Add(quick);
        return quick ? Candidates("C:\\one", "C:\\two") : Candidates("C:\\full");
    });
    var result = worker.CollectInitial(Request(), Ticket(), () => false);
    Assert.Equal([true], calls);
    Assert.Equal(FileJumpCandidateCollectionPhase.Initial, result.Phase);
    Assert.Equal(FileJumpCandidateCollectionOutcome.Succeeded, result.Outcome);
}

[Fact]
public void CollectInitial_WhenQuickReturnsOne_FallsThroughToFull()
{
    var calls = new List<bool>();
    var worker = CreateWorker((_, quick, _) =>
    {
        calls.Add(quick);
        return quick ? Candidates("C:\\one") : Candidates("C:\\one", "C:\\full");
    });
    var result = worker.CollectInitial(Request(), Ticket(), () => false);
    Assert.Equal([true, false], calls);
    Assert.Equal(FileJumpCandidateCollectionPhase.Final, result.Phase);
    Assert.Equal(2, result.Candidates.Count);
}
```

The fake delay records milliseconds and never sleeps.

Add the remaining cases with these exact arrangements and assertions:

| Test | Arrange / assertion |
|---|---|
| `CollectInitial_QuickFailureStillAttemptsFull` | Collector throws only when `quick == true`, then returns two full candidates; assert call sequence `[true, false]`, outcome Succeeded, phase Final, and one quick-failure diagnostic. |
| `CollectInitial_FullFailureReturnsBoundedFailure` | Quick returns one and full throws an exception whose message exceeds 512 characters; assert Failed, phase Final, stage Full, empty candidates, and `FailureSummary.Length == 512`. |
| `CollectInitial_AbortBeforeQuickReturnsCancelled` | `shouldAbort` returns true immediately; assert Cancelled and zero collector calls. |
| `CollectInitial_AbortAfterCollectorReturnsDiscardsCandidates` | `shouldAbort` is false entering quick and true after its fake returns; assert Cancelled and no candidates escape. |
| `CollectDeferredFull_QuietWindowRunsFullAfterFourHundredTwentyMilliseconds` | Both busy probes remain false; assert seven 60ms fake delays, then one full collector call and a Succeeded Final result. |
| `CollectDeferredFull_BusySampleResetsQuietProgress` | Return busy after three quiet samples, then quiet; assert collection occurs only after seven consecutive later quiet samples. |
| `CollectDeferredFull_TimeoutReturnsQuietWaitFailure` | Keep primary-button probe true through the 5000ms bound; assert Failed Final, stage QuietWait, and no collector call. |
| `CollectDeferredFull_AbortDuringWaitReturnsCancelled` | Flip `shouldAbort` after two fake delays; assert Cancelled and no collector call. |

- [ ] **Step 2: Run tests and verify missing types**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollectionWorkerTests"
```

Expected: compilation fails because the new contracts do not exist.

- [ ] **Step 3: Add the request contract**

```csharp
internal enum FileJumpCandidateCollectionChannel { Hotkey, AutoForeground }

internal readonly record struct FileJumpCandidateCollectionTicket(
    FileJumpCandidateCollectionChannel Channel,
    int Token);

internal sealed record FileJumpCandidateCollectionRequest(
    FileJumpCandidateCollectionChannel Channel,
    IntPtr DialogHwnd,
    IntPtr DialogRootHwnd,
    string? RememberedFolder,
    IReadOnlyList<string> RecentFolders);
```

- [ ] **Step 4: Add the result contract**

```csharp
internal enum FileJumpCandidateCollectionPhase { Initial, Final }
internal enum FileJumpCandidateCollectionOutcome { Succeeded, Cancelled, Failed }
internal enum FileJumpCandidateCollectionFailureStage { None, Quick, Full, QuietWait }

internal sealed record FileJumpCandidateCollectionResult(
    FileJumpCandidateCollectionTicket Ticket,
    FileJumpCandidateCollectionPhase Phase,
    FileJumpCandidateCollectionOutcome Outcome,
    IReadOnlyList<FileJumpCandidate> Candidates,
    FileJumpCandidateCollectionFailureStage FailureStage,
    string FailureSummary);
```

Add `Succeeded`, `Cancelled`, and `Failed` factory methods. `Failed` truncates summaries to 512 characters; other outcomes use stage `None` and an empty summary.

- [ ] **Step 5: Implement the injectable worker**

```csharp
internal delegate List<FileJumpCandidate> FileJumpCandidateCollector(
    FileJumpCandidateCollectionRequest request,
    bool quick,
    Func<bool> shouldAbort);

internal FileJumpCandidateCollectionWorker(
    FileJumpCandidateCollector collect,
    Func<bool> isPrimaryMouseButtonDown,
    Func<IntPtr, bool> isWindowThreadInMoveSize,
    Action<int> delayMilliseconds,
    Action<string> writeDiagnostic)
```

The production collector calls `FileManagerPathCollector.CollectCandidates` with `skipAlternateUiAutomation: quick`, `stopAfterCandidateCount: quick ? 2 : 0`, `shouldAbort`, and the request's copied recent folders.

`CollectInitial` checks cancellation, tries quick collection, logs a recovered quick exception, and runs full collection when quick returns fewer than two or throws. A full exception returns stage `Full`.

`CollectDeferredFull` uses exact constants `MaxWaitMs = 5000`, `QuietMs = 420`, and `StepMs = 60`. Busy resets quiet progress; cancellation returns Cancelled; timeout returns stage `QuietWait`; readiness runs full collection. Move the primary-button and `GUITHREADINFO.hwndMoveSize` probes from the legacy full-collect partial into production worker adapters.

- [ ] **Step 6: Run focused tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollectionWorkerTests|FullyQualifiedName~FileJumpCandidateAccumulatorTests"
```

Expected: all selected tests pass.

- [ ] **Step 7: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionRequest.cs" "src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionResult.cs" "src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionWorker.cs" "tests/ClipboardX.Tests/FileJump/FileJumpCandidateCollectionWorkerTests.cs"
git commit -m "refactor: extract file jump candidate worker"
```

---

### Task 3: Coordinate collection admission, STA work, and deferred refresh

**Files:**
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionCoordinator.cs`
- Create: `tests/ClipboardX.Tests/FileJump/FileJumpCandidateCollectionCoordinatorTests.cs`

**Interfaces:**
- Consumes: the Task 2 worker and immutable collection contracts.
- Produces: one independent latest-operation channel per trigger source.

```csharp
internal bool TryStart(
    FileJumpCandidateCollectionRequest request,
    Action<FileJumpCandidateCollectionResult> apply,
    out FileJumpCandidateCollectionTicket ticket);

internal bool TryScheduleDeferredFull(
    FileJumpCandidateCollectionTicket ticket,
    Action<FileJumpCandidateCollectionResult> apply);

internal void Invalidate(FileJumpCandidateCollectionTicket ticket);
internal void Stop();
```

- [ ] **Step 1: Write failing channel and stale-admission tests**

Use an inline STA launcher and queued UI delegates so tests control execution without sleeping.

```csharp
[Fact]
public void TryStart_NewHotkeyRequestSupersedesOnlyHotkeyChannel()
{
    var ui = new Queue<Action>();
    var coordinator = CreateCoordinator(postUi: (_, action) => ui.Enqueue(action));
    coordinator.TryStart(Request(Hotkey), results.Add, out var oldHotkey);
    coordinator.TryStart(Request(AutoForeground), results.Add, out var auto);
    coordinator.TryStart(Request(Hotkey), results.Add, out var newHotkey);

    Drain(ui);

    Assert.DoesNotContain(results, result => result.Ticket == oldHotkey);
    Assert.Contains(results, result => result.Ticket == auto);
    Assert.Contains(results, result => result.Ticket == newHotkey);
}

[Fact]
public void QueuedUiResult_IsRejectedAfterTicketInvalidation()
{
    var ui = new Queue<Action>();
    var coordinator = CreateCoordinator(postUi: (_, action) => ui.Enqueue(action));
    coordinator.TryStart(Request(Hotkey), results.Add, out var ticket);
    coordinator.Invalidate(ticket);

    Drain(ui);

    Assert.Empty(results);
}
```

Also add these exact behavior tests:

| Test | Arrange / assertion |
|---|---|
| `InitialResult_DoesNotScheduleFullUntilAcknowledged` | Start a request that yields phase Initial; run STA/UI queues; assert the channel timer was not started. |
| `TryScheduleDeferredFull_CurrentInitialTicketStartsNineHundredMillisecondTimer` | Acknowledge the current Initial ticket; assert timer interval is `900ms`; fire it and assert one deferred worker call. |
| `TryScheduleDeferredFull_FinalTicketReturnsFalse` | Initial collection already yielded Final; assert no timer is armed. |
| `SupersededWorkerResult_IsRejectedBeforeUiPosting` | Hold old same-channel STA work, start a replacement, complete the old worker, and assert the UI-post adapter was never called for the old ticket. |
| `Invalidate_StaleTicketDoesNotCancelCurrentRequest` | Start two same-channel requests, invalidate the first, drain queues, and assert the second is applied. |
| `Stop_CancelsBothTimersAndRejectsQueuedResults` | Arm both channels, call Stop, fire/drain everything, and assert no callback plus two cancelled timers. |
| `PostUi_WhenDispatcherIsShuttingDown_DoesNotEscape` | Make the UI-post adapter throw the production shutdown exception; assert `TryStart`/worker completion does not throw. |

- [ ] **Step 2: Run tests and verify the coordinator is missing**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollectionCoordinatorTests"
```

Expected: compilation fails because the coordinator does not exist.

- [ ] **Step 3: Implement the two-channel coordinator**

Provide a production constructor and this internal test seam:

```csharp
internal FileJumpCandidateCollectionCoordinator(
    FileJumpCandidateCollectionWorker worker,
    Action<Action> startSta,
    Action<FileJumpCandidateCollectionPhase, Action> postUi,
    FileJumpOneShotTimer hotkeyTimer,
    FileJumpOneShotTimer autoForegroundTimer)
```

Each channel owns a `LatestOperationTracker`, the current immutable request/result context, and its own one-shot timer. `TryStart` advances only the request's channel, copies the request into channel state, launches `CollectInitial`, and posts only non-cancelled current results. The production STA launcher creates a named background thread, sets apartment state STA before `Start`, and logs worker exceptions without escaping the thread.

UI admission must re-check all of the following inside the posted delegate:

```csharp
!stopped
&& tracker.IsCurrent(result.Ticket.Token)
&& currentContext.Ticket == result.Ticket
```

`TryScheduleDeferredFull` succeeds only for the current ticket whose accepted result phase was Initial. It starts the matching channel timer for exactly 900ms. When fired, it launches `CollectDeferredFull` with the stored request and posts the Final result through the same admission gate. Cancelled, stale, or stopped work is silently dropped; Failed results are delivered only while current so `PopupWindow` can preserve its existing logging/fallback policy.

`Invalidate` advances only when its ticket still matches the current channel context and cancels that timer. `Stop` is idempotent, cancels both timers, advances both trackers, and rejects all later callbacks.

- [ ] **Step 4: Run coordinator and timer tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollectionCoordinatorTests|FullyQualifiedName~FileJumpOneShotTimerTests|FullyQualifiedName~LatestOperationTrackerTests"
```

Expected: all selected tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Services/FileJump/FileJumpCandidateCollectionCoordinator.cs" "tests/ClipboardX.Tests/FileJump/FileJumpCandidateCollectionCoordinatorTests.cs"
git commit -m "refactor: coordinate file jump candidate collection"
```

---

### Task 4: Extract picker-open delay and authorization state

**Files:**
- Create: `src/ClipboardX.Windows/Services/FileJump/FileJumpPickerOpenCoordinator.cs`
- Create: `tests/ClipboardX.Tests/FileJump/FileJumpPickerOpenCoordinatorTests.cs`

**Interfaces:**

```csharp
internal enum FileJumpPickerOpenState { Idle, Delayed, Opening, Active, Stopped }
internal readonly record struct FileJumpPickerOpenTicket(int Token);

internal bool TrySchedule(
    TimeSpan delay,
    Func<FileJumpPickerOpenTicket, bool> tryOpen,
    out FileJumpPickerOpenTicket ticket);
internal bool IsOpening { get; }
internal bool IsActive { get; }
internal void CancelPending();
internal void Invalidate();
internal void Close(FileJumpPickerOpenTicket ticket);
internal void Stop();
```

- [ ] **Step 1: Write failing state-machine tests**

Use a fake `FileJumpOneShotTimer` and a queued UI adapter. Cover these transitions exactly:

| Test | Arrange / assertion |
|---|---|
| `TrySchedule_DelayedRequestIsReplacedByNewRequest` | Schedule A then B while Delayed; firing A is inert and firing B invokes only B. |
| `TrySchedule_ZeroDelayPostsWithoutStartingTimer` | Use `TimeSpan.Zero`; assert no timer start and one queued UI callback. |
| `TrySchedule_WhileOpeningOrActiveReturnsFalse` | Hold the open callback in Opening, then return true for Active; both states reject a second schedule. |
| `TryOpen_ReturningFalseRestoresIdle` | Open callback returns false; assert neither `IsOpening` nor `IsActive`, then a new schedule succeeds. |
| `TryOpen_ThrowingRestoresIdleAndRethrowsToUiAdapter` | Throw in callback; assert state becomes Idle in `finally`; capture the exception at the fake UI boundary. |
| `Close_OnlyMatchingActiveTicketReturnsIdle` | Close a stale ticket first, then the active ticket; assert only the latter clears Active. |
| `CancelPending_InvalidatesAlreadyQueuedCallback` | Queue delayed callback, call CancelPending, drain UI, assert open callback was not invoked. |
| `Stop_IsIdempotentAndRejectsLaterSchedule` | Stop twice; assert timer cancellation, Stopped state, and future `TrySchedule` false. |

- [ ] **Step 2: Run tests and verify the coordinator is missing**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpPickerOpenCoordinatorTests"
```

Expected: compilation fails because the coordinator does not exist.

- [ ] **Step 3: Implement the coordinator**

Use `LatestOperationTracker`, one `FileJumpOneShotTimer`, an injected `Action<Action> postUi`, and a private lock protecting state/ticket/callback. Do not store or reference a WPF `Window`.

The posted authorization callback follows this contract:

```csharp
if (!IsCurrent(ticket) || state != FileJumpPickerOpenState.Delayed)
    return;

state = FileJumpPickerOpenState.Opening;
var shown = false;
try
{
    shown = tryOpen(ticket);
}
finally
{
    if (IsCurrent(ticket) && state == FileJumpPickerOpenState.Opening)
        state = shown ? FileJumpPickerOpenState.Active : FileJumpPickerOpenState.Idle;
}
```

Take the callback under the lock but invoke it outside the lock. For zero delay, post immediately; otherwise replace the pending timer. `CancelPending` only clears Delayed work. `Invalidate` advances the token and returns any non-Stopped state to Idle. `Close` accepts only the current Active ticket. `Stop` cancels, invalidates, clears the callback, and permanently enters Stopped.

- [ ] **Step 4: Run focused tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpPickerOpenCoordinatorTests|FullyQualifiedName~FileJumpOneShotTimerTests|FullyQualifiedName~LatestOperationTrackerTests"
```

Expected: all selected tests pass.

- [ ] **Step 5: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Services/FileJump/FileJumpPickerOpenCoordinator.cs" "tests/ClipboardX.Tests/FileJump/FileJumpPickerOpenCoordinatorTests.cs"
git commit -m "refactor: coordinate file jump picker opening"
```

---

### Task 5: Replace `PopupWindow` collection threads with the collection coordinator

**Files:**
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.xaml.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.State.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpHotkey.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoOpen.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsCleanup.cs`
- Delete: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpFullCollect.cs`
- Create: `tests/ClipboardX.Tests/FileJump/PopupFileJumpCollectionCoordinationStructureTests.cs`

**Boundary rule:** `PopupWindow` maps accepted service results to existing UI policy; it no longer starts candidate-collection threads, calls the collector directly, waits for quiet, or owns collection tokens.

- [ ] **Step 1: Add failing structure tests**

Follow `PopupExplorerPathMonitoringStructureTests` for repository-root discovery and normalized source reads. Add exact assertions equivalent to:

```csharp
[Fact]
public void HotkeyAndAutoOpen_DelegateCollectionToCoordinator()
{
    var hotkey = ReadPopupSource("PopupWindow.FileJumpHotkey.cs");
    var autoOpen = ReadPopupSource("PopupWindow.FileJumpAutoOpen.cs");

    Assert.Contains("_fileJumpCandidateCollection.TryStart", hotkey);
    Assert.Contains("_fileJumpCandidateCollection.TryStart", autoOpen);
    Assert.DoesNotContain("void StaCollect", hotkey);
    Assert.DoesNotContain("void StaCollect", autoOpen);
    Assert.DoesNotContain("FileManagerPathCollector.CollectCandidates", hotkey);
    Assert.DoesNotContain("FileManagerPathCollector.CollectCandidates", autoOpen);
}

[Fact]
public void PopupState_NoLongerOwnsCollectionTrackersOrLegacyFullCollectPartial()
{
    var state = ReadPopupSource("PopupWindow.State.cs");
    Assert.DoesNotContain("_fileJumpHotkeyCollect", state);
    Assert.DoesNotContain("_fileJumpAutoForegroundCollect", state);
    Assert.False(File.Exists(PopupPath("PopupWindow.FileJumpFullCollect.cs")));
}
```

Also assert that both trigger files call `TryScheduleDeferredFull`, `PopupWindow.SettingsCleanup.cs` calls `_fileJumpCandidateCollection.Stop()`, and `PopupWindow.FileJumpExternalRefresh.cs` owns `TryJumpFileDialogRefreshPickerIfOpen`. Do not ban every `new Thread` in the hotkey partial: `NavigateToFolderInBackground` legitimately retains its separate STA navigation worker and is outside this collection boundary.

- [ ] **Step 2: Run the structure tests and verify the legacy ownership fails**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~PopupFileJumpCollectionCoordinationStructureTests"
```

Expected: the new assertions fail because `PopupWindow` still owns collection threads/tokens.

- [ ] **Step 3: Construct and stop the coordinator at the composition root**

Replace `_fileJumpHotkeyCollect` and `_fileJumpAutoForegroundCollect` with:

```csharp
private readonly FileJumpCandidateCollectionCoordinator _fileJumpCandidateCollection;
```

Initialize it in `PopupWindow.xaml.cs`, next to the other FileJump service composition, using a production worker and a UI-post adapter that maps phase Initial to `DispatcherPriority.Input` and phase Final to `DispatcherPriority.Normal`. The adapter catches `TaskCanceledException`/`InvalidOperationException` only when the Dispatcher has begun or finished shutdown; unexpected posting errors remain logged.

Call `_fileJumpCandidateCollection.Stop()` from `Cleanup()` before hooks are uninstalled. Do not remove or repurpose `_fileJumpAutoOpenDelay`; it still owns foreground debounce/retry and is outside the collection boundary.

- [ ] **Step 4: Route hotkey collection through an immutable request**

Build the request from values already captured before background work:

```csharp
var request = new FileJumpCandidateCollectionRequest(
    FileJumpCandidateCollectionChannel.Hotkey,
    dialogHwnd,
    Win32.GetAncestor(dialogHwnd, Win32.GA_ROOT),
    mem,
    CopyRecentForJump(_appSettings));
```

Call `TryStart`. On a current Succeeded result, call the existing `TryJumpFileDialogToLastFolderContinueAfterCollect`; on a current Failed result, preserve the existing diagnostic and continue with an empty candidate list. When phase Initial causes a picker to be assigned, acknowledge only that ticket:

```csharp
afterPickerAssigned: () =>
    _fileJumpCandidateCollection.TryScheduleDeferredFull(
        result.Ticket,
        full => ApplyDeferredFileJumpCandidates(dialogHwnd, result.Ticket, full))
```

The deferred callback may refresh the matching live picker only. It must not call `TryJumpFileDialogToLastFolderContinueAfterCollect` again, re-arm double-tap, navigate directly, or reopen a picker.

- [ ] **Step 5: Route foreground-auto collection through its independent channel**

Build the equivalent AutoForeground request with the already validated `dialogRoot`, then call `TryStart`. Preserve all existing root/focus/suppression/retry/auto-navigation checks in `TryAutoOpenFileJumpPickerAfterCollect`. Failed current results retain the prior empty-list retry behavior plus a diagnostic.

When an Initial result opens a picker, schedule deferred full work for its AutoForeground ticket. Apply Final results only when `_activeFileJumpPicker` still targets the same dialog and is loaded. Do not mark a second auto interaction and do not repeat first-jump navigation.

- [ ] **Step 6: Move the external-refresh adapter and remove duplicate full collection**

Move `TryJumpFileDialogRefreshPickerIfOpen(IntPtr, List<FileJumpCandidate>)` unchanged from the legacy full-collect partial to `PopupWindow.FileJumpExternalRefresh.cs`. Add a small `ApplyDeferredFileJumpCandidates` adapter there that admits only Succeeded Final results, logs Failed results, and delegates to the existing refresh method.

Delete `PopupWindow.FileJumpFullCollect.cs` after all callers and quiet-wait logic have moved into the worker/coordinator.

- [ ] **Step 7: Run focused tests and compile all product flavors**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollection|FullyQualifiedName~PopupFileJumpCollectionCoordinationStructureTests|FullyQualifiedName~FileJumpCandidateAccumulatorTests"
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=Full
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=ClipboardOnly
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=FileJumpOnly
```

Expected: selected tests pass and all three builds report 0 errors. Keep the builds serial because they share output/intermediate locations.

- [ ] **Step 8: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Presentation/Popup" "tests/ClipboardX.Tests/FileJump/PopupFileJumpCollectionCoordinationStructureTests.cs"
git commit -m "refactor: delegate popup file jump collection"
```

---

### Task 6: Replace mixed picker ownership with lifecycle and target-selection partials

**Files:**
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.xaml.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.State.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpHotkey.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoOpen.cs`
- Modify: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.SettingsCleanup.cs`
- Delete: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpPicker.cs`
- Create: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpPickerLifecycle.cs`
- Create: `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpTargetSelection.cs`
- Create: `tests/ClipboardX.Tests/FileJump/PopupFileJumpPickerLifecycleStructureTests.cs`

**Boundary rule:** the service authorizes when one logical picker may open; the lifecycle partial owns the actual WPF Window and HWND validation; the target-selection partial contains no opening state.

- [ ] **Step 1: Add failing structure tests**

Assert all of the following:

```csharp
Assert.DoesNotContain("_fileJumpPickerOpenInProgress", state);
Assert.DoesNotContain("_fileJumpPickerSession", state);
Assert.DoesNotContain("_fileJumpPickerOpenDelay", state);
Assert.DoesNotContain("_fileJumpDelaySession", state);
Assert.Contains("FileJumpPickerOpenCoordinator _fileJumpPickerOpen", state);
Assert.False(File.Exists(PopupPath("PopupWindow.FileJumpPicker.cs")));
Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpPickerLifecycle.cs")));
Assert.True(File.Exists(PopupPath("PopupWindow.FileJumpTargetSelection.cs")));
```

Also assert the lifecycle partial contains `TrySchedule`, `FileDialogJumpPickerWindow`, `picker.Show()`, `picker.Closed`, and `_fileJumpPickerOpen.Close`; assert the target-selection partial contains `ResolveFileJumpTargetHwndInternal` and `PreferCandidateIndex` but not `FileDialogJumpPickerWindow`, `TrySchedule`, or `DispatcherTimer`.

- [ ] **Step 2: Run the structure tests and verify the mixed partial fails**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~PopupFileJumpPickerLifecycleStructureTests"
```

Expected: tests fail because the old fields/file still exist.

- [ ] **Step 3: Compose the open coordinator and replace raw state checks**

Replace the four old picker lifetime fields with:

```csharp
private readonly FileJumpPickerOpenCoordinator _fileJumpPickerOpen;
```

Initialize it in `PopupWindow.xaml.cs` with a UI-post adapter using `DispatcherPriority.Input`. In `Cleanup`, call `_fileJumpPickerOpen.Stop()`.

Replace `_fileJumpPickerOpenInProgress` guards with `_fileJumpPickerOpen.IsOpening`; keep `_activeFileJumpPicker` checks because that reference is the WPF-side identity. Replace manual session advancement/cancel-delay calls with `CancelPending()` or `Invalidate()` according to intent:

- a superseding schedule uses `TrySchedule` replacement while Delayed;
- direct navigation/double-tap invalidates pending or active authorization;
- clearing only an unshown delayed open uses `CancelPending`;
- cleanup uses `Stop`.

- [ ] **Step 4: Implement `PopupWindow.FileJumpPickerLifecycle.cs`**

Keep `ScheduleFileJumpPickerOpen`, but remove its unused `allowShellInject` parameter and update both callers. Add the collection ticket explicitly so close can invalidate only the collection session that populated this picker:

```csharp
private void ScheduleFileJumpPickerOpen(
    IntPtr dialogForPicker,
    List<FileJumpCandidate> capturedCandidates,
    int preferIdx,
    bool armHotkeyDoubleTap,
    bool autoForegroundStickyMode,
    FileJumpCandidateCollectionTicket? collectionTicket,
    Action? afterPickerAssigned = null)
```

The method snapshots cursor position/candidates/settings-derived mode, then delegates delay and authorization to `_fileJumpPickerOpen.TrySchedule`. The standalone/global picker passes `collectionTicket: null`; Hotkey and AutoForeground pass the result ticket that produced their candidate list.

Inside the authorized callback:

1. Revalidate the dialog HWND/root/focus rules already present at the UI boundary and reject if another picker reference exists.
2. Construct `FileDialogJumpPickerWindow` with the same candidates, preference, callbacks, and sticky mode.
3. Assign `_activeFileJumpPicker` before calling `Show()`.
4. In `Closed`, clear only the matching picker reference, call `_fileJumpPickerOpen.Close(ticket)`, invalidate the collection ticket captured by the schedule when present, stop Explorer monitoring, and clear double-tap state.
5. Call modeless `picker.Show()` and invoke `afterPickerAssigned` immediately after successful Show; the collection coordinator, not this partial, owns the 900ms delay.
6. On construction/Show failure, log, clear only the matching reference, stop monitoring, close/invalidate the authorization, and return false.
7. Return true only when the picker was shown; otherwise return false so the coordinator returns to Idle.

Move the standalone/global favorites picker onto the same zero-delay authorization path rather than directly assigning/showing a second Window. Preserve `standaloneTargetHwnd` and `FileJumpStandalonePasteAsync` behavior.

- [ ] **Step 5: Implement `PopupWindow.FileJumpTargetSelection.cs` and relocate double-tap clearing**

Move `ResolveFileJumpTargetHwndInternal` and `PreferCandidateIndex` without semantic changes into the target-selection partial. Move `ClearFileJumpDoubleTapState` into `PopupWindow.FileJumpHotkey.cs`, where it owns hotkey/double-tap policy, and have it cancel only pending open authorization before clearing `_fileJumpDoubleTap`.

Remove the now-empty mixed picker partial.

- [ ] **Step 6: Run lifecycle, collection, and existing policy tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpPickerOpenCoordinatorTests|FullyQualifiedName~PopupFileJumpPickerLifecycleStructureTests|FullyQualifiedName~PopupFileJumpCollectionCoordinationStructureTests|FullyQualifiedName~FileJumpDoubleTapTrackerTests|FullyQualifiedName~FileJumpAutoInteractionTrackerTests"
```

Expected: all selected tests pass.

- [ ] **Step 7: Compile all product flavors serially**

```powershell
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=Full
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=ClipboardOnly
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=FileJumpOnly
```

Expected: each build reports 0 errors.

- [ ] **Step 8: Commit**

```powershell
git add -- "src/ClipboardX.Windows/Presentation/Popup" "tests/ClipboardX.Tests/FileJump/PopupFileJumpPickerLifecycleStructureTests.cs"
git commit -m "refactor: separate file jump picker lifecycle"
```

---

### Task 7: Document the boundary and run the complete verification matrix

**Files:**
- Modify: `docs/PopupWindow-Structure.md`
- Modify: `docs/FileJump-Structure.md`
- Modify: `docs/Manual-Smoke-Test.md`
- Modify: `docs/superpowers/plans/2026-08-28-file-jump-collection-picker-lifecycle.md`

- [x] **Step 1: Update the architecture documents**

In `PopupWindow-Structure.md`, replace references to raw candidate collection threads/timers and the mixed picker partial with:

- `PopupWindow.FileJumpHotkey.cs`: manual trigger/double-tap/direct-navigation policy;
- `PopupWindow.FileJumpAutoOpen.cs`: foreground/retry/auto-navigation policy;
- `PopupWindow.FileJumpPickerLifecycle.cs`: WPF picker construction/show/close adapter;
- `PopupWindow.FileJumpTargetSelection.cs`: HWND target and preferred-candidate resolution;
- `FileJumpCandidateCollectionCoordinator`: two-channel background collection lifetime;
- `FileJumpPickerOpenCoordinator`: delayed/opening/active authorization only.

In `FileJump-Structure.md`, document the request/result phase contract, Hotkey versus AutoForeground isolation, quick-to-full threshold, 900ms post-open deferred full collection, quiet-window constants, stale-result admission checks, and the fact that services do not own WPF windows. Explicitly list Explorer polling, folder tracking, and picker-internal RefreshNavigation as neighboring but out-of-scope flows.

- [x] **Step 2: Add the manual smoke-test row**

Add this row to the FileJump section of `docs/Manual-Smoke-Test.md`:

```markdown
| FileJump collection lifecycle | In a standard Open/Save dialog, test one hotkey press, a double tap, auto-popup on foreground, and quick initial candidates followed by delayed full refresh. Hold the primary mouse button or drag during delayed refresh, then close the picker while refresh is pending. | Picker opens once, double tap navigates once, full candidates arrive only after the quiet window, and closing/replacing the picker prevents late refresh or reopen. |
```

Keep the row pending until a human runs it; do not report interactive success from automated checks.

- [x] **Step 3: Confirm no ClipboardX process or output-locking build server remains**

```powershell
procs ClipboardX
dotnet build-server shutdown
```

Expected: no running ClipboardX application owns output files; build servers shut down successfully. If `procs` is unavailable, fall back to `Get-Process -Name 'ClipboardX*' -ErrorAction SilentlyContinue`.

- [x] **Step 4: Run focused and complete tests**

```powershell
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo --filter "FullyQualifiedName~FileJumpCandidateCollection|FullyQualifiedName~FileJumpPickerOpenCoordinator|FullyQualifiedName~PopupFileJump"
dotnet test "tests/ClipboardX.Tests/ClipboardX.Tests.csproj" --no-restore --nologo
```

Expected: every selected test and the entire test assembly pass with zero failures. Record the actual passed/skipped/failed counts under `Verification Results` below.

- [x] **Step 5: Build the three products and solution serially**

```powershell
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=Full
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=ClipboardOnly
dotnet build "src/ClipboardX.Windows/ClipboardX.Windows.csproj" -c Release --no-restore --nologo -p:ClipboardXProduct=FileJumpOnly
dotnet build-server shutdown
dotnet build "clipboardx.sln" -c Release --no-restore --nologo -t:Rebuild -m:1 -p:UseSharedCompilation=false -nodeReuse:false
```

Expected: all four commands report 0 errors. Run them one at a time; do not parallelize builds that share `obj`/`bin`.

- [x] **Step 6: Search for stale ownership and inspect the final diff**

```powershell
rg -n "StaCollect|StartFullCollectForHotkey|StartFullCollectForAutoForeground|WaitForFileJumpFullCollectQuietWindow|_fileJumpHotkeyCollect|_fileJumpAutoForegroundCollect|_fileJumpPickerOpenInProgress|_fileJumpPickerSession|_fileJumpPickerOpenDelay|_fileJumpDelaySession" "src/ClipboardX.Windows/Presentation/Popup"
rg -n "DispatcherTimer" "src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpPickerLifecycle.cs" "src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpHotkey.cs" "src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpAutoOpen.cs" "src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs"
fd -t f "PopupWindow.FileJump(FullCollect|Picker)\\.cs$" "src/ClipboardX.Windows/Presentation/Popup"
git diff --check
git status --short
git diff --stat
git diff -- "src/ClipboardX.Windows/Services/FileJump" "src/ClipboardX.Windows/Presentation/Popup" "tests/ClipboardX.Tests/FileJump" "docs"
```

Expected: all three stale searches return no matches; `git diff --check` is clean; the diff contains only this approved boundary plus its tests/docs. `DispatcherTimer` may remain in unrelated Popup partials, but it must not remain in the files named above.

- [x] **Step 7: Record verification evidence**

Append a `Verification Results (YYYY-MM-DD)` section containing the exact passed/failed/skipped counts for both test commands, warning/error counts for each build, the stale-search and `git diff --check` results, and the tested commit ID. If no human ran the interactive matrix, write exactly `Manual FileJump collection lifecycle smoke test: not run; requires human verification.` Do not write provisional or pending success claims.

- [x] **Step 8: Commit the documentation and recorded evidence**

```powershell
git add -- "docs/PopupWindow-Structure.md" "docs/FileJump-Structure.md" "docs/Manual-Smoke-Test.md" "docs/superpowers/plans/2026-08-28-file-jump-collection-picker-lifecycle.md"
git commit -m "docs: record file jump coordination boundary"
```

---

## Completion Criteria

- Hotkey and AutoForeground candidate collection remain independent and stale-safe.
- Quick collection keeps the two-candidate fast path; deferred full collection begins only after a picker is actually shown and 900ms elapses.
- Mouse-down/window-move quiet waiting is bounded and independently tested.
- A delayed picker request is replaceable; Opening and Active reject duplicates; close/cleanup invalidate late callbacks.
- `PopupWindow` contains no candidate-collection worker/thread/timer implementation and no raw picker-open token/timer state.
- The legacy `PopupWindow.FileJumpFullCollect.cs` and mixed `PopupWindow.FileJumpPicker.cs` files are gone.
- All new service behavior has deterministic unit tests and both boundary moves have structure tests.
- Full, ClipboardOnly, FileJumpOnly, and serial solution Release builds pass.
- Architecture docs and manual smoke coverage describe the final ownership truthfully.
- Explorer polling, folder tracking, picker RefreshNavigation, shortcuts, settings, and user-visible timing remain unchanged.

## Verification Results (2026-08-28)

- Tested implementation commit: `7d0676a1ef3a3984e9f08532aeb901db53098621`.
- ClipboardX process check: `procs ClipboardX` found no running ClipboardX process; `dotnet build-server shutdown` completed successfully before verification and again before the serial solution rebuild.
- Focused tests (`FileJumpCandidateCollection|FileJumpPickerOpenCoordinator|PopupFileJump|FileJumpHotkeyResultAdmissionPolicy|FileJumpPickerLifetimeSession`): 49 passed, 0 failed, 0 skipped (49 total).
- Complete `ClipboardX.Tests` assembly: 896 passed, 0 failed, 0 skipped (896 total).
- Full Release product build: 0 warnings, 0 errors.
- ClipboardOnly Release product build: 0 warnings, 0 errors.
- FileJumpOnly Release product build: 0 warnings, 0 errors.
- Serial Release solution rebuild (`-t:Rebuild -m:1 -p:UseSharedCompilation=false -nodeReuse:false`): 0 warnings, 0 errors.
- Broad popup ownership scan matched only the pre-existing neighboring STA collectors: `PopupWindow.FileJumpAutoNavigate.cs:43` (`void StaCollect()`), `PopupWindow.FileJumpAutoNavigate.cs:84` (`new Thread(StaCollect)`), `PopupWindow.FileJumpAutoSync.cs:113` (`void StaCollect()`), and `PopupWindow.FileJumpAutoSync.cs:178` (`new Thread(StaCollect)`).
- A narrower scan found no removed Hotkey/AutoForeground/full-collect ownership symbols anywhere under `Presentation/Popup`, and no `StaCollect` in `PopupWindow.FileJumpHotkey.cs`, `PopupWindow.FileJumpAutoOpen.cs`, `PopupWindow.FileJumpPickerLifecycle.cs`, or `PopupWindow.FileJumpExternalRefresh.cs`.
- `DispatcherTimer` scan across the four in-scope popup partials returned no matches; the legacy `PopupWindow.FileJumpFullCollect.cs` and `PopupWindow.FileJumpPicker.cs` filename scan returned no matches.
- The two new service boundaries contain no `System.Windows`, Dispatcher, `PopupWindow`, `FileDialogJumpPickerWindow`, or `AppSettings` references.
- `git diff --check`: clean.

Manual FileJump collection lifecycle smoke test: not run; requires human verification.
