# 里程碑 1：可靠性生命周期、崩溃恢复与日志治理

## 统一关闭事务
- 抽出 `AttemptCloseAppInstancesAsync`：对同一应用身份的全部存活实例统一发 `WM_CLOSE`，等待退出；超时后仅在“只剩隐藏/最小化（托盘驻留）”时按宽限期强制结束，共享系统宿主（explorer/ApplicationFrameHost 等）只等不杀；任何可见的保存对话框都会保留并报告失败。
- 卡片头部关闭、`closeapp` 命令（`CloseSelectedApp`）与工作台删除全部走同一事务：成功才移除绑定/历史；失败保留绑定并提示。
- 关闭整张卡片（`cardclose` / `RemoveCardAt`）改为 `RemoveCardTransactionAsync`：依次关闭卡内所有绑定应用，全部确认退出后才移动卡片槽位；任一应用超时则保留卡片和绑定。原“立即移除跟踪再异步发送关闭”的 `CloseOtherBoundApps` 路径已删除。

## 崩溃/强杀恢复
- 新增 `RecoveryService` + `%LOCALAPPDATA%\CardDesk\recovery.json`：记录当前 CardDesk 进程创建/接管过的每个窗口的原始样式、原始放置和进程 ID，以及任务栏隐藏标记。
- 快照在窗口首次接管/遗忘后标脏，在启动、每秒主循环与配置应用完成时落盘（仅脏时写）。正常退出在 `RestoreEverything` 末尾删除快照；崩溃或强杀则保留。
- 下次启动（或执行 `CardDesk.exe --restore-recovery`）时，若快照所属进程已不是存活的 CardDesk，则按原始样式/位置恢复仍存活且 PID 匹配的窗口，清除被旧卡片裁剪留下的窗口区域，并恢复任务栏；随后才进入本次正常启动。PID 不匹配（句柄被复用）的窗口会被跳过，不会误改其他进程。
- 在正常退出后，`--restore-recovery` 无事可做；当快照所属 CardDesk 仍在运行时不会强制恢复。

## 日志治理
- `AppLog` 增加级别：`[INFO]` / `[WARN]` / `[ERROR]` / `[DEBUG]`。`DEBUG` 仅在 `CARDDESK_LOG_LEVEL=debug` 时输出。
- 日志达到 4MB 时滚动归档为 `carddesk.log.1..3`，最多保留 3 份；写入全程加锁，日志故障不影响外壳运行。
- 桌宠逐帧状态不再逐帧写日志：只在状态切换时写 `DesktopPet: state=...`，帧变化降为 DEBUG。此前日志曾增长到约 35MB。

## 验证
- 构建：0 警告、0 错误；规则测试 58/58 通过（新增恢复快照放置/JSON 往返断言）。
- 正常退出：日志出现 `Controller: Exit`→`Taskbar restored`→`DeskWindow: Closed`→`Main: disposed`；`recovery.json` 被删除，任务栏可见。
- 受控崩溃测试：对运行中的 CardDesk 强制结束（模拟卡死/崩溃）再启动，日志输出 `Recover: restored hwnd=...` 共 7 个窗口、失败 0、跳过 0、任务栏已恢复；`Main: startup recovery ...` 随后重新完成接管。新实例重新生成 `recovery.json`（7 个窗口）。
- 现场触发：2026-12-30 09:25 CardDesk 曾因界面无响应卡死；本次修复后如再发生同类卡死，重启时可自动恢复被改写的窗口样式/位置与任务栏。
