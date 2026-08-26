# Explorer Selection Capture Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 将 Explorer/桌面选区采集拆成清晰的类级职责，并让桌面常规采集不再写系统剪贴板，同时保护仍需保留的跨进程剪贴板兜底。

**Architecture:** `ExplorerSelectionCollector` 收敛为协调入口；普通 Explorer automation、桌面原生 Shell view、剪贴板 fallback 和窗口分类各自独立。桌面通过 `IFolderView2::GetSelection(FALSE)` 获取 `IShellItemArray`；helper 只有在原生读取不可用时才进入带主进程 suppression 的 fallback。

**Tech Stack:** .NET 8, WPF, xUnit, Windows Shell COM, named pipes

**Spec:** `docs/Explorer-Selection-Capture-Design.md`

## Global Constraints

- 保持 `ClipboardManager` / `ClipboardManager.Services` 现有命名空间，不在本阶段做命名空间迁移。
- 不改变目标文件夹 picker、文件复制/移动执行或 FileJump Explorer 路径轮询。
- 路径只接受当前存在的文件或目录，按不区分大小写去重并保持原顺序。
- 桌面原生读取成功时，空选区不得触发剪贴板 fallback。
- helper fallback 的临时剪贴板更新不得写历史、触发 AutoBatch 或播放复制通知音。
- 每个行为改动遵循 RED → GREEN → REFACTOR，并在提交前运行完整验证。

---

### Task 1: Extract classification and capture-result policy

**Files:**
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/ExplorerWindowClassifier.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/ExplorerSelectionReadResult.cs`
- Modify: `src/ClipboardX.Windows/Services/ExplorerSelectionCollector.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/ExplorerWindowClassifierTests.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/ExplorerSelectionReadResultTests.cs`
- Modify: `tests/ClipboardX.Tests/ExplorerSelectionCollectorTests.cs`

**Interfaces:**
- Produces: `ExplorerWindowClassifier.IsDesktopHost(string?)`, `ExplorerWindowClassifier.IsExplorerHost(string?)`.
- Produces: `ExplorerSelectionReadResult.Available(IReadOnlyList<string>)`, `.Unavailable()`, `.CanFallback`, `.Paths`.
- `ExplorerSelectionCollector` remains the compatibility facade for existing callers.

- [x] **Step 1: Write failing classifier and result-policy tests**

  Tests call the new types directly and assert case-insensitive host recognition plus the distinction between available-empty and unavailable.

- [x] **Step 2: Run the focused tests and verify RED**

  Run: `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~ExplorerSelection" --nologo`

  Expected: compilation fails because the new production types do not exist.

- [x] **Step 3: Implement the two focused types and delegate the old facade methods**

  Move only classification decisions and result semantics; do not move Shell or clipboard code yet.

- [x] **Step 4: Run focused tests and verify GREEN**

- [x] **Step 5: Commit the independently reviewable extraction**

  Commit message: `refactor: extract explorer selection policies`

### Task 2: Add side-effect-free desktop Shell selection reader

**Files:**
- Create: `src/ClipboardX.Windows/Platform/Windows/Shell/DesktopShellViewProvider.cs`
- Create: `src/ClipboardX.Windows/Platform/Windows/Shell/ShellItemArrayPathReader.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/DesktopShellSelectionReader.cs`
- Modify: `src/ClipboardX.Windows/Services/ExplorerShellLauncher.cs`
- Modify: `src/ClipboardX.Windows/Services/ExplorerSelectionCollector.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/ShellItemArrayPathReaderTests.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/DesktopSelectionPolicyTests.cs`

**Interfaces:**
- Produces: `DesktopShellViewProvider.TryOpen(out DesktopShellViewLease?)`.
- Produces: `ShellItemArrayPathReader.Read(IExplorerShellItemArray)`.
- Produces: `DesktopShellSelectionReader.Read()` returning `ExplorerSelectionReadResult`.
- Consumes: Task 1 result semantics.

- [x] **Step 1: Write failing path conversion and desktop policy tests**

  Use a small in-memory shell-item-array adapter so tests assert real path filtering, order and deduplication without depending on current desktop selection. The policy test proves available-empty does not request fallback and unavailable does.

- [x] **Step 2: Run focused tests and verify RED**

- [x] **Step 3: Implement minimal Shell COM provider and item-array reader**

  Query the active desktop view for `IFolderView2`; call `GetSelection(FALSE)` and handle `S_FALSE` as available-empty. Convert each item with `SIGDN_FILESYSPATH`; release every COM object and returned `CoTaskMem` string.

- [x] **Step 4: Route desktop capture through the new reader**

  Keep the current automation path only as a compatibility fallback when native access is unavailable; do not use it after an authoritative available-empty result.

- [x] **Step 5: Run focused tests and verify GREEN**

- [x] **Step 6: Run the full suite and three product builds**

- [x] **Step 7: Commit the desktop reader**

  Commit message: `fix: read desktop selection without clipboard`

### Task 3: Extract automation and clipboard fallback classes

**Files:**
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/ExplorerAutomationSelectionReader.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/ExplorerClipboardSelectionFallback.cs`
- Modify: `src/ClipboardX.Windows/Services/ExplorerSelectionCollector.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/ExplorerSelectionCaptureCoordinatorTests.cs`

**Interfaces:**
- Produces: `ExplorerAutomationSelectionReader.Read(IntPtr)`.
- Produces: `ExplorerClipboardSelectionFallback.Read(IntPtr)`.
- `ExplorerSelectionCollector.Collect(IntPtr)` becomes coordination only.

- [x] **Step 1: Write failing coordinator tests**

  Cover desktop/native available, desktop/native unavailable, ordinary Explorer automation success, fallback success, foreground change and empty results. Assert returned paths and selected strategy, not fake call counts.

- [x] **Step 2: Run focused tests and verify RED**

- [x] **Step 3: Move automation code without semantic change**

- [x] **Step 4: Move backup/SendInput/read/restore code without semantic change**

- [x] **Step 5: Reduce `ExplorerSelectionCollector` to root resolution and orchestration**

- [x] **Step 6: Run focused and full tests, then verify file responsibility with diff review**

- [x] **Step 7: Commit the class-level split**

  Commit message: `refactor: separate explorer selection capture responsibilities`

### Task 4: Protect helper clipboard fallback across processes

**Files:**
- Modify: `src/ClipboardX.Windows/App/App.FileTransferCommands.cs`
- Modify: `src/ClipboardX.Windows/App.xaml.cs`
- Modify: `src/ClipboardX.Windows/Services/Clipboard/ClipboardGate.cs`
- Create: `src/ClipboardX.Windows/Services/Clipboard/ExternalClipboardCaptureGateState.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/FileTransferCaptureGateProtocol.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/FileTransferCaptureGateClient.cs`
- Create: `src/ClipboardX.Windows/Services/ExplorerSelection/FileTransferCaptureGateServer.cs`
- Modify: `src/ClipboardX.Windows/Services/ExplorerSelection/ExplorerClipboardSelectionFallback.cs`
- Create: `tests/ClipboardX.Tests/ExplorerSelection/FileTransferCaptureGateTests.cs`

**Interfaces:**
- Produces: a dedicated per-user named-pipe lease whose connection lifetime represents capture-start through capture-end.
- Produces: an external `ClipboardGate` lease with bounded expiry and disconnect cleanup.
- Keeps the existing normalized `FileTransferCommandRequest` pipe unchanged.

- [x] **Step 1: Write failing protocol state tests**

  Cover start → active, complete → inactive, connection loss → inactive, duplicate completion, and expiry. Drive a deterministic clock through the state object and assert `ClipboardGate`-visible state.

- [x] **Step 2: Run focused tests and verify RED**

- [x] **Step 3: Implement the minimal protocol and bounded external gate state**

- [x] **Step 4: Open the capture lease immediately before fallback reads or writes the clipboard and close it through deterministic disposal**

- [x] **Step 5: Keep the existing completed request pipe and payload unchanged**

- [x] **Step 6: Run focused/full tests and exercise abrupt client disconnect**

- [x] **Step 7: Commit the cross-process protection**

  Commit message: `fix: suppress brokered clipboard capture echoes`

### Task 5: Documentation and release-grade verification

**Files:**
- Modify: `docs/Performance-Tuning-Backlog.md`
- Create: `docs/Explorer-Selection-Structure.md`
- Modify: `docs/Project-Structure.md`
- Modify: `docs/Manual-Smoke-Test.md`

**Interfaces:**
- Documents ownership, fallback semantics, measurements and the manual matrix.

- [ ] **Step 1: Update architecture documents with final file ownership and measured behavior**

- [ ] **Step 2: Run `dotnet test tests/ClipboardX.Tests/ClipboardX.Tests.csproj -c Release --no-restore --nologo`**

- [ ] **Step 3: Build Full, ClipboardOnly and FileJumpOnly in Release**

- [ ] **Step 4: Run `dotnet build clipboardx.sln -c Release --no-restore --nologo`**

- [ ] **Step 5: Review `git diff --check`, `git status --short`, and the complete diff**

- [ ] **Step 6: Execute the manual Windows matrix and record observed latency/sound/history results**

- [ ] **Step 7: Commit documentation and verified final state**

  Commit message: `docs: document explorer selection capture boundaries`
