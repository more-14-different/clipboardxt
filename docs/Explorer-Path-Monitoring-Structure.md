# Explorer Path Monitoring Structure

FileJump picker 打开期间需要感知同一 Explorer HWND 内的目录导航。前台窗口事件看不到这种变化，因此当前仍保留 600ms 可靠性轮询；轮询只发出读取请求，不在 WPF Dispatcher 上执行 Shell COM 或 UI Automation。

## Runtime Flow

```text
Popup foreground adapter
  ├─ refresh candidates once
  └─ ExplorerPathPollCoordinator.Start(explorerFrame)
       ├─ 600ms timer signal
       ├─ ExplorerPathPollSession grants generation-bound lease
       ├─ ExplorerPathReadWorker (persistent STA, one work item)
       │    └─ FileManagerPathCollector compatibility facade
       │         └─ ExplorerWindowPathResolver
       │              ├─ ExplorerShellWindowCatalog
       │              ├─ existing UIA folder reader (when needed)
       │              └─ ExplorerPathMergePolicy
       └─ Dispatcher completion
            ├─ stale/ineligible/unavailable: ignore
            ├─ baseline/unchanged: retain state
            └─ changed: refresh candidates once, keep session running
```

## File Ownership

| File | Responsibility |
|---|---|
| `Services/FileJump/ExplorerPathPollSession.cs` | Pure generation, target, single-flight lease, baseline and path-transition state. No WPF, threads, COM or timers. |
| `Services/FileJump/ExplorerPathPollCoordinator.cs` | Monitoring lifecycle, 600ms signal, eligibility checks, physical single-flight/coalescing, stale completion rejection and changed-path callback. |
| `Services/FileJump/ExplorerPathReadWorker.cs` | Lazily starts one persistent background STA thread and executes bounded serialized path reads. |
| `Services/FileJump/FileJumpRepeatingTimer.cs` | Replaceable repeating-timer mechanism; production uses `DispatcherTimer`, tests use a fake handle. |
| `Services/FileJump/FileJumpExternalFolderResolver.cs` | Cached/fresh/recent-folder policy used when AutoSync resolves the external window that preceded a file dialog. The caller runs it in the existing STA collect phase. |
| `Features/FileJump/ExplorerPathResolution/ExplorerShellWindowCatalog.cs` | `Shell.Application.Windows` enumeration, immutable entries, 15s/60s cache rules, enumeration locking and deterministic COM release. |
| `Features/FileJump/ExplorerPathResolution/ExplorerWindowPathResolver.cs` | Match one Explorer frame to catalog entries, decide strict/relaxed UIA fallback, and combine sources. |
| `Features/FileJump/ExplorerPathResolution/ExplorerPathMergePolicy.cs` | Pure COM/UI path preference policy. |
| `Features/FileJump/FileManagerPathCollector.ExplorerDependencies.cs` | Composition boundary and temporary compatibility delegate; no Shell enumeration or resolution algorithm. |
| `Presentation/Popup/PopupWindow.ExplorerPathMonitoring.cs` | Popup-specific target normalization, picker/foreground eligibility, coordinator lifecycle calls and refresh callback. |
| `Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs` | Candidate collection and picker refresh only; it does not own polling or path reads. |
| `Presentation/Popup/PopupWindow.FileJumpDialogForeground.cs` | File-dialog foreground-root predicate shared by auto-open, auto-navigate and auto-sync. |

## Concurrency Invariants

- `DispatcherTimer` Tick 只进行 HWND/picker/foreground 检查与请求合并。
- 监控链路的 fresh Shell/UIA 解析仅在 `ExplorerPathReadWorker` 的 STA 线程执行。
- worker 延迟到第一次读取才创建；monitor 停止后线程阻塞等待而不轮询，并在 Popup cleanup 时结束。
- AutoSync 的 cached/fresh external-folder 解析通过 `FileJumpExternalFolderResolver` 在已有的 `ClipboardX-FileJump-AutoSync-Collect` STA 线程执行；Popup Dispatcher 只捕获不可变设置与快照。
- coordinator-level busy 状态跨 session generation 保持，因此切换 Explorer target 时旧读取尚未完成也不会并发启动新 COM 读取。
- busy 期间的多个 timer/event 信号折叠为一个最新读取请求；旧读取落地后才启动。
- `Stop`、target replacement、picker closure、foreground loss 与无效 HWND 都会使旧 lease 的 completion 失效。
- 已执行中的 COM 调用不强制中止；其结果通过 generation/target/eligibility 验证丢弃。
- 第一次有效路径只建立 baseline，不重复刷新已经由前台切换触发的候选采集。
- 路径变化回调只刷新候选，不重启 monitor，因此不会立即产生第二次 fresh read。

## Event-Driven Boundary

`ExplorerPathPollCoordinator.RequestRead(ExplorerPathReadTrigger.NavigationHint)` 已提供事件提示入口，和 timer 共用同一 single-flight 与迟到结果规则。本阶段未注册事件源：

- `SHChangeNotifyRegister` 面向 Shell/文件系统内容变化，不是当前 Explorer view 导航的直接契约；
- `DWebBrowserEvents2.NavigateComplete2` 可作为候选，但需要验证现代 Windows 11 多标签 Explorer 的覆盖率与对象生命周期；
- WinEvent/UIA property change 只能作为提示，路径仍由 resolver 权威读取。

在事件源通过单窗口、多窗口、多标签、前后台切换和 Explorer 重启矩阵前，600ms 轮询不会被删除。后续可以让事件提示即时读取，并在长时间无变化时自适应退避轮询。

## Automated Evidence

2026-08-27 Release 验证：

- FileJump/ExplorerPath 聚焦测试：121 passed；
- 完整 `ClipboardX.Tests`：712 passed；
- Full、ClipboardOnly、FileJumpOnly：各自 0 warning / 0 error；
- 完整 solution：0 warning / 0 error。

测试覆盖 session generation、single-flight、coalescing、baseline/change、大小写等价、不可用结果、stop/replace 迟到结果、600ms 配置、STA worker、catalog cache、resolver match/UIA fallback、AutoSync external-folder policy 和 Popup 结构边界。

## Manual Regression Still Required

- Explorer 单窗口连续前进/后退/地址栏导航；
- 多 Explorer 窗口与 Windows 11 多标签；
- picker 打开时 target 失去前台、窗口关闭和 picker 关闭；
- Shell 忙碌或人为阻塞超过 600ms 时 UI 响应与未完成读取数量；
- 路径变化至 picker 更新的 P50/P90/P99 和最大延迟。

在这些场景实际观察前，只能确认线程与状态边界正确，不能声称交互延迟或事件覆盖率已经达到最终最优。
