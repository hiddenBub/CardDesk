# 配置“以管理员身份启动”选项（R43，2026-12-28）

## 功能

- 设置窗口新增“启动方式”区：复选框“以管理员身份启动”，说明文字：
  > 保存后下次启动生效：开启会弹出 UAC 请求管理员权限，可直接接管管理员权限的任务管理器；关闭则普通启动。开机自启也会遵循此选项。
- `DeskSettings.RunAsAdministrator`（默认 `false`，随 `Clone/Normalize` 保留）；保存后写入 `settings.json`。
- `Program.Main` 普通启动前读取该开关：
  1. 已有 CardDesk 实例时直接记录 `Main: another instance already running; exiting` 并退出，不弹 UAC、不产生第二实例；
  2. 开关开启且当前未提权时，用 `ProcessStartInfo` + `UseShellExecute=true` + `Verb=runas` 重新拉起自身，记录 `Main: requesting elevated relaunch` / `Main: elevated instance launched pid=...; exiting current instance` 后退出当前进程；
  3. 用户取消 UAC 或提权失败时记录 `Main: elevation cancelled/failed ...; continuing non-elevated` 并回退普通启动；
  4. 已是管理员启动时记录 `Main: RunAsAdministrator=true; already elevated` 并继续；
  5. `--command`/`--exit` 等辅助命令在提权逻辑之前处理，不触发 UAC。
- 管理员模式下的任务管理器：权限过滤改为比较“窗口是否高于自身权限”（`Native.IsWindowAboveSelfPrivilege`/`IsProcessAboveSelfPrivilege`）；管理员 CardDesk 不再过滤同级管理员窗口。`TryLaunch` 对任务管理器在管理员模式下不注入 `RunAsInvoker`，直接启动/接管管理员任务管理器；普通中等权限模式保持 R42 的 `RunAsInvoker` 与管理员实例保护行为。

## 实测

环境：Windows 10 19045，150% DPI；UAC 开启（`EnableLUA=1`、`ConsentPromptBehaviorAdmin=5`、`PromptOnSecureDesktop=1`）。

| 用例 | 结果 | 证据 |
|---|---|---|
| 设置界面 | PASS | 通过 `--command settings` 打开设置窗口，真实鼠标滚轮滚动到“启动方式”区，截图确认复选框“以管理员身份启动”及上述说明；底部“保存并应用”可见。 |
| 保存开启 | PASS | 真实点击复选框与“保存并应用”，`RunAsAdministrator=True`，settings 哈希 `1292E614AFEE7F36`，日志 `Settings: dialog closed accepted=True`、`Settings: applied RunAsAdministrator=True`；CardDesk 仍为原实例（当前会话不立即重启）。 |
| 开启后已有实例再次启动 | PASS | 开关为 true 时启动第二个 `CardDesk.exe`（pid19388）：立即退出，CardDesk 进程数仍为 1；日志 `Main: another instance already running; exiting`；未出现 UAC，settings 哈希保持 `1292E614AFEE7F36`。 |
| 关闭并恢复普通启动 | PASS | 重新打开设置滚动到同一区域，取消勾选并保存：`RunAsAdministrator=False`，settings 哈希恢复 `045F217D1F82D208`，日志 `Settings: applied RunAsAdministrator=False`。 |
| 普通模式任务管理器回归 | PASS | `catalogapp:任务管理器`：`ApplyConfig: handles=0xB0EB6,...`、`Attach: hwnd=0xB0EB6 class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`park-old 0x404AE`、`completed`，无 `Position failed`；`recentapp:dsh` 切回后 settings 保持 `045F217D1F82D208`、`RunAsAdministrator=False`、C1 active=dsh。 |

构建：Release 0 警告 0 错误；规则测试 `45 passed, 0 failed`；安装版与 dist `CardDesk.dll` SHA256 均为 `7B2602CB81AEC67840FFFC662DC524C1EB4A1BA9B0DD2CA6B14F0DFBE690B0B3`。

最终状态：CardDesk pid `39292`、EdgeGlide pid `37492`、Taskmgr pid `28236`（中等权限、C1 后台）；settings 哈希 `045F217D1F82D208`，`RunAsAdministrator=False`，cards=3、page=0，C1 active=dsh。

## 未在自动化中完成的部分

- **实际管理员启动**：开启开关后，若当前没有运行中的 CardDesk，启动会进入 Windows UAC 安全桌面等待用户确认；本轮自动化未点击 UAC 对话框，因此“确认 UAC → 新管理员进程接管 → 管理员任务管理器直接入卡”尚未实机验证。已实机验证的是设置读取（开关 true 时重复启动分支）、无实例时的代码路径已实现、取消 UAC 的回退逻辑已实现、普通模式与任务管理器回归通过。
- 开启该选项后，`HKCU\...\Run` 开机自启也会遵循该设置；登录时可能出现 UAC 确认，这是选项说明中已提示的行为。
