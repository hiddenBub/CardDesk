# 任务管理器卡片适配（R42，2026-12-28）

## 背景与限制

- 任务管理器 `Taskmgr.exe` 默认自动提权：实测 `Taskmgr` 为 `elevated=1 integrity=0x3000`，CardDesk 为 `elevated=0 integrity=0x2000`。
- UIPI 阻止中等权限进程操作高完整性窗口：此前 `Attach` 时 `SetWindowLongPtr` 不生效、`SetWindowPos` 报 `Position failed ... err=5`；旧审计因此把任务管理器记为 NOT_ADOPTED。
- 任务管理器是单实例：已有管理员实例运行时，再启动不会产生第二个可接管窗口。
- 本轮不提升 CardDesk 自身权限、不修改 UAC 设置；使用 Windows 兼容层 `__COMPAT_LAYER=RunAsInvoker` 由 CardDesk 启动任务管理器，使其以中等完整性运行后入卡。管理员专属操作（如以管理员身份结束系统进程/运行新任务）在该方式下可能受限；如果用户需要管理员权限的任务管理器，可关闭卡片中的实例后自行以管理员方式打开，CardDesk 不会尝试隐藏或接管它。

## 实现

1. **身份识别**：`AppCatalog.AddInstalledTarget` 识别名称为“任务管理器”/`Task Manager` 或 AppId 含 `5E8FC15D-96C5-8C7D-B1AF-2757B67E4C6D` 的目标，追加进程别名 `taskmgr`，启动路径改为 `%SystemRoot%\System32\Taskmgr.exe`；`AppCatalog.IsTaskManagerTarget` 供启动/状态逻辑使用。
2. **非提权启动**：`DeskController.TryLaunch` 对任务管理器设置环境变量 `__COMPAT_LAYER=RunAsInvoker` 并记录 `Launch: taskmgr compat=RunAsInvoker`；使用 `UseShellExecute=false` 直接启动。
3. **已有管理员实例处理**：启动前若发现 `Taskmgr` 进程为提权进程，写日志 `Launch: taskmgr elevated-instance-running; cannot embed`，返回 false 并显示状态“任务管理器正在以管理员权限运行，无法嵌入卡片；请先关闭它，再由 CardDesk 重新打开”；不尝试 Attach、不隐藏该窗口。缺失标签在底部状态追加“（管理员权限，无法嵌入）”。
4. **提权窗口保护**：`Native.IsProcessElevated`/`IsWindowElevated` 查询令牌提权标志；以下路径统一排除提权窗口：`FindTargetCandidate`、`ApplyConfigurationAsync` 的 hiddenCandidates/preferred-instance、`visibleOthers`（命中已绑定目标时记录 `ApplyConfig: skip-elevated-bound` 并跳过隐藏/停靠）、`AdoptPendingTargets`。

## 实机验证

环境：Windows 10 19045，150% DPI；CardDesk 安装版与 dist 一致。

| 用例 | 结果 | 证据 |
|---|---|---|
| 提权窗口识别 | PASS | 普通启动 `Taskmgr` 时 `Path` 不可读、`elevated=1 integrity=0x3000`；CardDesk `elevated=0 integrity=0x2000`。 |
| RunAsInvoker 启动 | PASS | 以 `__COMPAT_LAYER=RunAsInvoker` 启动后 Taskmgr `elevated=0 integrity=0x2000`，`Path=C:\WINDOWS\system32\Taskmgr.exe`，窗口 `TaskManagerWindow`。 |
| 从应用目录入 C1 卡片 | PASS | 命令 `catalogapp:任务管理器`（等价目录点击）日志：`Launch: taskmgr compat=RunAsInvoker`、`Launch: C:\WINDOWS\system32\Taskmgr.exe`、`Launch: pid=10496`、`Attach: hwnd=0xE7D063A class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`ApplyConfig: completed 应用已切换`；无 `Position failed`。窗口矩形 `28,108,555,965` 位于 C1 卡片区域；截图 `%TEMP%\carddesk-taskmgr-card.png` 显示 C1 卡片头部为 Task Manager/任务管理器、内容为任务管理器进程列表。 |
| 往返切换 | PASS | 切回 dsh：`ApplyConfig: park-old hwnd=0xE7D063A slot=0`，settings 恢复 `51B4C07C2406691D`；再次 `catalogapp:任务管理器`：复用 `0xE7D063A`，无重新 Launch、无 `Position failed`；再切回 dsh，最终 settings 仍为 `51B4C07C2406691D`。 |
| 已有管理员任务管理器边界 | PASS | 管理员 Taskmgr pid39676 运行时执行 `catalogapp:任务管理器`：日志 `ApplyConfig: handles=missing,...`、`Launch: taskmgr elevated-instance-running; cannot embed`、`ApplyConfig: skip-elevated-bound hwnd=0x33308BE class=TaskManagerWindow`、`completed`；无 `Attach`、无 `Position failed`，管理员窗口保持可见且进程未被关闭。关闭该管理员实例后由 CardDesk 重新打开：新 pid28236 为中等权限，`Attach: hwnd=0xB0EB6 class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`completed`，无 `Position failed`。 |
| 清理/基线 | PASS | 测试实例使用 WMI `Win32_Process.Terminate` 关闭（仅测试清理，不属于产品逻辑）；最终 CardDesk pid `12880`、EdgeGlide pid `31056`、Taskmgr pid `28236`（中等权限，C1 后台运行），settings SHA256 `51B4C07C2406691D`，C1 active=dsh，cards=3、page=0。 |

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`；安装版与 dist `CardDesk.dll` SHA256 均为 `8AEE20AB98E50B6F9AF8ED21364EF3A1BB79DF309D51402F7189041E1F1DA222`。

## 边界

- 任务管理器在卡片中为非提权实例；需要管理员权限的操作请另行以管理员方式打开（CardDesk 不会接管已有的管理员实例，也不会隐藏它）。
- 当前 C1 绑定仍含历史误匹配产生的 Task Scheduler 测试键（来自 R39 之前）；本轮未改动用户绑定。任务管理器已在 C1 绑定中并保持后台运行，可随时从应用目录/工作台切回。
