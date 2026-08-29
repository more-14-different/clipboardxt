# Explorer Selection Capture Design

## Scope

本阶段只处理“复制到/移动到”命令取得 Explorer、桌面或 Everything 当前选区的职责边界、剪贴板副作用和可观测延迟。目标文件夹 picker、实际文件复制/移动、FileJump 的 Explorer 路径轮询不在本阶段改动。

## Confirmed Problem

提权主进程会启动普通权限 helper。桌面 Shell 自动化读取为空时，helper 通过合成 `Ctrl+C` 把选区写入系统剪贴板，再恢复原内容。`ClipboardGate` 仅存在于 helper 进程内，主进程因而把临时写入和恢复当作真实复制：播放通知音、读取和写入历史，并可能与 helper 争用剪贴板。诊断日志中的正常延迟约为 0.33–0.54 秒；恢复失败样本约为 5.5–5.6 秒。

## Responsibility Boundaries

- `ExplorerSelectionCollector`：只解析目标根窗口、选择采集策略并汇总结果。
- `ExplorerWindowClassifier`：只识别 Explorer/桌面宿主窗口类和 Everything 主窗口类（含命名实例）。
- `ExplorerAutomationSelectionReader`：只通过 `Shell.Application.Windows` 读取普通 Explorer 选区。
- `DesktopShellSelectionReader`：只通过桌面活动 Shell view 的 `IFolderView2::GetSelection(FALSE)` 读取文件系统路径，不访问系统剪贴板。
- `ExplorerClipboardSelectionFallback`：只承载最后兜底的备份、合成复制、读取和恢复事务。
- `DesktopShellViewProvider`：只负责取得桌面活动 `IShellView` 并管理 COM 生命周期。
- `ShellItemArrayPathReader`：只把 `IShellItemArray` 转成有效、去重的文件系统路径。
- `FileTransferCaptureGate`：helper 在必须进入剪贴板 fallback 时，通过独立的 per-user named pipe 持有 capture lease；主进程按连接生命周期进入外部内部事务抑制，无论成功、断连或超时都退出。

目录按已有 capability 规则放入 `Services/ExplorerSelection/`；原生 Shell COM 获取机制放入 `Platform/Windows/Shell/`。命名空间维持现状，避免把文件拆分同时扩大成命名空间迁移。

## Capture Policy

1. 桌面宿主先调用 `DesktopShellSelectionReader`。
2. 原生读取成功时，即使选区为空也视为权威结果，不触碰剪贴板。
3. 原生接口不可用或调用失败时，才允许进入剪贴板 fallback。
4. 普通 Explorer 先保持现有 Shell automation 兼容路径；本阶段不改变 Win11 多标签匹配策略。
5. Everything 使用其“复制选定项”行为产生 `CF_HDROP`，并复用同一剪贴板 fallback 事务。
6. fallback 的临时剪贴板更新不得进入主进程历史、AutoBatch 或通知音流程。
7. helper 崩溃或连接中断时，主进程抑制必须有上限并自动释放。

Capture gate 不复用传递源路径的命名管道。路径请求是一次性消息，capture gate 是有生命周期的租约；拆开后，断连本身即可成为清理信号，也不会要求文件传输消息格式承担剪贴板事务状态。

桌面 Shell view 在当前 Windows 版本的空选区实测会返回
`HRESULT_FROM_WIN32(ERROR_NOT_FOUND)`，而不一定是文档列出的 `S_FALSE`。
实现只有在同一 view 的 `ItemCount(SVGIO_SELECTION)` 同时成功确认数量为 0 时，
才把该返回值解释为权威空选区；其它失败仍进入兼容路径。

## Invariants

- 选区采集不得改变文件传输的源路径归一化规则。
- 虚拟 Shell 项目不伪装成文件系统路径；只接受 `SIGDN_FILESYSPATH` 成功返回且当前存在的文件或目录。
- 路径比较不区分大小写，并保持 Shell 返回顺序。
- COM 对象和 `CoTaskMem` 字符串在所有分支释放。
- 空选区与读取失败是不同结果，只有读取失败允许 fallback。
- 非 helper、非 fallback 的普通剪贴板更新行为完全不变。

## Validation

Automated gates:

- selection policy tests cover desktop success-empty, success-with-paths, unavailable fallback, normal Explorer compatibility, deduplication and invalid paths;
- helper protocol tests cover start/end, disconnect and timeout release semantics;
- all `ClipboardX.Tests` pass;
- `Full`, `ClipboardOnly`, and `FileJumpOnly` builds pass;
- the solution builds.

Manual Windows smoke tests:

- desktop single file, multiple files, folder and mixed selection;
- Explorer single/multiple selection;
- Everything single/multiple file and folder selection;
- elevated main process with unelevated Explorer;
- empty selection;
- clipboard initially contains text, image, files, or is empty;
- no extra clipboard history item and no internal copy-start/copy-success sound;
- picker appearance has no multi-second clipboard restore tail.

## Rollback Boundary

原生 desktop reader、跨进程 suppression 和类拆分分别保持独立提交。若原生接口在某 Windows 版本不可靠，可单独回退该 reader 并保留职责拆分和协议保护；不需要回退目录架构或文件传输执行层。
