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

- **Status:** observed, not scheduled
- **Scope:** FileJump picker opened while an Explorer window remains foreground
- **Current interval:** 600 ms (about 1.67 polls per second)

### Observation and Evidence

同一个 Explorer HWND 内导航不会触发前台窗口切换事件。为了让已打开的 FileJump picker 及时加入新目录，`PopupWindow.FileJumpExternalRefresh.cs` 使用 WPF `DispatcherTimer` 定期读取目标 Explorer 的当前路径；路径发生变化时才重新采集候选并刷新 picker。

轮询不是常驻任务。picker 关闭、目标 HWND 失效、目标不再处于前台，或显式停止轮询时，计时器都会停止。

当前每次路径读取调用 `FileManagerPathCollector.TryGetFolderForWindow(hwnd, fresh: true)`。对于 Explorer，这会：

1. 绕过 15 秒 Shell Explorer 窗口缓存；
2. 重新枚举 `Shell.Application.Windows` 并创建、读取和释放相关 COM 对象；
3. 当 COM 路径缺失或匹配可信度不足时，可能退回 UI Automation 路径读取；
4. 从 WPF Dispatcher 的 Tick 发起，因此慢调用可能直接增加 UI 线程延迟。

相关实现：

- `src/ClipboardX.Windows/Presentation/Popup/PopupWindow.FileJumpExternalRefresh.cs`
- `src/ClipboardX.Windows/Features/FileJump/FileManagerPathCollector.WindowResolution.cs`
- `src/ClipboardX.Windows/Features/FileJump/FileManagerPathCollector.ExplorerShell.cs`

### Current Assessment

常态资源成本为零，成本集中在“picker 打开且 Explorer 保持前台”的短时交互窗口。单次调用的实际 CPU、COM/UIA 延迟和长尾尚未形成可比较基线；Explorer 窗口较多、Shell 忙碌或进入 UIA fallback 时，存在 UI Dispatcher 短暂停顿风险。

在没有测量数据前，不应仅凭 600 ms 常量判断是否需要简单调大间隔。降低频率会直接增加 picker 感知目录变化的延迟，而直接复用 15 秒缓存会破坏该轮询检测新路径的目的。

### Candidate Improvements

1. **后台读取 + latest-result gate（优先评估）**：把 fresh COM/UIA 读取移出 UI Dispatcher，只在 UI 线程验证最新结果并刷新 picker。必须处理 HWND 失效、picker 关闭、迟到结果和 COM apartment 模型。
2. **Single in-flight / request coalescing**：前一次读取未完成时不并发启动下一次，最多保留一个最新目标请求，避免慢 Shell/UIA 调用堆积。
3. **自适应轮询**：交互刚发生时保持较短间隔，连续无变化后逐步降频；需要验证目录切换后的可感知延迟。
4. **事件驱动或 Shell 通知**：研究是否能可靠获得当前标签页/窗口路径变化通知。Windows 版本、多标签 Explorer 和第三方管理器兼容性风险最高，不应先于测量和后台化方案。
5. **有界 fresh cache**：为同一 HWND 引入远短于通用 15 秒缓存的专用快照，并在已知导航事件时失效。必须证明不会漏掉同窗口快速导航。

### Measurement Plan

实施任何优化前，记录同一套场景的 P50/P90/P99 与最大值：

- 每次 fresh 路径解析总耗时；
- COM 枚举、COM 匹配、UIA fallback 分段耗时；
- 同时打开 1、5、10 个 Explorer 窗口时的差异；
- picker 打开期间的 UI Dispatcher 卡顿和未完成请求数；
- Explorer 普通窗口、Win11 多标签、Shell 忙碌/无响应场景；
- 从目录实际变化到 picker 完成刷新之间的端到端延迟。

诊断日志应限频或仅在显式性能诊断模式下启用，避免测量本身改变结果。

### Acceptance and Regression Scope

- UI Dispatcher 不再承担可能阻塞的 fresh COM/UIA 路径读取，或测量证明保留它更合理；
- 任意时刻最多存在一个有效的目标读取，迟到结果不能刷新已关闭或已切换目标的 picker；
- 路径变化到 picker 更新的交互延迟不劣于批准的阈值；
- picker 关闭、Explorer 失去前台、HWND 失效和应用清理后均无残留轮询；
- Explorer 多窗口/多标签、文件对话框自动同步及 picker 手动导航语义保持一致；
- Full、ClipboardOnly、FileJumpOnly 构建与相关测试全部通过。
