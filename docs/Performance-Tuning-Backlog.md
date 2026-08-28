# Performance Tuning Backlog

> Status: living backlog
>
> Last updated: 2026-08-27

本文档记录开发过程中已经观察到、但尚未进入实施阶段的跨模块性能与资源占用问题。它不是承诺排期，也不授权顺手修改运行行为；每一项在实施前都应重新测量、单独确定边界，并建立对应的回归清单。

## Entry Format

后续条目至少应记录：

- 现象与可复查证据；
- 当前触发条件、频率和生命周期；
- 已知成本与仍待测量的部分；
- 候选方案及其 trade-off；
- 实施前基线、验收指标和功能回归范围；
- 相关代码位置与状态。

## PERF-ES-001: Desktop Selection Clipboard Capture

- **Status:** implemented; interactive regression pending
- **Scope:** Copy To / Move To invoked for a desktop selection, especially with an elevated main process

### Evidence and Root Cause

原实现先尝试 desktop Shell automation；返回空选区时由普通权限 helper 合成 `Ctrl+C`，从系统剪贴板读取 `CF_HDROP`，随后恢复原剪贴板。进程内 `ClipboardGate` 无法抑制提权主进程收到的临时 `WM_CLIPBOARDUPDATE`，因此主进程会读取临时文件列表、写历史并播放复制音效，同时与 helper 争用剪贴板。

诊断日志中已解析的成功 desktop 样本分成两个区间：常规约 328–539ms；三次剪贴板恢复失败分别约 5507ms、5531ms 和 5615ms。长尾样本均出现 `CLIPBRD_E_CANT_OPEN`，并且 picker 直到恢复重试结束后才显示。

### Implemented Changes

1. 常规 desktop 选区改为 `IFolderView2::GetSelection(FALSE)` + `IShellItemArray`，不访问系统剪贴板；
2. 空选区与接口不可用使用不同结果，权威空选区不会进入 fallback；
3. fallback 拆成独立类，仅作为 Shell 路径不可用时的兼容手段；
4. fallback 通过独立 per-user named-pipe capture lease 通知主进程抑制内部剪贴板事务；正常完成、断连和超时均释放；
5. lease 最大 15 秒，结束后保留 750ms 回波窗口；pipe ACL 只允许当前 SID，但不要求相同 integrity level。

### Remaining Measurement

- 在 desktop 单选、多选、文件夹和混合选区上记录 picker 显示 P50/P90/P99；
- 验证提权主进程 + 普通权限 Explorer 下没有合成历史条目或通知音；
- 记录 native desktop reader unavailable、legacy automation 和 clipboard fallback 的实际命中率；
- 对不同 Windows 11 Explorer 版本重复验证 `GetSelection` 与 `ERROR_NOT_FOUND + ItemCount(Selection)=0` 兼容分支。

相关结构与回归矩阵见 `Explorer-Selection-Structure.md` 和 `Manual-Smoke-Test.md`。

## PERF-FJ-001: Explorer Path Polling

- **Status:** background single-flight and WinEvent hint implemented; interactive measurement pending
- **Scope:** FileJump picker opened while an Explorer window remains foreground
- **Current interval:** 600 ms (about 1.67 polls per second)

### Observation and Evidence

同一个 Explorer HWND 内导航不会触发前台窗口切换事件。为了让已打开的 FileJump picker 及时加入新目录，`ExplorerPathPollCoordinator` 保留 600ms 定时信号；路径发生变化时才重新采集候选并刷新 picker。

轮询不是常驻任务。picker 关闭、目标 HWND 失效、目标不再处于前台，或显式停止轮询时，计时器都会停止。

每次 fresh 读取由 `ExplorerWindowPathResolver` 完成，并会：

1. 绕过 15 秒 Shell Explorer 窗口缓存；
2. 重新枚举 `Shell.Application.Windows` 并创建、读取和释放相关 COM 对象；
3. 当 COM 路径缺失或匹配可信度不足时，可能退回 UI Automation 路径读取；
4. 在 `ExplorerPathReadWorker` 的持久 STA 后台线程执行。

Timer Tick 只检查 picker/HWND/foreground 并申请 generation-bound lease。任意时刻最多一个物理读取；超过 600ms 时后续信号合并为一个最新请求。stop、target replacement 和迟到 Dispatcher completion 均由 session generation 拒绝。路径变化刷新候选但不重启 monitor，消除了原实现立即进行第二次 fresh read 的重复工作。

相关实现：

- `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollCoordinator.cs`
- `src/ClipboardX.Windows/Services/FileJump/ExplorerPathPollSession.cs`
- `src/ClipboardX.Windows/Services/FileJump/ExplorerPathReadWorker.cs`
- `src/ClipboardX.Windows/Features/FileJump/ExplorerPathResolution/`
- `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.ExplorerPathMonitoring.cs`

### Current Assessment

picker 关闭或 Explorer 不在前台时没有 timer、COM 或 UIA 活动。`ExplorerPathReadWorker` 在第一次使用时才创建；创建后以一个阻塞等待队列的后台 STA 线程保留到 Popup cleanup，因此空闲 CPU 近似为零，但仍有线程对象与栈保留成本。可能阻塞的 COM/UIA 已不在 UI Dispatcher 上执行，并发积压已由 single-flight/coalescing 限制；单次调用的 CPU、COM/UIA 分段延迟和端到端长尾仍未形成可比较基线。

在没有测量数据前，不应仅凭 600 ms 常量判断是否需要简单调大间隔。降低频率会直接增加 picker 感知目录变化的延迟，而直接复用 15 秒缓存会破坏该轮询检测新路径的目的。

### Navigation Hint and Bounded Telemetry (2026-08-28)

已实现进程范围的 `EVENT_OBJECT_NAMECHANGE` / `EVENT_OBJECT_VALUECHANGE` WinEvent hint：只在 picker 正在监控前台 Explorer frame 时安装，验证事件 HWND 归属、150ms 限频并合并 Dispatcher 突发。事件本身不读取路径，只调用现有 `RequestRead(NavigationHint)`，因此与 timer 共用相同的 single-flight、generation、前台检查和迟到结果拒绝。hook 安装失败或 Explorer 不发事件时，600ms timer 继续提供完整兜底。

协调器同时新增有界 telemetry。它每 30 次已接受物理读取或 session 结束时写一条汇总，包含 baseline/timer/hint signal、busy coalescing、timer/hint 物理读取数、hint 直接观察到 changed 的次数、baseline/unchanged/unavailable/changed observation 以及总读取耗时 P50/P90/P99/max。不会每 600ms 写一条日志。旧 target 的迟到 completion 不计入新 target。

这一步有意不做自适应降频：先用 `hint` 数量、hint 后实际 `changed` 命中、coalescing 比例和读取分位数判断事件的覆盖率与噪声。若事件覆盖不足，直接降频会扩大漏报后的感知延迟；若事件可靠，再单独批准快速期/稳定期 backoff。

### Candidate Improvements

1. **自适应轮询**：交互刚发生时保持较短间隔，连续无变化后逐步降频；需要先建立目录变化到 picker 更新的延迟基线。
2. **事件覆盖实测**：现有 WinEvent hint 已接入；在 Windows 11 多标签下测量事件命中/噪声。只有 WinEvent 覆盖不足且收益明确时，再评估 `NavigateComplete2`，且不得另建并发读取路径。
3. **有界 fresh cache**：为同一 HWND 引入远短于通用 15 秒缓存的专用快照，并在已知导航事件时失效。必须证明不会漏掉同窗口快速导航。
4. **诊断分段**：为 catalog enumerate、HWND match 和 UIA fallback 添加仅在显式性能诊断模式启用的计时，以免测量本身持续产生 I/O。

### Measurement Plan

实施后续调优前，记录同一套场景的 P50/P90/P99 与最大值：

- 每次 fresh 路径解析总耗时；
- COM 枚举、COM 匹配、UIA fallback 分段耗时；
- 同时打开 1、5、10 个 Explorer 窗口时的差异；
- picker 打开期间的 UI Dispatcher 卡顿和未完成请求数；
- Explorer 普通窗口、Win11 多标签、Shell 忙碌/无响应场景；
- 从目录实际变化到 picker 完成刷新之间的端到端延迟。
- 每个 session 的 timer/hint 信号比例、busy coalescing 比例，以及 hint 到 changed observation 的相关性。

诊断日志应限频或仅在显式性能诊断模式下启用，避免测量本身改变结果。

### Acceptance and Regression Scope

- **Automated:** UI Dispatcher 不再承担 fresh COM/UIA 路径读取；
- **Automated:** 任意时刻最多一个物理读取，stop/target replacement 的迟到结果被拒绝；
- **Automated:** WinEvent callback 突发只排队一个 UI hint，stop/target replacement 后已排队 hint 被拒绝；
- **Automated:** telemetry 有界聚合且旧 target 不污染新 session；
- **Automated:** Full、ClipboardOnly、FileJumpOnly、串行完整 solution rebuild 与 906 项测试通过；
- **Pending measurement:** 路径变化到 picker 更新的交互延迟不劣于批准的阈值；
- **Pending manual:** picker 关闭、Explorer 失去前台、HWND 失效和应用清理后无可见迟到刷新；
- **Pending manual:** Explorer 多窗口/多标签、文件对话框自动同步及 picker 手动导航语义保持一致。
