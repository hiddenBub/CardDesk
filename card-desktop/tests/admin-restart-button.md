# “立即以管理员身份重启”按钮（R45，2026-12-28）

## 功能

- 设置窗口“启动方式”区新增按钮“立即以管理员身份重启”，位于“以管理员身份启动”复选框右侧；若当前已经以管理员身份运行，按钮禁用并显示“当前已以管理员身份运行”。
- 点击按钮：自动勾选“以管理员身份启动” → 保存当前设置（`RunAsAdministrator=true`） → 关闭设置窗口；DeskController 在设置应用完成后调用 `RestartAsAdministrator()`。
- `RestartAsAdministrator()` 使用 `Process.Start` + `UseShellExecute=true` + `Verb=runas` 启动 `CardDesk.exe --elevated-takeover`：
  - 成功获取 UAC 同意：记录 `AdminRestart: requesting elevated relaunch`、`AdminRestart: elevated pid=...; exiting current instance`，调用 `RequestExit()` 走完整退出清理（恢复窗口/停靠、保存设置、关闭托盘）；新管理员实例在 `Program.Main` 中识别 `--elevated-takeover`，最多等待 15 秒获取单实例互斥量后启动。
  - 取消 UAC（Win32 错误 1223）：记录 `AdminRestart: elevation failed/cancelled err=1223 ...`，当前普通实例继续运行，底部状态提示“已取消管理员启动，当前继续普通运行；下次启动会再次请求 UAC”；设置保留 `RunAsAdministrator=true`（下次启动仍会请求 UAC）。
- 普通启动时 `Program.Main` 读取 `RunAsAdministrator=true` 并请求 UAC 的逻辑保持不变；UAC 取消回退普通启动。

## 实测

- 部署构建：Release 0 警告 0 错误；规则测试 `45 passed, 0 failed`；安装版与 dist `CardDesk.dll` SHA256 均为 `A669D668C3DFCD19DC543D21ADC04B4BB749D92F303C520FAEC7B234075A0F6A`。
- 设置界面：真实滚动并截图确认“启动方式”区显示已勾选的“以管理员身份启动”、右侧“立即以管理员身份重启”按钮及更新后的说明文字“保存后下次启动生效：开启会弹 UAC 请求管理员权限，可直接接管管理员任务管理器；关闭则普通启动。开机自启同样遵循。需要立即生效可点‘立即以管理员身份重启’。”
- UAC 取消回退（普通启动触发）：测试重启时用户已将 `RunAsAdministrator` 保存为 true（settings 哈希 `1292E614AFEE7F36`，日志 20:59:06 `Settings: applied RunAsAdministrator=True`）；新构建启动时日志 `Main: requesting elevated relaunch (RunAsAdministrator=true)`，UAC 被取消后记录 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`、`Main: starting`，随后正常启动完成（`ApplyConfig: completed 车机桌面已就绪`）。CardDesk 以普通权限继续运行，未留下第二实例。
- 最终状态：CardDesk pid `29604`、EdgeGlide pid `28324`、Taskmgr pid `28236`（中等权限，C1 后台），均 Responding；settings 哈希 `1292E614AFEE7F36`，`RunAsAdministrator=True`，cards=3、page=0，C1 active=dsh。

## 未在自动化中完成的部分

- 自动化无法点击 Windows UAC 安全桌面弹窗。本轮**未实际点击**“立即以管理员身份重启”按钮并完成 UAC 同意；已验证按钮 UI、设置保存逻辑、普通启动的 `runas` UAC 取消回退以及 `--elevated-takeover` 互斥等待代码。点击按钮 → UAC 同意 → 旧实例退出 → 管理员新实例接管 的完整路径需用户手动点击 UAC 验证。
- 当前用户设置 `RunAsAdministrator=True` 保留（用户在 20:59 保存），因此下次普通启动仍会请求 UAC；如不需要可在设置中取消勾选并保存，或点击新的“立即以管理员身份重启”按钮验证管理员模式。
+
+## 后续实机确认（21:08）
+
+用户随后实际点击了“立即以管理员身份重启”按钮并在 UAC 弹窗点“是”，日志记录：`21:08:15.145 Controller: Exit`、`21:08:15.164 EdgeGlide: stopped`、`21:08:15.272 Main: RunAsAdministrator=true; already elevated`、`21:08:15.283 Main: elevated-takeover requested; waiting for previous instance to exit`、`21:08:15.484 Main: starting`、`21:08:18.938 EdgeGlide: started pid=40456`、`21:08:19.038 ApplyConfig: completed 车机桌面已就绪`。按钮 → UAC 同意 → 旧实例退出 → 管理员新实例互斥接管的完整路径已实机验证通过。随后部署 R46 新构建时用户再次确认 UAC，管理员实例启动为 CardDesk pid `20620`、EdgeGlide pid `35348`。
