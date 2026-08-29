# Explorer Selection Structure

“复制到/移动到”需要在不取得 Explorer 或 Everything 进程所有权的前提下读取当前文件/文件夹选区。该流程同时跨越 Shell COM、提权/普通权限 helper、系统剪贴板和主进程剪贴板监听，因此按“策略、读取机制、副作用事务、跨进程租约”拆分，而不是集中在一个静态采集器中。

## Runtime Flow

```text
ExplorerSelectionCollector
  ├─ desktop
  │   └─ DesktopSelectionCaptureStrategy
  │       ├─ DesktopShellSelectionReader        authoritative
  │       │   └─ IFolderView2::GetSelection
  │       ├─ ExplorerAutomationSelectionReader  compatibility
  │       └─ ExplorerClipboardSelectionFallback last resort
  ├─ Explorer window
  │   ├─ ExplorerAutomationSelectionReader
  │   └─ ExplorerClipboardSelectionFallback     only when automation is empty
  └─ Everything window
      └─ ExplorerClipboardSelectionFallback     Ctrl+C / CF_HDROP
```

桌面原生 reader 返回 `ExplorerSelectionReadResult`，明确区分：

- `Available(paths)`：Shell view 已给出权威结果；即使 `paths` 为空也不得触碰剪贴板；
- `Unavailable()`：接口、view 或 COM 调用不可用，允许进入兼容路径。

## File Ownership

| File | Responsibility |
|---|---|
| `Services/ExplorerSelectionCollector.cs` | 解析来源根窗口并组装采集策略；不直接操作 COM、键盘或剪贴板。 |
| `Services/ExplorerSelection/ExplorerSelectionCaptureCoordinator.cs` | 在桌面策略、普通 Explorer automation 和 fallback 之间选择。 |
| `Services/ExplorerSelection/ExplorerWindowClassifier.cs` | 识别 Explorer/桌面窗口类，以及 Everything 主窗口和命名实例窗口类。 |
| `Services/ExplorerSelection/DesktopShellSelectionReader.cs` | 把桌面 selection source 转成 available/unavailable 结果。 |
| `Services/ExplorerSelection/DesktopSelectionCaptureStrategy.cs` | 原生 desktop reader 优先；仅 unavailable 才进入 legacy/fallback。 |
| `Services/ExplorerSelection/ExplorerAutomationSelectionReader.cs` | 通过 `Shell.Application.Windows`/`SelectedItems` 读取普通 Explorer 和 legacy desktop 选区。 |
| `Services/ExplorerSelection/ExplorerClipboardSelectionFallback.cs` | 备份剪贴板、合成 `Ctrl+C`、读取 `CF_HDROP` 并有条件恢复。 |
| `Platform/Windows/Shell/DesktopShellViewProvider.cs` | 获取 desktop active `IShellView`，声明 Shell COM ABI，并管理 view 生命周期。 |
| `Platform/Windows/Shell/DesktopShellSelectionSourceProvider.cs` | 调用 `IFolderView2::GetSelection(FALSE)` 并提供可释放的 item-array source。 |
| `Platform/Windows/Shell/ShellItemArrayPathReader.cs` | 将 Shell items 转成存在、去重且保持顺序的文件系统路径。 |
| `Services/ExplorerSelection/FileTransferCaptureGate*.cs` | 以独立 per-user named-pipe 连接作为跨进程内部剪贴板事务租约。 |
| `Services/Clipboard/ExternalClipboardCaptureGateState.cs` | 管理外部 lease、最大时长和结束后的回波抑制窗口。 |

## Clipboard Fallback Boundary

fallback 仍为兼容所需，但不再是桌面常规路径。进入 fallback 时：

1. client 连接主进程 capture-gate pipe，并完成 start/ready handshake；
2. 主进程 `ClipboardGate` 在 lease 期间忽略相应 `WM_CLIPBOARDUPDATE`；
3. helper 执行备份、合成复制、读取和恢复；
4. 正常 Dispose 发送完成消息；进程崩溃时 pipe 断连同样结束 lease；
5. server 最多持有 15 秒，并在结束后保留 750ms 回波窗口。

capture gate 与传递 `FileTransferCommandRequest` 的 pipe 分离：前者表达生命周期，后者表达一次性数据，不共享协议状态。

## Windows Compatibility Detail

微软文档描述空选区时 `IFolderView2::GetSelection` 返回 `S_FALSE`。当前 Windows 桌面 view 的实测结果也可能是 `HRESULT_FROM_WIN32(ERROR_NOT_FOUND)`。ClipboardX 只有在同一个 view 的 `ItemCount(SVGIO_SELECTION)` 成功确认数量为 0 时，才把后者解释为空选区；否则返回 unavailable，不隐瞒 COM 故障。

## Regression Boundary

- 目录与 namespace 解耦：文件位于 capability/platform 目录，但继续使用现有 namespace。
- 普通 Explorer automation 的 HWND 匹配和 Win11 多标签兼容逻辑保持不变。
- 文件传输请求、目标 picker 与复制/移动执行层保持不变。
- capture gate 不使用 `PipeOptions.CurrentUserOnly`，而使用只授权当前 SID 的显式 ACL，以允许同一用户的提权主进程和普通权限 helper 通信。
