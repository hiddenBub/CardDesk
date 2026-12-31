# CardDesk 测试结果

> 证据说明（2026-12-27）：以下为历史轮次执行记录，不覆盖之后源码的未验收改动。当前实现状态、关闭/原生顶部栏/恢复缺口及新验收矩阵以 [docs/README.md](../docs/README.md) 为权威。

执行环境：Windows 10 19045，150% DPI；应用安装于 LocalAppData，数据目录 %LOCALAPPDATA%\CardDesk。桌面可能自动锁屏，锁屏期间不做 UI 输入测试。

## 2026-12-28 R49：工作台角标改为纯红点（无数字）

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `E0F066E32206922B94493A80E1F34473C73AEE5F778EC5E3B3A1B18F6DC5258F`。最终状态：CardDesk pid `34868`（管理员）、EdgeGlide pid `17720`、Taskmgr pid `28236`、helper `powershell` pid `5828`；settings 哈希 `1292E614AFEE7F36`、`RunAsAdministrator=True`。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 数字角标改为纯红点 | PASS | 本地微信 AUMID 测试 Toast：日志 `Notification: new kind=WeChat source=微信 titleLength=13`、`RecentApps: ...微信[...]x1:notify1`；底部截图显示微信图标右上角红色圆点且无数字；消息栏显示 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`。 |
| 清理/恢复 | PASS | 移除测试 Toast 后活动通知数回 3、RecentApps 不再带 `:notify1`、红点消失；`clearmessages` 后消息栏恢复“暂无消息”。 |

限制与 R48 相同：红点表示存在活动 Toast 通知，不等同软件内真实未读会话数；需要通知访问权限；仅以本地微信 AUMID Toast 验证，未收到真实微信/企微/钉钉消息。详见 [通知接入报告](notification-integration.md)。

## 2026-12-28 R48：Windows Toast 消息接入（消息栏 + 工作台角标）

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `41F90605C71F9E71726FFB2789C5853747657085FA1EE355EE41193622B4BCB5`。最终状态：CardDesk pid `2580`（管理员）、EdgeGlide pid `11592`、Taskmgr pid `28236`、通知 helper `powershell` pid `10136`；settings 哈希 `1292E614AFEE7F36`、`RunAsAdministrator=True`，cards=3、page=0，C1 active=dsh。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 通知 helper 启动/权限 | PASS | 日志 `Notification: helper started pid=10136`、`Notification: status=Allowed active=4`；helper 进程运行中。 |
| 本地 WeChat AUMID Toast 捕获 | PASS | 以微信 AUMID 生成测试 Toast（本地模拟，不给联系人发消息）：活动通知 4→5；日志 `Notification: new kind=WeChat source=微信 titleLength=...`、`RecentApps: ...微信[...]x1:notify1`。 |
| 消息栏 + 工作台角标 | PASS | 物理分辨率底部截图显示微信图标右上角橙色角标 `1`、消息栏 `1 条未读 · CardDesk test notification： Local mock WeChat notification`；带 UTF-8 BOM 测试脚本的中文 Toast 显示为 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`（无乱码）。 |
| 清理 | PASS | `ToastNotificationManager.History.Remove` 后活动通知数回 4、RecentApps 不含 `:notify1`；`--command clearmessages` 后消息栏恢复“暂无消息”，微信角标消失。 |

说明：首次中文乱码来自测试 Toast 临时脚本无 BOM 被 PS5 按 ANSI 读取，带 BOM 后正常；CardDesk 内嵌 helper 脚本为 ASCII、JSON UTF-8，C# 按 UTF-8 解析。限制：计数为当前活动 Toast 数量而非软件内部真实未读会话数；仅以本地 Toast 验证 WeChat 映射，未收到真实微信/企微/钉钉消息；helper 退出清理通过父 PID 检查 + Dispose Kill 实现，测试结束时保持应用运行，未单独观察退出后 helper 消失。详见 [通知接入报告](notification-integration.md)。

## 2026-12-28 R46：橙色复选框/单选框全局样式

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `F4A582935DD841D7777594F571D91FA31519716D8EF646573A76E30B360A3560`。最终状态：CardDesk pid `20620`、EdgeGlide pid `35348`（管理员），Taskmgr pid `28236`；settings 哈希 `1292E614AFEE7F36`、`RunAsAdministrator=True`，cards=3、page=0，C1 active=dsh。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 模板解析 | PASS | Windows PowerShell `-Sta` 下 WPF `XamlReader.Parse` 解析 `CheckBoxTemplateXaml`/`RadioButtonTemplateXaml` 均为 `ControlTemplate`，目标类型分别为 CheckBox/RadioButton。 |
| 全局样式接入 | PASS | `Program.Main` 在 `Application` 创建后调用 `UiTheme.Apply(app)`；检查源码所有 CheckBox 仅位于 SettingsWindow 且无本地 Style 覆盖；RadioButton 当前无实例但全局样式已注册。 |
| 实机界面（可见部分） | PASS | 设置窗口截图显示顶部状态监控 4 个已勾选“显示”复选框均为橙色填充 + 白色对勾；CardDesk 为管理员进程，普通权限自动化的滚轮/点击被 UIPI 拦截，无法自动滚动到下方；下方控件使用同一隐式样式。当前无 RadioButton 实例，未做实机视觉验证。 |
| R45 管理员重启全链路 | PASS（用户实机） | 用户点击“立即以管理员身份重启”并同意 UAC：日志 `21:08:15.145 Controller: Exit`、`21:08:15.272 Main: RunAsAdministrator=true; already elevated`、`21:08:15.283 Main: elevated-takeover requested`、`21:08:15.484 Main: starting`、`21:08:18.938 EdgeGlide: started pid=40456`、`21:08:19.038 ApplyConfig: completed 车机桌面已就绪`；随后新构建再次 UAC 确认启动为管理员 pid20620。 |

最终 CardDesk pid `20620`、EdgeGlide `35348`、Taskmgr `28236`。详见 [橙色控件样式报告](orange-toggle-style.md)。

## 2026-12-28 R45：“立即以管理员身份重启”按钮

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `A669D668C3DFCD19DC543D21ADC04B4BB749D92F303C520FAEC7B234075A0F6A`。最终状态：CardDesk pid `29604`、EdgeGlide pid `28324`、Taskmgr pid `28236`（中等权限、C1 后台），均 Responding；settings 哈希 `1292E614AFEE7F36`，`RunAsAdministrator=True`，cards=3、page=0，C1 active=dsh。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 设置界面按钮 + 说明 | PASS | 真实滚轮滚动到“启动方式”区并截图：已勾选“以管理员身份启动”，右侧显示“立即以管理员身份重启”按钮；说明文字更新包含“需要立即生效可点‘立即以管理员身份重启’”；底部“保存并应用”可见。 |
| 普通启动 UAC 取消回退 | PASS | 用户设置 `RunAsAdministrator=True`（settings `1292E614AFEE7F36`）后新构建启动：日志 `Main: requesting elevated relaunch (RunAsAdministrator=true)`；用户取消 UAC 后 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`、`Main: starting`；随后 `ApplyConfig: completed 车机桌面已就绪`，CardDesk 以普通实例正常启动，未产生第二实例。 |
| 单实例互斥等待代码 | PASS（用户实机） | 用户随后点击“立即以管理员身份重启”并同意 UAC：21:08:15 日志 `Controller: Exit`、`Main: RunAsAdministrator=true; already elevated`、`Main: elevated-takeover requested; waiting for previous instance to exit`、`Main: starting`、`EdgeGlide: started pid=40456`、`ApplyConfig: completed 车机桌面已就绪`。旧实例退出、管理员新实例通过互斥等待接管成功。 |

最终 CardDesk pid `29604`、EdgeGlide `28324`、Taskmgr `28236`；settings 保留 `RunAsAdministrator=True`（用户 20:59 保存），下次启动会再次请求 UAC。详见 [管理员重启按钮报告](admin-restart-button.md)。

## 2026-12-28 R44：第七批应用审计（VS Code、Logi Options+、Grok Build）

环境：R43 构建运行中，CardDesk pid `39292`、EdgeGlide pid `37492`、Taskmgr pid `28236`；settings 基线/最终 SHA256 `045F217D1F82D208`，`RunAsAdministrator=False`，cards=3、page=0，C1 active=dsh。使用全满卡片探测页 runner，每项结束恢复基线。

| 应用 | 结果 | 证据摘要 |
|---|---|---|
| Visual Studio Code | ADOPTED | `Chrome_WidgetWin_1`，进程 `Code`，score=960，elapsed=1360ms，customChrome=True、cropTitlebar=True、fitClient=True；关闭后本批新启动的 Code pid 29112 残留由 runner 结束 |
| Logi Options+ | ADOPTED | `Chrome_WidgetWin_1`，进程 `logioptionsplus`，score=960，elapsed=2385ms，customChrome=True、cropTitlebar=True、fitClient=True |
| Grok Build | ADOPTED | AppId `Anysphere.Cursor`、`Chrome_WidgetWin_1`，进程 `Cursor`，title Grok Build，score=960，elapsed=2594ms，customChrome=True、cropTitlebar=True、fitClient=True |

结果：**3 ADOPTED / 0 NOT_ADOPTED**；settings 恢复 `045F217D1F82D208`，无 Batch7 进程残留。累计审计 71/124（62 ADOPTED / 9 NOT_ADOPTED）；剩余 53 行含 CardDesk 自身（已过滤）与用户正在用的 Git Bash（跳过），约 51 个可继续，多为系统管理/安全/远程/隐私/正在运行应用，未在无人值守批处理中启动。详见 [batch7 报告](adopt-audit-batch7.md)。

## 2026-12-28 R43：配置“以管理员身份启动”选项

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `7B2602CB81AEC67840FFFC662DC524C1EB4A1BA9B0DD2CA6B14F0DFBE690B0B3`。最终状态：CardDesk pid `39292`、EdgeGlide pid `37492`、Taskmgr pid `28236`（中等权限、C1 后台），均 Responding；settings 哈希 `045F217D1F82D208`，`RunAsAdministrator=False`，cards=3、page=0，C1 active=dsh。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 设置界面新增选项 + 说明 | PASS | `--command settings` 打开设置，真实鼠标滚轮滚动到“启动方式”区并截图核对：复选框“以管理员身份启动”及说明“保存后下次启动生效：开启会弹出 UAC 请求管理员权限，可直接接管管理员权限的任务管理器；关闭则普通启动。开机自启也会遵循此选项。”；底部“保存并应用”可见。 |
| 保存开启 | PASS | 真实点击复选框与“保存并应用”：`RunAsAdministrator=True`，settings 哈希 `1292E614AFEE7F36`；日志 `Settings: dialog closed accepted=True`、`Settings: applied RunAsAdministrator=True`。当前实例不立即重启。 |
| 开启后重复启动不弹 UAC | PASS | 开关为 true 时启动第二个 `CardDesk.exe`（pid19388）：立即退出，CardDesk 进程数保持 1；日志 `Main: another instance already running; exiting`；未出现 UAC，settings 哈希保持 `1292E614AFEE7F36`。 |
| 保存关闭 + 恢复普通启动 | PASS | 重新打开设置，滚轮滚动后取消勾选并保存：`RunAsAdministrator=False`，settings 哈希恢复 `045F217D1F82D208`，日志 `Settings: applied RunAsAdministrator=False`。 |
| 普通模式任务管理器回归 | PASS | `catalogapp:任务管理器`：`Attach: hwnd=0xB0EB6 class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`park-old 0x404AE`、`completed`，无 `Position failed`；`recentapp:dsh` 切回后 settings 保持 `045F217D1F82D208`、C1 active=dsh。 |

未自动化：开启开关且无运行实例时的 UAC 提权弹窗、管理员 CardDesk 实际接管管理员任务管理器，需要用户点击 UAC 后验证；代码已实现 `runas` 自提权、已有实例先退出、UAC 取消回退普通启动和权限自适应逻辑。详见 [管理员启动配置报告](admin-startup-option.md)。

## 2026-12-28 R42：任务管理器适配（RunAsInvoker 入卡与提权窗口保护）

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `8AEE20AB98E50B6F9AF8ED21364EF3A1BB79DF309D51402F7189041E1F1DA222`。最终状态：CardDesk pid `12880`、EdgeGlide pid `31056`、Taskmgr pid `28236`（中等权限、C1 后台运行），均 Responding；settings SHA256 `51B4C07C2406691D`，cards=3、page=0，C1 active=dsh。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 确认权限边界 | PASS | 普通启动 `Taskmgr` 时 `Path` 不可读、`elevated=1 integrity=0x3000`；CardDesk `elevated=0 integrity=0x2000`；旧 `Position failed ... err=5` 与此一致。 |
| RunAsInvoker 中等权限启动并入 C1 | PASS | `catalogapp:任务管理器`（等价应用目录点击）日志 `Launch: taskmgr compat=RunAsInvoker`、`Launch: C:\WINDOWS\system32\Taskmgr.exe`、`Launch: pid=10496`、`Attach: hwnd=0xE7D063A class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`ApplyConfig: completed 应用已切换`，无 `Position failed`；Taskmgr `Path` 可读（中等权限），窗口矩形 `28,108,555,965` 在 C1 卡片区域；截图 `%TEMP%\carddesk-taskmgr-card.png` 显示 C1 头部 Task Manager/任务管理器与任务管理器内容。 |
| 往返切换与复用 | PASS | dsh→Task Manager→dsh→Task Manager：第二次切换到 Task Manager 复用 `0xE7D063A`，无重新 Launch、无 `Position failed`；切回 dsh 后 settings 恢复 `51B4C07C2406691D`，Task Manager 保持后台运行。 |
| 已有管理员权限 Taskmgr 边界 | PASS | 管理员 Taskmgr pid39676 运行时执行 `catalogapp:任务管理器`：日志 `ApplyConfig: handles=missing,...`、`Launch: taskmgr elevated-instance-running; cannot embed`、`ApplyConfig: skip-elevated-bound hwnd=0x33308BE class=TaskManagerWindow`、`completed`；**无 Attach、无 Position failed**，管理员窗口保持原样、未被隐藏/关闭。关闭该管理员实例后由 CardDesk 重新打开：新 pid28236 中等权限，`Attach: hwnd=0xB0EB6 class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000`、`completed`，无 `Position failed`；最终 settings `51B4C07C2406691D`。 |

限制：卡片内任务管理器通过 `__COMPAT_LAYER=RunAsInvoker` 以中等权限运行，管理员专属操作受限；已有管理员实例不接管/不隐藏，需要先关闭后由 CardDesk 重新打开。任务管理器为单实例。测试实例用 WMI `Win32_Process.Terminate` 清理（仅测试清理）。详见 [任务管理器适配报告](task-manager-adaptation.md)。

本适配后累计审计 68 个应用：**59 ADOPTED / 9 NOT_ADOPTED**（任务管理器由历史 NOT_ADOPTED 变为 ADOPTED）。

## 2026-12-28 R41：NVIDIA Control Panel 别名适配与 batch5/6 审计

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `F2B6E569CC08ED7493A41DBD4AD4821B82E5ACAED208D67A22FC13290FF23417`。最终状态：CardDesk pid `35388`、EdgeGlide pid `37732`，均 Responding；settings SHA256 `D9CFC047BDC6EB46`，cards=3、page=0。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| NVIDIA Control Panel 适配 | PASS | 修复前 batch3：入口 `NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel` 实际窗口 `nvcplui` `#32770`，score=0、NOT_ADOPTED。`AddInstalledTarget` 增加 `nvcplui` 别名后部署 `F2B6E569...`，batch5b 复测 `ADOPTED`：`#32770`、process `nvcplui`、hwnd `0x1B10BC`、score=900、elapsed=341ms、customChrome=True、crop=False、fit=False；`cardclose:3` 后 `RecentDelete: completed`（0.39s），settings 回到基线 `D9CFC047BDC6EB46`。 |
| batch5 10 应用 | PASS 流程；9 ADOPTED / 1 NOT_ADOPTED | 控制面板、企业微信、Access、PowerPoint、Publisher、Outlook (classic)、OneNote、Yuanbao、Phone Link 接管；“运行”（RunDialog）20s 候选为空。Outlook classic 接管到 `MsoSplash` 加载窗口（非最终主窗口）；PowerPoint、Publisher、Outlook 残留的新进程由 runner 兜底结束。详见 [batch5 报告](adopt-audit-batch5.md)。 |
| batch6 5 应用 | PASS 流程；4 ADOPTED / 1 NOT_ADOPTED | 迅雷、WPS Office、远程桌面连接、Cortana 接管；Outlook (UWP) 20s 候选为空。详见 [batch6 报告](adopt-audit-batch6.md)。 |

本轮累计：batch1 20（17/3）、batch2 12（8/4）、batch3 11（NVIDIA 修复后 10/1）、batch4 10（10/0）、batch5 10（9/1）、batch6 5（4/1）→ **68 个唯一应用已审计，58 ADOPTED / 10 NOT_ADOPTED**。静态表 124 行剩余 56 行，其中 CardDesk 自身已过滤、Git Bash 因用户正在使用 2026-12-27 启动的 mintty/bash 而跳过，约 54 个可继续审计（余下多为系统管理/安全/远程/隐私工具，需逐项评估）。

限制：Windows Media Player 仅接管首启 `setup_wm` 对话框，Outlook (classic) 仅接管 `MsoSplash` 加载窗口，最终主窗口尚未验证；NVIDIA Control Panel 与远程桌面连接本身是 `#32770` 对话框；Outlook (UWP) 与“运行”候选为空。以上不强行扩大适配范围。

## 2026-12-28 R40：UWP 共享宿主关闭宽限、陈旧命令修复与 batch2–4 审计

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `3CA88932373E2A6EF548A86A40D239758176AC2A9BADE66B3A2D1CD4AE71B497`。最终状态：CardDesk pid `35860`、EdgeGlide pid `35976`，均 Responding；settings SHA256 `D9CFC047BDC6EB46`，cards=3、page=0。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| UWP 共享宿主关闭超时 | PASS（补丁后复测） | 首轮关闭 Weather：18:42:12 发出 `request-close`，8s 超时后日志 `force-kill skipped shared system process pid=13116 name=ApplicationFrameHost`、`failed ... reason=timeout-remaining=1`；Weather 窗口在失败后约 1.8s（RecentApps 不再含 Weather）自行消失，09:45:06 再次 `cardclose:3` 时 handles=0 并完成清理。R40 增加共享宿主专属 6s 宽限 `SharedHostCloseGraceMs`，仍不杀 `ApplicationFrameHost`/explorer 等共享宿主；补测 label `Weather`（Start Menu 已由“天气”改为 `Weather`）于 18:40:30 发出关闭、18:40:37.817 完成，约 7.5s，未再次触发 8s 超时；6s 宽限分支本次未直接命中。 |
| 无实例时不留下陈旧命令 | PASS | 背景：部署脚本重复执行 `--exit` 时，无实例也会写 `command.txt`；新实例 18:35:41 启动后于 18:35:46 读到陈旧 `exit` 自动退出（`Controller: Exit`）。修复：`WriteCommand` 先检查 `Local\CardDesk.Desktop.Singleton` 是否存在，无实例不写（`--command` 返回 1、`--exit` no-op）；新实例取得互斥量后清理启动前遗留的 `command.txt`。验证：运行中 `--exit` 后 CardDesk=0、EdgeGlide=0 且无 `command.txt`；无实例时重复 `--exit` 与 `--command reset` 后均无 `command.txt`；随后新启动实例保持运行超过 10s（pid 35860、EdgeGlide 35976），未再被自动退出。 |
| 全满卡片探测页 runner | PASS | 新增 `tests/carddesk-adopt-batch-full.ps1`：基线三张卡全满时 `PlaceNewApp` 新建第二页 slot 3，`adoptcheck` → `cardclose:3` → 校验 cards 基线完全恢复；清理失败自动重试一次；只对 `ADOPTED` 且非共享宿主的新进程兜底结束。batch2/3/4 每项后 settings 均恢复 `D9CFC047BDC6EB46`（batch3 中断后亦恢复），应用保持运行。 |
| batch2 12 应用 | PASS 流程；8 ADOPTED / 4 NOT_ADOPTED | Weather、Calendar、Maps、Media Player、Movies & TV、Microsoft Store、Office 语言首选项、Git CMD 接管；屏幕键盘、ODBC 32/64 位、Math Input Panel 未接管。Math Input Panel 候选出现无关新进程 `olk`（Outlook），runner 已改为不清理 NOT_ADOPTED 候选 pid。详见 [batch2 报告](adopt-audit-batch2.md)。 |
| batch3 11 应用 | PASS 流程；9 ADOPTED / 2 NOT_ADOPTED | 网易有道翻译、Apipost、Dolby Atmos、Mail、Tips、Snip & Sketch、Sticky Notes (new)、Windows Media Player（首启 setup_wm 对话框）、Windows PowerShell (x86) 接管；大黄蜂云课堂播放器、NVIDIA Control Panel（实际窗口 nvcplui score=0）未接管。Git Bash 已有用户 mintty/bash（2026-12-27 启动），跳过不关闭；批处理在 11 项后以 `0xC000013A` 中断，日志无 Git Bash AdoptCheck，settings 与应用状态正常。详见 [batch3 报告](adopt-audit-batch3.md)。 |
| batch4 10 应用 | PASS；10 ADOPTED | 命令提示符、Windows PowerShell ISE、(x86)、Windows 传真和扫描、豆包、Copilot、Skype、Xbox Console Companion、Excel、Word 全部接管；Copilot/Excel/Word 窗口关闭后本批新启动进程仍存活，由 runner 仅清理本批新进程。详见 [batch4 报告](adopt-audit-batch4.md)。 |

累计：第一批 20 + batch2 12 + batch3 11 + batch4 10 = **53 个应用已审计**（44 ADOPTED / 9 NOT_ADOPTED）；静态表 124 行剩余 71 行，其中 CardDesk 自身已过滤，Git Bash 因用户正在使用而跳过，约 69 个可继续审计。

## 2026-12-28 R39：CardDesk 自过滤、单实例、EdgeGlide 接管与异常退出排查

部署：Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`。安装版与 `dist/CardDesk.dll` SHA256 均为 `77D254C304DC81710CFACCE259C0A6433BACC9C47470A455200CE3C8DD8EF1BB`；`EdgeGlide.dll`、`EdgeGlide.exe`、`System.Management.dll` 安装版与 dist 哈希一致。最终状态：CardDesk pid `38492`、EdgeGlide pid `6372`，均 Responding；settings SHA256 `2AF49974FB7BF57E`，cards=3、page=0（C1=dsh 绑定 dsh+任务管理器+任务计划程序测试键，C2=clash 绑定 edge,clash,terminal，C3=此电脑 绑定 微信,此电脑,画图）。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 应用目录/工作台不显示 CardDesk 自身 | PASS | 启动日志 `AppCatalog: raw=124 filtered=123`（原 124 含“车机桌面”）；`InstalledAppService.GetAll`、`AppCatalog.Get/GetAllTargets/AddInstalledTarget`、`NormalizeDuplicateIdentityBindings` 均过滤自身；工作台 `RecentApps` 仅 dsh/edge/clash/此电脑/Settings/微信，无 CardDesk/车机桌面。 |
| 重复启动不创建第二实例 | PASS | 手动再次启动安装目录 `CardDesk.exe` 后 CardDesk 进程数仍为 1，日志新增 `Main: another instance already running; exiting`；`Program.Main` 使用已有 `Local\CardDesk.Desktop.Singleton` 互斥量，重复启动写日志后返回。 |
| EdgeGlide 孤儿接管与退出结束 | PASS | 重启前旧 helper pid `18704` 残留；新实例日志 `EdgeGlide: adopted existing pid=18704`；`--exit` 后 CardDesk=0、EdgeGlide=0，日志 `Controller: Exit`→`EdgeGlide: stopped`→`Main: disposed`。干净重拷后重新启动：`EdgeGlide: started pid=6372`，CardDesk pid `38492`。 |
| Resolver token 误匹配修复 | PASS | 日志显示 Task Manager 目标未解析、窗口受权限保护（`Position failed hwnd=0x760D4A ... err=5`）；`Task Scheduler` 曾因 token `task` 前缀匹配 `taskmgr` 被错误显示/绑定。已将 token 前缀回退限定为 token 长度 ≥5（或完整相等），Task Scheduler 不再匹配 Taskmgr；任务管理器保持 R31 `NOT_ADOPTED`，不强行适配（用户确认“没有适配那就对了”）。 |
| 异常退出排查 | 已恢复，原因待定 | 日志止于 07:01:34，无 `DispatcherUnhandledException`、`AppDomainUnhandledException`、`Main fatal`、`Controller: Exit` 或 `Main: disposed`；Windows 应用事件 07:14:21 `Application Hang`（ID 1002，`CardDesk.exe`，PID `4280`，`Hang type: Cross-thread`），WER `AppHangB1`。09:03 启动旧安装版恢复使用，随后部署 R39 并重启；未拿到 dump，UI 线程具体阻塞点未能确定；R39 运行期间未复现，继续观察。 |

本增量未重新执行剩余 104 个应用的动态审计；第一批 20 个结果见 [adopt-audit-batch1.md](adopt-audit-batch1.md)，剩余审计继续按批次推进。

## 2026-12-28 R38：应用切换闪屏修复

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `7D94383B812632814B6824551764156A6FC209E1CF5B30E274221A2FE89AD54C`。规则测试 `45 passed, 0 failed`。最终状态：CardDesk pid `17024`、EdgeGlide pid `18704` Responding；settings SHA256 `070ECA683E6A9CE6`，cards=3、page=0，C1=dsh（绑定 dsh）、C2=clash（绑定 edge,clash,terminal）、C3=微信（绑定 微信,此电脑,画图）。

测试方式：CardDesk 主窗口为 `WS_EX_TOOLWINDOW/NOACTIVATE`，CUA provider 无法枚举；使用真实桌面鼠标点击工作台图标，并用独立 PowerShell 进程每 ~120–140ms 截取一张 2560×1600 全屏 PNG（CopyFromScreen+PNG 保存开销使实际间隔约 120–140ms，不是 60fps 录屏），逐帧对比切换前后。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 修复前：Clash→Edge 黑屏内容 | FAIL（已修） | 帧目录 `%TEMP%\carddesk-flicker-before`：f04(08.228) 仍为 Clash，f05(08.375) 中 Edge 已进入 C2 正确位置但内容区全黑，f06(08.512) 才恢复网页。日志 `ApplyConfig: handles=0x404AE,0x3E087E,0x300988` → `Attach: hwnd=0x3E087E Chrome_WidgetWin_1` → completed。根因旧窗口 `Detach` 先 Restore 原样式/位置再 SW_MINIMIZE/SW_HIDE，切回时 `Attach` 对 hidden/iconic 窗口 SW_RESTORE 触发 Chromium 合成表面重建。 |
| 第一次修复：先停靠旧窗口，出现空卡片帧 | FAIL→继续修 | 帧目录 `%TEMP%\carddesk-flicker-after`：日志 `park-old hwnd=0x4065E slot=1`(12.745) → `Attach 0x3E087E`(12.769) → completed(12.773)；f10(12.850) C2 为空白深色卡片，f11(12.973) 才显示完整 Edge。黑屏内容消失但出现空卡片帧。 |
| 第二次修复：先定位新窗口再停靠旧窗口；iconic Clash 首次闪原位置 | FAIL→继续修 | 帧目录 `%TEMP%\carddesk-flicker-after2`：Clash 启动时 `hide-unhandled hwnd=0x4065E`（iconic/hidden 未预停靠）；Edge→Clash 时 f04(42.810) 出现带原生标题栏的 Clash 窗口浮在 C3/右侧原位置，f05(42.931) 才进入 C2。日志 `Attach 0x4065E`(42.716) → `park-old 0x3E087E`(42.732) → completed(42.737)。 |
| 最终修复：Clash→Edge（iconic/hidden 预停靠到屏幕外） | PASS | 最终版启动日志 `ApplyConfig: park-background hwnd=0x3E087E class=Chrome_WidgetWin_1 title=API 密钥...Edge`；帧目录 `%TEMP%\carddesk-flicker-after3`：切换日志 04:53:21.761–21.952（`Attach 0x3E087E` → `park-old 0x4065E` → completed）；f11(21.961) 仍是 Clash，f12(22.122) 直接显示完整 Edge 页面，采样帧中无空卡片/黑屏内容/原位置闪窗。 |
| 最终修复：Edge→Clash 反向 | PASS | 帧目录 `%TEMP%\carddesk-flicker-after4`：切换日志 04:54:07.234–07.400（`Attach 0x4065E` → `park-old 0x3E087E` → completed）；f05(07.479) 仍是 Edge，f06(07.600) 直接显示完整 Clash（C2 正确位置），无异常中间帧；C2 已恢复 Clash 基线。 |
| 退出恢复与状态 | PASS | `RestoreEverything` 新增恢复 `_backgroundParked` 的原位置/样式并 SW_SHOW（若不可见），随后从 `_backgroundMinimized` 移除；多次部署重启后 Clash/Edge 窗口均存在，启动日志继续把非当前绑定的 Edge 预停靠为 `park-background 0x3E087E`，当前顶部 Clash 正常接管；最终设置哈希 `070ECA683E6A9CE6`。 |

边界：截图采样约 120–140ms/帧，只能证明采样帧中无异常，不能排除亚帧级闪烁；本轮仅对 Clash（Tauri/WebView2）与 Edge（Chromium）双向切换做了帧对比，微信 Qt、Explorer、UWP/Console 未逐个录帧。改动为：`WindowManager.ParkOffscreen` 用于普通切换后台化；新增 `WindowManager.TrackAndPark` 预停靠 visible/iconic/hidden 绑定窗口（屏幕外用 SW_SHOWNOACTIVATE 恢复渲染）；`ApplyConfig` 先 attach/RepositionAll 新窗口再 park 旧窗口；`_backgroundParked` 退出恢复；`anyVisible` 排除停靠窗口；`visibleOthers` 跳过已停靠窗口；各清理/移除路径同步移除 `_backgroundParked`。

## 2026-12-28 R37：UI 边界复验（设置外点关闭、宽度拖拽）

部署：沿用 R36 安装版，安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `E8061DBD6A03D42896900919527AB7192BA898A2EA0FA7F593BB9010F9A2EA28`；规则测试 45/45。最终状态 CardDesk pid `21652`、EdgeGlide 存活；settings SHA256 `F6DD5D6BC8334021`，cards=3、page=0、layout=three、ThreeSpans=4/4/4，C1=dsh、C2=clash、C3=微信；Notepad 0 个。

测试方式：CardDesk 主窗口为 `WS_EX_TOOLWINDOW/NOACTIVATE`，CUA provider 无法枚举；使用真实桌面鼠标/键盘输入与窗口截图/日志核对，未用 `--command` 代替按钮点击。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 设置弹窗点击外部关闭 | PASS | 真实点击底部设置按钮（物理约 141,1557）：日志 `Settings: dialog open`，截图 `carddesk-accept-36-settings-open.png` 显示“车机桌面设置”窗口；点击设置窗外空白（5,500）：日志 `Settings: dialog closed accepted=False`，CardDesk 存活；再次打开设置并点击外部仍关闭（`carddesk-accept-40-settings-pagedown.png` 后点击外部，`Settings: dialog closed accepted=False`）。 |
| 列间宽度拖拽与恢复 | PASS | 从 C1/C2 分隔条中心（物理约 858,780）向左拖到 700,780：`ThreeSpans` 由 `4/4/4` 变为 `3/5/4`，settings 哈希变为 `1CDB37A1194C4BF2`；再从新分隔条（约 648,780）拖回 858,780：`ThreeSpans` 恢复 `4/4/4`，settings 哈希恢复 `F6DD5D6BC8334021`。拖拽截图 `carddesk-accept-38-width-drag.png`。 |
| 详情模式入口尝试 | 未完成（未改配置） | 设置窗口“分屏布局（三屏/两屏/单屏）”在滚动区较下方；尝试 PageDown 未滚动到该区，未冒险修改布局，点击外部取消设置（accepted=False）。详情模式本轮未重跑；多页页码圆点/Win 快捷键沿用 R33 历史实机验证。 |

边界：本轮只补充验证设置外点关闭与宽度拖拽，未改变任何代码；详情模式与多页页码/Win 快捷键本轮未重跑，真实 Clash Verge 强制删除仍未执行。

## 2026-12-28 R36：关闭闭环与启动范围控制

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `E8061DBD6A03D42896900919527AB7192BA898A2EA0FA7F593BB9010F9A2EA28`。规则测试 `45 passed, 0 failed`。最终状态：CardDesk pid `21652`、EdgeGlide Responding；settings SHA256 `F6DD5D6BC8334021`，cards=3、page=0；C1 `dsh` 绑定 `dsh,code`，C2 `clash` 绑定 `edge,clash,terminal`，C3 微信绑定 `微信,此电脑,画图`，Notepad 0 个。

测试方式：与 R35 相同，CardDesk 主窗口为 `WS_EX_TOOLWINDOW/NOACTIVATE`，CUA provider 无法枚举；界面测试使用真实桌面鼠标/键盘输入（`SetCursorPos`/`mouse_event`/`keybd_event`）并用窗口截图与日志核对，未用 `--command` 代替按钮点击。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 卡片头部关闭多应用卡 | PASS | 通过应用目录真实点击加入 Notepad：C1 绑定 `dsh,code,{1AC...}\notepad.exe`、当前 Notepad；点击 C1 卡片头部关闭（物理约 815,132）：`CardClose: slot=0 app={1AC...}\notepad.exe label=记事本 boundCount=3` → `RecentDelete: begin` → `request-close ... hwnd=0x1C07E0 posted=True` → `completed requested=1 posted=1 postFailed=0 cardBindingsUpdated=True activeSwitchNeeded=True`；Notepad 0 个，C1 恢复 `dsh,code` 并切到 `code`，CardDesk 存活。之后真实点击 DSH 工作台图标恢复 C1=dsh。 |
| 应用自身 Alt+F4 关闭（外部关闭） | PASS | 再次通过应用目录加入 Notepad 后，真实点击 Notepad 内容并发送 Alt+F4：Notepad 0 个，CardDesk 存活；`RecentApps` 刷新为不含 Notepad 的 6 项（工作台移除），但 settings 中 C1 仍绑定 `dsh,code,notepad`、`AppKey=notepad`，卡片进入等待占位；无 `CardClose`/`RecentDelete` 日志（说明不是 CardDesk 关闭事务）。 |
| 外部关闭后切换其他应用不应自动重启 | FAIL→PASS（修复） | 修复前同一路径点击 Clash 切 C2 时 `ApplyConfig: handles=missing,0x4065E,0x300988` → `Launch: notepad.exe pid=17608`，自动重启用户刚关闭的 Notepad。根因 `ApplyConfigurationAsync` 对全部缺失目标调用 `TryLaunch`。加入 `launchSlot` 后重新部署：再次 Alt+F4 关闭 Notepad（0 个），点击 Clash 工作台图标切 C2：`ApplyConfig: handles=missing,0x4065E,0x300988`，无 `Launch: notepad`；Notepad 保持 0 个，C1 仍等待 Notepad，C2 切到 clash；CardDesk 存活。 |
| 点击等待中的卡片才按明确意图启动 | PASS | 外部关闭且切到 Clash 后，真实点击 C1 等待卡片（物理约 400,500）：`ApplyConfig: handles=missing,0x4065E,0x300988` → `Launch: notepad.exe pid=8108` → `Attach: hwnd=0x5B00FE class=Notepad` → `ApplyConfig: completed 应用已启动`；Notepad 1 个，C1 回到 Notepad。 |
| 清理与最终状态恢复 | PASS | 长按 Notepad 工作台图标 2.6s 进入编辑态，点叉、确认：`RecentDelete confirm-ui instances=1` → `completed requested=1 posted=1 postFailed=0 cardBindingsUpdated=True`；Notepad 0 个，C1 恢复 `dsh,code`；退出编辑态后点击 DSH 切回 `dsh`。最终 C1=dsh、C2=clash、C3=微信，cards=3、page=0，settings SHA256 `F6DD5D6BC8334021`；CardDesk/EdgeGlide 存活，无测试应用残留。 |

边界：R36 只验证上述关闭/启动范围闭环；设置弹窗点击外部关闭、多页页码圆点与 Win+1/9/方向键、宽度拖拽、详情模式仍未在本轮重跑（以 R33 历史验证为主）；真实 Clash Verge 强制删除仍未执行。CUA provider 限制与真实输入替代同 R35。

## 2026-12-28 R35：全量闭环验收与多实例/工作台/微信主窗修复

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `A9B8B73FB144DB1CE56DA0754AC5370861B0FA19F3F01CDFE7142A8AA564AC66`。规则测试 `45 passed, 0 failed`。最终状态：CardDesk pid `35900`、EdgeGlide Responding；settings SHA256 `F6DD5D6BC8334021`，cards=3、page=0；C1 当前 `dsh` 绑定 `dsh,code`，C2 当前 `clash` 绑定 `edge,clash,terminal`，C3 当前微信绑定 `微信,此电脑,画图`。

测试方式说明：CUA provider 的 `listApps/getState` 只能发现普通任务栏应用，CardDesk 主窗口设置了 `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`，`getApp/show/activate/getWindows` 均无法取得 CardDesk 窗口（CUA 返回无窗口或 WINDOW_NOT_FOUND）。因此 CardDesk 界面操作改用等价的真实桌面鼠标/键盘输入（`SetCursorPos` + `mouse_event`/`keybd_event`），并配合真实窗口截图与日志核对；未用 `--command` 或内部 API 代替按钮点击（`--command` 仅用于部署重启前的 `--exit`）。测试期间先确认桌面未锁屏；用户之后若接管鼠标键盘，应以用户操作为准。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 应用目录点击崩溃修复 | PASS | 修复前真实点击底部应用目录并点“记事本”：`AppCatalog: 记事本...` → `PlaceApp ... slot=0` → `Launch Notepad pid=26132`；随后 `DispatcherUnhandledException: InvalidOperationException: Cannot ... Close while a Window is closing` at `DeskController.<OpenAppCatalog>b__3` line 1947，进程退出。根因是控制器为 AppCatalogWindow 额外注册了无保护的 `Deactivated → window.Close()`，与窗口自身 `_closing` 防重入逻辑冲突。删除该重复处理器后重新点击应用目录“记事本”：CardDesk 存活、Notepad 启动、`ApplyConfig: completed 应用已打开`，无异常。 |
| IE 目标误匹配 Explorer 修复 | PASS | 修复前工作台在没有运行 IE 时出现 `Internet Explorer[Microsoft.InternetExplorer.Default]x3`；`ApplicationWindowResolver` 的 token 回退用标签 `Internet Explorer` 中的 `explorer` 匹配了 Explorer 进程。改为 token 回退只在无可执行 hint 时启用后，重启工作台该虚假项消失。 |
| 工作台别名重复与死入口 | FAIL→PASS（修复） | 修复前真实点击第 4 个 `Clash Verge[io.github...]` 图标：日志 `RecentApp key=io... homeSlot=5 action=dispatch`、`SelectCard index=5`，C6 显示“Clash Verge 等待应用/点击重试”；实际 Clash 窗口被 C2 的 `clash` 绑定持有。修复：启动 `NormalizeDuplicateIdentityBindings` 按身份保留首个绑定、移除后续重复；工作台按身份聚合。最终工作台只剩 6 个图标（DSH、Edge、Clash、VS Code、此电脑、微信），无 IE、Clash Verge 别名或重复 Explorer 入口。 |
| 启动绑定归一化与空页回收 | PASS | 重启日志 `PagesTrim: cards=3 page=0 selected=0` → `IdentityNormalize: removed=[microsoft.windows.explorer,explorer,io.github.clash-verge-rev.clash-verge-rev] cards=3 page=0 selected=0 cards=[C1[dsh,code]=>dsh | C2[edge,clash,terminal]=>clash | C3[...]=>微信]`；原 6 卡的第二屏因 C4/C5/C6 全部为重复绑定而被回收。注意这是实际用户配置迁移：C4/C5 的 Explorer 独立卡与 C6 的 Clash 重复卡被合并，3 个 Explorer 窗口仍作为后台实例保留并通过工作台循环访问。 |
| 工作台身份聚合与 Explorer 多实例循环 | PASS | 归一化后截图显示 6 个工作台图标（`carddesk-accept-29-final.png`）。真实点击“此电脑”图标：`RecentCycle: ... current=0x21051E next=0x2E0A92 instances=3` → `ApplyConfig: preferred-instance ... hwnd=0x2E0A92` → `Attach hwnd=0x2E0A92 CabinetWClass`，C3 从微信切到此电脑；再次点击：`current=0x2E0A92 next=0x880A6E instances=3`，再次接管另一个 Explorer，无新建进程。 |
| C3 切换后旧微信窗口残留顶部栏 | FAIL→PASS（修复） | 循环切到 Explorer 后截图显示 C3 内容是 This PC，但顶部仍是微信聊天标题；只读窗口枚举发现 `Weixin` 主窗 `0x300988` 为 `vis=True icon=True`（可见但已最小化），旧 `visibleOthers` 只用 `includeMinimized:false` 所以未处理它。改为 `includeMinimized:true` 后重启日志 `ApplyConfig: hide-unhandled ... 0x300988 title=Weixin`、`0x21051E title=Photos and Videos`；最终截图 C3 顶部为 This PC/文件，无微信残留。 |
| 微信主窗/图片辅助窗选择 | FAIL→PASS（修复） | 从 C3 卡片列表点“微信”后一度接管 `0x21051E`（窗口标题 `Photos and Videos`），C3 显示图片窗口而不是聊天主窗；同分 Resolver 只按非最小化优先，未区分主窗。增加 `TieRank`（标题匹配目标标签/进程名）并让 `GetAppDisplayInstanceHandles` 对高置信主窗只保留主窗；最终重启日志 `ApplyConfig: handles=0x404AE,0x4065E,0x300988`，`Attach 0x300988 Qt51514QWindowIcon`，C3 正确显示微信主聊天窗（`carddesk-accept-24-wechat-main.png`、`carddesk-accept-29-final.png`），工作台微信计数从 x3 变为可展示 x1。 |
| 工作台长按删除取消与确认（单实例） | PASS | 长按 Notepad 图标 2.6s：`RecentEdit: enter ... holdMs=2013`，全部图标晃动/叉号出现；点叉显示确认窗“关闭并移除‘记事本’？将关闭该应用的 1 个运行实例”。点“取消”：`RecentDelete: cancelled`，Notepad 仍 1 个、C1 仍绑定 notepad。再次点叉点“关闭并移除”：`begin` → `request-close ... posted=True` → `completed requested=1 posted=1 postFailed=0 cardBindingsUpdated=True activeSwitchNeeded=True`，Notepad 0 个，C1 恢复 `dsh,code`。 |
| 右键新建并接管进卡片 + 左键循环 + 双实例删除 | PASS | 通过应用目录真实点击加入 Notepad（非 `--command`）：`PlaceApp origin=catalog -> slot=0 page=0 count=3`、`Launch Notepad pid=17884`。右键工作台 Notepad：`DeskView: recent new-instance click` → `RecentNewInstance: existing=1` → `Launch pid=3236` → `created ... before=1 after=2 hwnd=0x6A0C5E` → `attach-to-card slot=0` → `preferred-instance ... hwnd=0x6A0C5E` → `Attach hwnd=0x6A0C5E Notepad`，工作台 `[notepad]x2`，没有浮在卡片外（`carddesk-accept-26-rightclick-attach.png`）。左键点击记事本：`RecentCycle ... current=0x6A0C5E next=0x1260842 instances=2` → `preferred-instance ... 0x1260842` → `Attach 0x1260842`，仍 2 个 Notepad，无第三个。长按删除确认显示 `instances=2`；`begin` → 两个 `request-close ... posted=True` → `completed requested=2 posted=2 postFailed=0 cardBindingsUpdated=True`，Notepad 0 个，C1 恢复 `dsh,code`。最后真实点击 DSH 工作台图标切回 `dsh`。 |
| 重启持久化与最终状态 | PASS | 最后一次部署重启后 settings 保持 cards=3、page=0、C1 dsh/dsh,code、C2 clash/edge,clash,terminal、C3 微信/微信,此电脑,画图，哈希 `F6DD5D6BC8334021`；最终截图确认 3 卡片、6 个工作台身份图标、无残留微信顶部栏；CardDesk/EdgeGlide 存活。 |

边界：本轮未重新覆盖卡片头部“关闭”按钮对多应用卡的完整路径、应用自行关闭后下一次 ApplyConfig 是否会自动重启绑定应用、设置弹窗点击外部关闭、多页时页码圆点/Win 快捷键、宽度拖拽、聚焦/详情往返；真实 Clash Verge 强制删除仍未执行（避免关闭用户代理）。CUA provider 不能发现 CardDesk 主窗口是平台 provider 限制，不是 CardDesk 崩溃；CardDesk UI 测试使用真实输入替代。启动绑定归一化会迁移现有重复绑定，本轮最终为 3 卡，备份 `%TEMP%\carddesk-accept-baseline-settings.json` 为迁移前 6 卡，`%TEMP%\carddesk-r35-baseline-settings.json` 为最终 3 卡基线；测试用 Notepad 已全部关闭，无测试应用残留。

## 2026-12-28 R34：默认单实例与工作台右键新建实例

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `A21C07522C3E9FFCE7DFCC86B8C53886A396074785305A3B1353B126DC839E54`。规则测试 `45 passed, 0 failed`。本轮最终测试结束时 CardDesk pid `5036`，CardDesk/EdgeGlide Responding；settings SHA256 前缀 `CFA32FFC168EE42B` 与测试前备份 `%TEMP%\carddesk-r39-user-settings.json`、`carddesk-r40-user-settings.json` 均一致：C1 当前 `dsh` 绑定 `dsh,code`，C2 当前 `clash` 绑定 `edge,clash,terminal`，C3 当前微信绑定 `微信,此电脑,画图`，C4 当前 `Microsoft.Windows.Explorer`，C5 当前 `explorer`，C6 当前 `io.github.clash-verge-rev.clash-verge-rev`，cards=6、page=0。用户可能继续操作，以上只是本轮结束时的状态。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 默认启动跳过已有实例（含同身份别名） | PASS | 最终启动日志 `ApplyConfig: handles=0x404AE,0x4065E,0x21051E,0x880A6E,0x2E0A92,missing` → `Launch: skip existing-instance key=io.github.clash-verge-rev.clash-verge-rev label=Clash Verge instances=1 hwnds=[0x4065E]`；03:14 启动同一守卫日志也有相同跳过。C6 重复 Clash 别名不再发起 `Launch: shell AppsFolder ...`；`TryLaunch` 默认检查 `GetAppInstanceHandles`，同一次 ApplyConfig 另用 `launchIdentities` 按身份去重。 |
| 默认单实例守卫的旧托管窗口误判修复 | PASS | 首次测试 `adoptcheck:notepad` 失败为 `AdoptCheck: result=NOT_ADOPTED ... slotManaged=False`，日志显示 `Launch: skip existing-instance key=notepad ... instances=1 hwnds=[0x404AE]`；0x404AE 是切换前 C1 的旧托管 DSH 窗口。根因是 `GetAppInstanceHandles` 用已变更的卡片 `AppKey=notepad` 归属旧 `_managed` 句柄。修复为按窗口真实进程/标题/AUMID 匹配托管窗口，并仅在 `!_modeSwitching` 稳定状态保留卡片 AppKey 回退。重新部署后 `recentapp:notepad` 从 0 启动：`Launch: C:\WINDOWS\system32\notepad.exe`、`Launch: pid=35364`、`Attach hwnd=0x9500C0 class=Notepad`，Notepad 进程数变 1。 |
| 工作台左键不新增实例 | PASS | C1 已绑定 notepad 且 Notepad 为 1 个进程/1 个窗口时左键工作台记事本图标（物理坐标约 1445,1557）：`beforeProc=1 beforeWin=1`，`afterLeftProc=1 afterLeftWin=1`；日志只有 `RecentApp: key=notepad ... action=dispatch` / `RecentApp: key=notepad homeSlot=0 action=dispatch`，无 `Launch:`。两个实例时再左键仍为 2→2，无第三个进程。 |
| 工作台右键创建新实例 | PASS | 同一位置右键：日志 `DeskView: recent new-instance click key=notepad` → `RecentNewInstance: key=notepad launchKey=notepad label=草稿 existing=1 action=launch` → `Launch: C:\WINDOWS\system32\notepad.exe`、`pid=17924` → `RecentNewInstance: created key=notepad before=1 after=2`。Notepad 进程/窗口从 1/1 变为 2/2，工作台刷新为 `草稿[notepad]x2` 与 `记事本[{1AC14E77...}\notepad.exe]x2`；CardDesk 存活。 |
| 测试清理与用户设置恢复 | PASS | `--command removerecent:notepad` 关闭两实例：`RecentDelete: request-close key=notepad hwnd=0x9500C0 posted=True` 与 `hwnd=0x370618 posted=True`，`completed key=notepad requested=2 posted=2 postFailed=0 cardBindingsUpdated=True activeSwitchNeeded=True`；Notepad 进程数 0，C1 恢复绑定 `dsh,code`。清理时 `ApplyConfig` 尚在等待，立即 `recentapp:dsh` 被拒使 C1 暂时为 code；等待 `ApplyConfig: completed` 后再切回 dsh，最终 `settingsHash=CFA32FFC168EE42B` 与备份一致，CardDesk 存活。 |

边界：本轮只验证记事本与 C6 重复 Clash 别名，未对全部 124 个应用逐类验证“隐藏实例回退”；没有新增纯规则测试，45/45 为既有规则测试。微信、Clash 等强单实例应用在右键时可能无法产生第二个窗口，右键方法会异步检查并提示“可能不支持多实例”；右键新建的第二窗口是普通顶层窗口，不会自动成为同卡的第二托管窗口；CardDesk 的右键入口只覆盖工作台图标，不影响应用目录/卡片按钮。真实 Clash Verge 仍未强制结束，避免关闭用户代理。

## 2026-12-28 R33：弹窗外点关闭、页点快捷键、工作台扩容与同身份删除修复

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `CF32A8AC392AF7B277E933E121798A07786E073873F74B22D5A493279A14F498`。规则测试 `45 passed, 0 failed`。本轮测试结束时（02:56）CardDesk pid `33668`、EdgeGlide pid `23636`，均 Responding；settings SHA256 前缀 `CFA32FFC168EE42B` 与测试开始备份 `%TEMP%\carddesk-r38-user-settings.json` 一致：C1 当前 `dsh` 绑定 `dsh,code`，C2 当前 `clash` 绑定 `edge,clash,terminal`，C3 当前微信绑定 `微信,此电脑,画图`，C4 当前 `Microsoft.Windows.Explorer`，C5 当前 `explorer`，C6 当前 `io.github.clash-verge-rev.clash-verge-rev`，cards=6、page=0。用户可能继续操作，以上只是本轮结束时的状态。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 应用目录/设置/卡片应用列表点击弹窗外关闭 | PASS | 最终构建：`catalogOpened=True`、`catalogClosedByOutside=True`；`settingsOpened=True`、`settingsClosedByOutside=True`；`listOpened=True`、`listClosedByOutside=True`；日志 `Settings: dialog closed accepted=False`，CardDesk 存活。修复前 02:34 卡片列表点击外部曾触发 `InvalidOperationException: Cannot ... Close while a Window is closing`（`AppPickerWindow.Deactivated` 直接 `Close()`）；改为 `_closing` + `Closing` + `Dispatcher.BeginInvoke` 延迟关闭并复查 `IsVisible`，三个弹窗统一处理；`DeskView.SetOverlayInputBlocked` 防止鼠标穿透底层卡片。 |
| 卡片间宽度提示条 | PASS | `%TEMP%\carddesk-r35-gap.png` 截图可见列间灰色竖条；实现为 5×64、圆角 2.5，普通 `rgb(92,105,118)`，hover/drag 使用 `Accent`，detail 模式不画。 |
| 页码圆点与快捷键 | PASS | 2 页时底部工作条顶部显示当前页白点/其余灰点（`%TEMP%\carddesk-r35-bottom.png`、`carddesk-r35b-bottom.png`）。最终构建实测：`startPage=0` → `afterDot1=1` → `afterDot0=0` → `Win+2=1` → `Win+1=0` → `Win+Right=1` → `Win+Left=0`；CardDesk 存活。点击命中区 18×18；日志 `Page: 屏幕一/屏幕二`。 |
| 工作台扩容、自适应间距与去重 | PASS | `RefreshRecentApps` 不再用 `SemanticBucket` 的 `seenSemantic` 隐藏同语义项，`_state.RecentApps` 与 `DeskView.GetRecentAppButtons` 上限均为 20；间距按 ≤16 项 6 DIP、≤18 项 4 DIP、≤19 项 2 DIP、20 项 0 DIP 自适应。最终日志 `RecentApps` 有 18 项，包含微信；`%TEMP%\carddesk-r35b-bottom.png` 截图显示 13 个图标和 2 个页点。 |
| 同身份应用复用与停放的 Notepad 工作台删除 | PASS | 安全测试（不改用户真实应用绑定）：`adoptcheck:notepad` 后 C1=`dsh,code,notepad`、当前 notepad；再用动态别名 `adoptcheck:{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe`，日志 `PlaceApp: key=...\notepad.exe already-bound-identity-home=0 boundKey=notepad origin=adoptcheck -> dispatch`，C1 绑定保持 3 项、未产生重复卡。切到第二屏停放 C1 后执行 `--command removerecent:notepad`：`RecentDelete: request-close key=notepad hwnd=0x8E00C0 posted=True`、`completed key=notepad requested=1 posted=1 postFailed=0 cardBindingsUpdated=True activeSwitchNeeded=True`；Notepad 进程数 0，C1 恢复 `dsh,code`。最后执行 `recentapp:dsh` 将 C1 顶部恢复为 dsh，settings SHA256 回到测试开始备份 `CFA32FFC168EE42B`。 |
| Clash Verge 工作台删除根因与修复 | 已修复，待用户重试实测 | 02:46:59 日志 `RecentDelete: request-close key=io.github.clash-verge-rev.clash-verge-rev hwnd=0x4065E posted=True`；02:47:07 `RecentDelete: failed ... reason=timeout-remaining=1 requested=1 remaining=1`。Clash Verge 窗口（Tauri Window，pid 27024）实际由 C2 静态 `clash` 绑定持有，C6 动态 `io.github...clash-verge-rev` 为同应用身份别名重复绑定；C2 非当前页被 `ParkOffscreen` 后仍 `IsWindowVisible=true`，旧 `anyVisible` 误判为可见保存确认窗，未进入强制结束。修复：`RemoveRecentAppCloseAllAsync(key, removeIdentityAliases:true)` 的 `anyVisible` 排除 `_viewHidden`；`RemoveDeletedAppFromCards` 按 `AppIdentityKey` 清理所有别名绑定；工作台删除/`removerecent` 传 true，卡片头部关闭保持精确 key；`PlaceNewApp` 增加 `FindHomeCardByIdentity` 防止新应用重复绑定。实际强制结束 Clash Verge 会关闭用户代理，未执行实杀；Notepad 停放删除已验证该工作台路径，真实 Clash 需用户重试或确认后复测。 |

边界：本轮只验证上述路径，不改变“整个项目未闭环”的结论；工作台仍可能同时显示同一应用的不同别名（未按身份合并显示），可见的保存确认窗仍不会被强制结束。Clash Verge 修复的强制结束分支尚未用真实进程复测。

## 2026-12-28 R32：空屏自动回收与卡片应用列表

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `7CB02D67946E4BDCE0C688D30BDCEF5BD18801701E92A5309B551B1BF328B914`。规则测试 `45 passed, 0 failed`。验证时用户状态：C1=`dsh/CardDesk/VS Code` 当前 CardDesk，C2=`edge/clash/terminal` 当前 edge，C3=`微信/此电脑/画图` 当前微信，cards=3、page=0；随后用户继续操作（例如 C1 绑定变为 `dsh/VS Code/code` 当前 code），本轮未覆盖用户实时配置。CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 第二屏空页自动回收 | PASS | 实机日志 `CardClose: slot=3 app=explorer boundCount=1` → `PagesTrim: cards=3 page=0 selected=2` → `RecentDelete: completed ... activeSwitchNeeded=False`；C4 explorer 关闭后 6 卡变 3 卡、page 0，屏幕二消失。`RemoveEmptyPages` 同时调整 `_selectedCardIndex` 与后续页 `_managed.SlotIndex`。 |
| 卡片绑定应用列表 | PASS | 卡片头部新增列表按钮；日志 `CardAppsOpen: slot=0 current=dsh bound=[dsh,carddesk.exe,microsoft.visualstudiocode]`；弹窗通过 `AppPickerWindow` 的 `restrictKeys` 模式只列该卡绑定应用，显示图标/名称/当前标记。 |
| 列表内切换应用 | PASS | 日志 `CardAppsSwitch: slot=0 from=dsh to=C:\Users\wangwei\AppData\Local\Programs\CardDesk\CardDesk.exe`；C1 当前应用切换为 CardDesk，卡片其余绑定保留。 |
| 分页规则核对 | PASS | `CardPlacementPlanner.Plan` 需当前页三张卡均满 3 个应用才 `next-screen-new-page`；若仅 C3 满而 C1/C2 有空位会进入 `first-available-card`，不是只看 C3。第一阶段探针测试中 C1/C2/C3 都满 3 个时第 4 个画图才触发新页。 |

边界：`RemoveEmptyPages` 只移除完全空的 3 卡页并至少保留第 1 页；有任意绑定/`AppKey` 的页保留。卡片列表弹窗仅展示该卡 `BoundApps`；选择当前应用不切换，选择其他绑定应用才调用 `ActivateBoundApp`。本轮保留用户当前配置，没有恢复旧备份。

## 2026-12-27 R31：第一批 20 应用动态审计与卡片规则验证

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `D5419795DC36585678E3E3780B6343DE155292CB19E00EBC80FA6C1AF7C38BCF`。规则测试 `45 passed, 0 failed`。测试后停止 CardDesk、恢复基线设置并重启：3 卡、C1=`dsh/CardDesk/VS Code`、C2=`edge/clash/explorer`、C3=`WeChat`，settings SHA256 前缀 `A40BE4F84A8B5C84` 与备份一致；CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 第一批 20 应用逐应用启动/接管 | PASS（17/20 ADOPTED） | 17 ADOPTED：记事本、画图、写字板、磁盘清理、系统信息、字符映射表、360压缩、Everything、PotPlayer、Git GUI、Windows PowerShell、Calculator、3D Viewer、Paint 3D、Photos、Clock、Sticky Notes；3 NOT_ADOPTED：截图工具、步骤记录器、任务管理器。完整表格、窗口类/头部参数/耗时与清理说明见 [adopt-audit-batch1.md](adopt-audit-batch1.md)。 |
| 通用路径重复验证 | PASS | 经典 Win32/对话框/自绘窗口（Notepad/MSPaintApp/WordPadClass/#32770/Everything/PotPlayer64/TkTopLevel 等）均 `customChrome=True`、`cropTitlebar=False`；UWP ApplicationFrameWindow（Calculator/3D Viewer/Paint 3D/Clock/Sticky Notes）5/5 `customChrome=True`、`cropTitlebar=True`、`fitClient=True`、resolverScore=1000；Photos 为 `WinUIDesktopWin32WindowClass`（customChrome=True、crop=False、score=900），仅 1 个 WinUI 样本。 |
| 未接管原因 | PASS（已定位） | 截图工具、步骤记录器 `candidates=[]`（小工具栏窗口被通用候选过滤）；任务管理器候选 `TaskManagerWindow` score=0、managed=False（shell AutoGenerated 目标未解析到 Taskmgr 可执行/进程）。 |
| 固定归属规则 | PASS | `adoptcheck:edge` 日志 `PlaceApp: key=edge already-bound-home=1 origin=adoptcheck -> dispatch`；`ADOPTED slot=1 cardKey=edge`；C1/C2/C3 设置未变。 |
| 卡片容量与跨页 | PASS | C3 基线微信 1 个 → 加入记事本 2 个 → 加入 Calculator 3 个满；第 4 个画图触发 `PlaceApp ... -> slot=3 page=1 count=1 reason=next-screen-new-page needsNewPage=True pages=2`，`cards=6`、C4=画图、`ADOPTED slot=3`。 |
| 单/多应用卡关闭 | PASS | `cardclose:3` 关闭 C4 画图：`boundCount=1`、`cardBindingsUpdated=True activeSwitchNeeded=False`、C4 为空；`cardclose:2` 关闭 C3 顶部 Calculator（`boundCount=3`）→ `activeSwitchNeeded=True`，C3 保留微信+记事本；再关闭记事本（`boundCount=2`）→ C3 只保留微信，活跃切回微信；未关闭微信。 |
| adoptcheck 误判修复 | PASS | 初版在 `ApplyConfig` 切换期间把 C3 旧微信窗口误报为新应用并提前触发 `cardclose`；修复为等待 `_modeSwitching=False`，仅接受 resolver 匹配窗口或本次检查后新出现的受管窗口。修复后重新部署并重跑，上述 20 条结果均为修复后数据。 |

边界：本轮仅第一批 20 个应用；Git Bash 因已有用户会话跳过，PowerShell ISE 因包装脚本在 Windows PowerShell 后异常退出（0xC000013A）未执行；Everything 为测试前已有常驻实例/服务，未误杀；360zip 残留隐藏 helper 进程已手动结束；任务管理器进程因权限无法由当前进程结束，窗口仍保留需手动关闭；Photos 的 WinUI 窗口类仅 1 个样本；Windows PowerShell 控制台路径仍需视觉验收。不能据此宣称剩余 104 个应用或全部通用规则已验证。

## 2026-12-27 R30：安装应用全量静态清单与审计状态（进行中）

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `E1199BC16499FA3EDC37F72665398560F5E56348C2E3D19FC9B29A0CB7FAAD12`。规则测试 `45 passed, 0 failed`。静态审计不启动任何应用；当前配置保持 `dsh | edge | 空卡`，CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 静态全量清单 | PASS | `CardDesk.exe --command adoptaudit:static` 日志 `AdoptAudit: static total=124 uwp=35 exe=75 shell=14 report=...adopt-audit-static.tsv`；报告 124 行数据，列 Name/AppId/Kind/LaunchPath/ExecutableHint/Patterns。 |
| 审计状态 | 进行中 | 静态清单只证明当前识别的目标分类，不代表启动/接管已通过。动态逐应用审计尚未执行；124 个应用含 35 UWP、14 Shell（含本地安全策略、打印管理、服务、事件查看器、任务计划、防火墙等系统管理工具），盲跑存在 UAC/登录/首次运行/重启提示与系统改动风险。 |
| 结论纠正 | PASS | 撤回“通用规则已验证/正确”的表述；文档明确当前只是实现结构上的通用优先假设，需以逐应用动态结果验证后再抽象通用 profile，只有不可通用部分保留应用级例外。 |

边界：本轮只完成非破坏性静态清单；`adopt-audit-static.tsv` 仅用于规划动态审计分组/跳过清单。动态审计需受控探测卡或临时配置、逐应用启动并关闭清理，并在用户确认的运行窗口内执行。

## 2026-12-27 R29：应用启动后接管检查（adoptcheck）

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `C96A1E420E069B2DC75F5D8F48F5ED3E3804F5CD06C10D3278BFBE38A51F82C5`。规则测试 `45 passed, 0 failed`。测试后配置恢复 `dsh | edge | 空卡`（settings SHA256 前缀 `C65830C94460BC88` 与备份一致），Notepad 进程数 0，CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| `adoptcheck` 脚本与静态 key | PASS | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\carddesk-adopt-check.ps1 -App notepad` 退出码 0；日志 `AdoptCheck: begin query=notepad key=notepad label=草稿 ... patterns=[notepad] executableHint=...notepad.exe` → `AdoptCheck: result=ADOPTED ... slot=2 cardKey=notepad hwnd=0x8B053A class=Notepad pid=32536 process=notepad title=Untitled - Notepad customChrome=True cropTitlebar=False cropDip=42 fitClient=False originalStyle=0x14CF0000 resolverScore=960 elapsedMs=844`。C3 绑定 notepad 并显示窗口；随后 `cardclose:2` 关闭并恢复空卡。 |
| 已安装 AppId 与已绑定复检 | PASS | 查询 `{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe` → `ADOPTED slot=2 hwnd=0x158044A class=Notepad pid=17140 ... patterns=[notepad,记事本] resolverScore=960 elapsedMs=436`；再次查询同一 AppId → 直接派发已绑定 C3，`ADOPTED ... elapsedMs=242`。证明静态/动态目标解析和已绑定应用复检均可用。 |
| 不存在应用 | PASS | `adoptcheck:no-such-app-xyz` 仅记录 `AdoptCheck: result=NOT_FOUND query=no-such-app-xyz`，未改动卡片配置。 |
| 构建与状态 | PASS | Release 0 警告 0 错误；45/45 规则测试；安装版与 dist hash 一致；测试后 `cardclose:2` 清空 C3，Notepad 进程数 0，settings 与备份一致。 |

边界：`adoptcheck` 走正常 `PlaceNewApp` 路径，可能把应用加入当前卡片或新页，并保留绑定/启动的应用；检查后需按需用卡片关闭或工作台删除清理。命令最多等待 20 秒；脚本默认等待 25 秒，退出码 0=ADOPTED、1=其他结果、2=超时；Windows PowerShell 需要 `-ExecutionPolicy Bypass`。`NOT_ADOPTED` 会列出候选窗口的 class/pid/process/title/aumid/score/managed/new，便于判断身份未匹配、候选被过滤或窗口未出现。当前适配模型（通用规则优先、少量专项例外）已写入 [docs/01 §7](../docs/01-architecture-and-state.md)。

## 2026-12-27 R28：工作台应用目录点击加固

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `3DAF9495C6C65A66D57D3341265F403EFB9881340D28A06ACBAF7C2B8C3F31DA`。规则测试 `45 passed, 0 failed`。测试后卡片配置保持 `dsh | edge | 空卡`，CardDesk/EdgeGlide Responding，测试用记事本已关闭。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 目录按钮点击 | PASS | 普通模式、长按编辑态、点击工作台应用切换卡片后再点击目录均可打开；悬停 1.5 秒出现提示后原地点击也能打开。日志 `DeskView: catalog click` → `AppCatalog: open apps=124`；窗口枚举出现“应用目录”。 |
| 目录关闭/重开 | PASS | 点击目录窗口右上角 X 后窗口消失；再次点击工作台目录按钮重新打开（`AppCatalog: open apps=124`），`_appCatalogWindow` 引用正常清理。 |
| 目录条目点击 | PASS | 通过命令打开目录后点击“记事本”条目，日志 `AppCatalog: 记事本 / {1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\\notepad.exe`、`PlaceApp ... origin=catalog -> slot=2`、`Attach ... Notepad custom=True`，C3 绑定并显示记事本；随后 `cardclose:2` 关闭并恢复干净配置。 |
| 加固内容 | PASS | `HitKey` 普通/详情模式先判断 `GetAppCatalogRect`；`OpenAppCatalog` 检查 `IsLoaded && IsVisible`，失效则关闭重建，`Closing`/`Closed` 条件清空引用，Show 后 Activate 并记录日志；`HoverTooltipWindow` 追加 `WS_EX_TRANSPARENT / WS_EX_TOOLWINDOW / WS_EX_NOACTIVATE`。 |

边界：本轮未稳定复现用户原始“点不了”状态；已覆盖按钮命中优先级、目录窗引用清理与提示窗鼠标穿透，并加入日志便于后续复核。目录窗打开后会覆盖卡片区域但不覆盖底部工作台按钮；关闭按钮与条目按钮仍按原位置工作。

## 2026-12-27 R27：工作台图标放大、移除文本说明

部署：Release 0 警告 0 错误；安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `552DEB3DC5990236D6A7AA6EDE620CB5DE697747BB564B80527A53CC00698F38`。最终规则测试 `45 passed, 0 failed`。测试后配置保持 `dsh | edge | 空卡`，CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 工作台纯图标 | PASS | `DeskView.DrawRecentDock` 不再绘制名称文本；工作项改为 42×42 固定 tile，真实应用图标从 18×18 放大为 30×30 居中绘制；`GetRecentAppButtons` 改为固定 42×42、步长 48，不再按标题计算宽度。截图 `carddesk-r27-workspace-crop.png` 确认底部标题“工作台”下方仅显示放大的 AI 对话、浏览器真实图标，无文本标签；长按编辑/删除 badge 与悬停 tooltip 仍保留。 |
| 回归 | PASS | Release 构建 0 警告 0 错误；45/45 规则测试；安装版与 dist hash 一致；当前卡片配置为 dsh/edge/空卡，CardDesk/EdgeGlide 正常响应，无测试应用残留。 |

边界：工作台最多 10 项；图标提取失败仍回退矢量图标；纯图标模式下应用名称通过悬停 tooltip 查看，不再常显。

## 2026-12-27 R26：工作台图标+名称与卡片“关闭”语义

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `3C7263D35DF366B4C7CA8E5164DF8EE9AB1DCACEB239D643C76BDD2DAADED940`。最终规则测试 `45 passed, 0 failed`。测试后配置恢复 `dsh | edge | 空卡`（settings SHA256 前缀 `AF204208AF3CCDA3` 与备份一致），Notepad/Calculator 测试进程已关闭，CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 工作台更名 | PASS | 底部标签改为“工作台”；删除确认窗标题/正文、状态提示（已从工作台移除/工作台保留）同步更新；`UpdateTooltip close:` 改为“关闭”，`SettingsWindow` 说明改为“关闭”。源码搜索无残留用户可见“最近应用/关闭卡片”旧文案（内部 RecentApps/历史文档术语除外）。 |
| 工作台真实图标+名称 | PASS | `RecentAppItem.AppIcon = AppCatalog.GetAppIconSource(key)`：优先 `GetInstalledIconSource`（Start Menu 图标），否则 `ResolveExecutableHint` 的 exe 路径经 `InstalledAppService.GetIconForPath`/`SHCreateItemFromParsingName` 提取关联图标，失败回退矢量图标。`DeskView` 工作项改为自适应 52–76 DIP 宽、42 高圆角 tile：上方 18×18 图标，下方 9.5px 名称（省略长名）；最多10项。截图 `carddesk-r26-workspace.png` 及裁剪图确认底部标题“工作台”，可见真实 Edge 图标 +“浏览器”、真实 AI 对话图标 +“AI 对话”，名称常显无需悬停。 |
| 多应用卡关闭当前应用 | PASS | C3 绑定 `notepad + calculator` 且当前顶部 Calculator。`cardclose:2` 日志 `CardClose: slot=2 app=microsoft.windowscalculator_8wekyb3d8bbwe!app label=Calculator boundCount=2` → `RecentDelete: request-close hwnd=0xD209FE posted=True` → `RecentDelete: completed ... cardBindingsUpdated=True activeSwitchNeeded=True` → `ApplyConfig` 重新附着 `Notepad hwnd=0x4B06DE custom=True`。最终 C3 `active=notepad bound=notepad`，Calculator 进程退出、Notepad 存活；卡片保留并切到剩余应用。 |
| 单应用卡关闭并删除卡片 | PASS | 同一 C3 只剩 Notepad 后再次 `cardclose:2`：日志 `CardClose: slot=2 app=notepad label=草稿 boundCount=1` → `RecentDelete: request-close hwnd=0x4B06DE posted=True` → `RecentDelete: completed ... cardBindingsUpdated=True activeSwitchNeeded=False`。最终 C3 `active= bound=`，notepad/Calculator 进程数均为 0；截图 `carddesk-r26-single-close.png` 只剩 DSH/Edge 两张卡，工作台只剩 AI 对话/浏览器，底部提示“草稿的全部实例已关闭，已从工作台移除”。 |
| 回归/保护 | PASS | 卡片“关闭”复用 `RemoveRecentAppCloseAllAsync`：8 秒宽限、托盘隐藏强制结束、可见保存确认保留保护均沿用；`--command closecard` 仍走 legacy `RemoveCardAt` 不改。最终构建 0 警告 0 错误，45/45 规则测试，安装版/dist hash 一致，配置/进程恢复干净。 |

边界：工作台图标依赖安装/可执行图标提取，提取失败时回退矢量图标；长应用名按 tile 宽度省略显示；`--command closecard` 为旧自动化路径，不等同 R26 卡片头部“关闭”按钮。

## 2026-12-27 R25：百度网盘主窗口替换、豆包删除收尾与卡片清理

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `9E58269618F66AEA6F3C8F19661CA9E60BBAB6F297C23CC752D34B9A97425C5B`。最终规则测试 `45 passed, 0 failed`。测试结束后恢复干净配置（settings SHA256 前缀 `1ECFDE150B4F4BF9`，`dsh | edge | 空卡`），关闭测试用豆包/百度网盘进程，CardDesk/EdgeGlide Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 百度网盘主界面悬浮（根因） | PASS | 用户从目录打开百度网盘后，日志先 `Attach hwnd=0xC10D24 class=DuiHostWnd custom=True style=0x96090000->0x96000000`（`欢迎使用百度网盘` 启动窗）；随后出现真正的可见主窗口 `0x7C0B98`（PID 12228，`BaiduNetdiskUnite.exe`，类 `Chrome_WidgetWin_1`，标题 `百度网盘`），但 `AdoptPendingTargets` 因槽内已有托管欢迎窗而跳过，主窗口保持未接管、悬浮覆盖卡片。 |
| 百度网盘 AdoptReplacement | PASS | 最终构建从目录新启动日志：`PlaceApp ... origin=catalog -> slot=2`、`Attach hwnd=0x6602AA class=DuiHostWnd custom=True`，随后 `Attach hwnd=0x560606 class=Chrome_WidgetWin_1 custom=True style=0x14C70000->0x96000000`、`AdoptReplacement: slot=2 ... old=0x6602AA(BaiduNetdisk) new=0x560606(BaiduNetdiskUnite)`。同流程截图 `carddesk-r25-baidu-fresh.png`（前一次同代码验证）确认右卡显示百度网盘主界面（文件/传输/同步/工具与文件列表），顶部只有 CardDesk `百度网盘 / 百度网盘` 头部与切换/添加/关闭按钮，不再有悬浮原生页面。 |
| 豆包首次打开误判 F11/选中回退（根因） | PASS | 用户测试日志：豆包从目录 `PlaceApp -> slot=2`、`Attach hwnd=0x2302F6 class=Chrome_WidgetWin_1 custom=True` 后约 0.1s 出现 `Native fullscreen detected -> F11 exit requested hwnd=0x2302F6`，随后 `ApplyConfig: activated slot=1 app=edge`。原因是 `PositionManaged` 把任意 >3px 几何偏差都当全屏并发送 F11；同时 `_selectionOverrideUntilUtc` 2 秒过期后，`UpdateSelectedCardFromForeground` 在 ApplyConfig 等待豆包启动（约 2.2s）期间把选中卡改回旧前台 Edge。 |
| 豆包新启动回归 | PASS | 修复：仅当窗口外矩形实际覆盖 `backdropRect` 全屏时才 F11；`UpdateSelectedCardFromForeground` 在 `_modeSwitching`/最近删除期间不改选中。最终新启动日志 `PlaceApp key=doubao.chatapp origin=catalog -> slot=2`、`Attach hwnd=0x1404C4 class=Chrome_WidgetWin_1 custom=True style=0x16CF0000->0x96000000`、`ApplyConfig: activated slot=2 app=doubao.chatapp hwnd=0x1404C4`，没有 `Native fullscreen detected`；截图 `carddesk-r25-doubao-open.png` 确认右卡 CardDesk 头部 `豆包 / 豆包` + 聊天界面完整，最近应用显示 `豆包[Doubao.ChatApp]x1`。 |
| 豆包删除超时/卡片残留（根因） | PASS | 用户测试：长按删除豆包，`request-close hwnd=0x2302F6 posted=True` 后 8 秒 `RecentDelete: failed reason=timeout-remaining=1`，最近项仍在；豆包主窗被 Electron 收到 WM_CLOSE 后设为隐藏（`vis=False, iconic=False, style=0x86000000`）但进程树继续运行，旧逻辑只等待退出并在成功前不删卡片绑定；`RecentDelete` 旧实现也从不移除卡片 `BoundApps`，所以程序窗口消失但卡片仍为“已最小化”占位。 |
| 豆包托盘隐藏强制收尾 | PASS | 最终删除日志：`RecentDelete: request-close ... hwnd=0x1404C4 posted=True`；8 秒后 `RecentDelete: force-kill pid=12496 name=Doubao tree=true`（其子 PID 已随树退出，日志中“not running”为已退出子进程）→ `RecentDelete: grace timeout; app only hid/minimized, force-closing` → `RecentDelete: completed ... cardBindingsUpdated=True activeSwitchNeeded=False`。删除后 14 秒 `DoubaoProcCount=0`；截图 `carddesk-r25-after-doubao-delete.png` 只剩 DSH/Edge 两张卡（空出的 C3 收起），底部状态“豆包的全部实例已关闭，已从最近应用移除”，最近 dock 无豆包。 |
| 百度网盘删除与启动器防复活 | PASS | 第一次只杀主窗 PID 后 `BaiduNetdisk.exe` 启动器又拉起新 `BaiduNetdiskUnite`（旧问题复现）；最终 `TryForceCloseTrayHiddenApp` 额外纳入目标可执行路径对应进程。日志：`request-close` 两个窗口；8 秒后 `force-kill pid=16812 name=BaiduNetdiskUnite tree=true`、`force-kill pid=29544 name=BaiduNetdisk tree=true`、`completed ... cardBindingsUpdated=True activeSwitchNeeded=False`；14 秒后 `BaiduProcessCount=0`，C3 active/bound 为空，无复活。 |
| 保护与回归 | PASS | 强制收尾只针对全部剩余窗口隐藏/最小化的托盘驻留；可见保存确认/拒绝退出仍走超时失败并保留最近项/卡片；`explorer`、`ApplicationFrameHost` 等共享系统进程跳过。最终构建 0 警告 0 错误、规则测试 45/45；安装版/dist hash 相同；最终配置恢复 `dsh | edge | 空卡`，无测试应用残留。 |

边界：空卡收起与豆包/百度网盘单应用卡删除已实机验证；卡片仍有其他绑定应用时“移除当前绑定并切换剩余顶部应用”的路径已实现但未单独实机覆盖。Windows Terminal 原生例外与通用 `closeapp/closecard` 的其余旧缺口不在本轮范围。

## 2026-12-27 R24：应用目录落卡与 UWP Calculator 自定义头部

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `BEBC2E496903EE94CDDB82A0813F28FB3C6761B44904DAB978A1FC0757D26A10`。最终规则测试 `45 passed, 0 failed`（R23 44 项 + `IDENT-05`；`CHROME-02` 已更新为 UWP 走 custom、仅 Windows Terminal 原生）。测试结束后正常退出 CardDesk，关闭测试用 Calculator / This PC 窗口，恢复测试前用户设置（备份 SHA256 前缀 `1ECFDE150B4F4BF9`，`dsh | edge | 空卡`），重新启动最终构建；CardDesk/EdgeGlide 均 Responding，无 CalculatorApp 测试进程残留。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 应用目录绕过落卡规则（根因） | PASS | 20:48/20:50 日志出现 `AppCatalog: 360压缩`、`AppCatalog: 此电脑 | Microsoft.Windows.Computer` 后直接出现 `RecentApps ... 360压缩/explorer`，没有任何 `PlaceApp/ApplyConfig` 或 `Attach`；`OpenAppCatalog` 回调原先直接调用 `InstalledAppService.Launch(app)` 启动原生窗口。 |
| 应用目录改走 PlaceNewApp | PASS | 回调改为 `OpenFromAppCatalog` → `AppCatalog.AddInstalledTarget` → `PlaceNewApp(fromButton:false, sourceSlot:-1, highlighted=_selectedCardIndex, origin:"catalog")`；`catalogapp:Microsoft.Windows.Computer` 日志：`AppCatalog: 此电脑 | Microsoft.Windows.Computer`、`PlaceApp: key=microsoft.windows.computer origin=catalog highlighted=2 button=- -> slot=2 page=0 count=2 reason=highlighted-or-recent needsNewPage=False pages=1`、`ApplyConfig: begin`、`Launch: shell AppsFolder Microsoft.Windows.Computer`。 |
| This PC 匹配不到 Explorer 窗口（根因） | PASS | 首次目录落卡已进入 `PlaceApp`，但 15 秒后 `ApplyConfig: completed 应用已打开` 没有 `Attach`，截图显示 `This PC` 窗口仍悬浮在卡片外。探测目标为 `patterns=microsoft.windows.computer|此电脑 exeHint= identity=appid:microsoft.windows.computer`，而实际窗口是英文标题 `This PC`、进程 `explorer.exe`，两者不匹配。 |
| This PC 可执行身份修复 | PASS | `Models.AddInstalledTarget` 为 `Microsoft.Windows.Computer` / `Microsoft.Windows.Explorer` 在无 shortcut/exe 提示时补 `explorer.exe` 身份；`IDENT-05` 验证 `ResolveExecutableHint` 以 `explorer.exe` 结尾且对 `This PC` 候选 `IsMatch=True`。最终启动日志 `ApplyConfig: handles=0x404AE,0x3E087E,0x5D04E0`、`Attach hwnd=0x5D04E0 class=CabinetWClass custom=True style=0x14CF0000->0x96000000`；截图右卡显示 CardDesk 头部 `This PC / 文件` + 切换/添加/关闭按钮与 Explorer 菜单/工具栏，不再有悬浮原生窗口。 |
| 最近应用未绑定路径确认 | PASS | `recentapp:Microsoft.WindowsCalculator_8wekyb3d8bbwe!App` 日志：`RecentApp ... homeSlot=-1 action=place-from-recent highlighted=1`、`PlaceApp ... origin=recent -> slot=2 ... reason=new-card-under-3`、`ApplyConfig`、`Attach hwnd=0x6600F0 class=ApplicationFrameWindow`；说明最近应用 dock 本身走规划器，之前视觉上的“原生页面”来自 UWP 原生宿主仍显示原生标题栏。 |
| UWP ApplicationFrameWindow 原生标题行 | PASS | R23 时日志 `Attach hwnd=0x6600F0 class=ApplicationFrameWindow custom=False style=0x94CF0000->0x94CF0000`；截图右卡仍显示 Calculator 标题行及 `— □ ×`。隐藏 `ApplicationFrameTitleBarWindow` 子窗、剥离 `WS_CAPTION` 样式后 Calculator 仍自绘该标题行（画面按钮仍在），说明不能仅靠隐藏子窗/样式。 |
| UWP 实测标题行裁剪 | PASS | `MeasureApplicationFrameTitlebarDip` 用 `ApplicationFrameInputSinkWindow.Top - frame.Top` 实测：日志 `UwpChrome: measured title strip 32.67 DIP hwnd=0x6600F0`；`Attach ... class=ApplicationFrameWindow custom=True`，`RepositionAll` 对 UWP 设置 `CropTitlebar=true` 并用 `CropTitlebarDip`（非固定 42）位移/裁剪 region。最终截图 `carddesk-r24-calculator-cropped.png`：右卡仅 CardDesk 头部 `Calculator / 计算器` + 切换/添加/关闭；下方第一行是 hamburger + `Scientific` 工具条，原生 `— □ ×` 不再出现；内容未缺失。 |
| 回归与清理 | PASS | 规则测试 45/45；构建/发布 0 警告 0 错误；安装版与 dist hash 相同；`CHROME-01..03`、`IDENT-01..05` 通过。测试结束恢复 `dsh | edge | 空卡` 设置与原始窗口状态，CardDesk/EdgeGlide Responding。 |

边界：本轮实机验证 UWP Calculator，Settings 等其他 UWP 应用使用同一实测裁剪逻辑但尚未逐一截图验收；Windows Terminal `CASCADIA_HOSTING_WINDOW_CLASS` 仍是显式原生例外。应用目录/最近应用统一走 `PlaceNewApp` 后，卡片满载仍按规则拒绝并提示，不会退回直接启动原生窗口。

## 2026-12-27 R23：统一普通应用卡片顶部栏

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `A1B0EA3F31E82A488A2BAF35EA1360CB8FDE44F828F95647095D84C23A4B418F`。最终规则测试 `44 passed, 0 failed`（原41项 + `CHROME-01..03`）。测试期间用户主动调整了卡片（最终为 `dsh | edge | notepad`），本轮保留用户当前配置、没有用旧备份覆盖；最终 CardDesk/EdgeGlide 均 Responding。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 问题复现：Control Panel 原生标题栏 | PASS | R22 运行日志 `Attach hwnd=0x5F0976 class=CabinetWClass custom=False style=0x14CF0000->0x14CF0000`，中间卡片显示系统标题栏、CardDesk 不画卡头。旧 `IsNativeFramedWindow` 对普通 `WS_CAPTION` 返回 true。 |
| 普通经典 Win32 统一 custom | PASS | `IsNativeFramedWindow` 仅对 `ApplicationFrameWindow`、`CASCADIA_HOSTING_WINDOW_CLASS` 返回 true；其他普通窗口统一 custom。部署日志 `Attach hwnd=0x5F0976 class=CabinetWClass custom=True style=0x14CF0000->0x96000000`；2560×1600 截图确认控制面板中卡只有 CardDesk 顶部栏（图标/`System and Security`/类别 + 切换/添加/关闭），地址栏及内容从头部下方开始，无原生 caption。 |
| Notepad 经典菜单栏窗口 | PASS | 用户新增 Notepad 后日志 `Attach hwnd=0xA40E52 class=Notepad custom=True style=0x14CF0000->0x96000000`；初次部署暴露 `CompensateClientInsets` 按客户区上移 20 DIP（Win32 菜单栏属非客户区），菜单栏顶到 CardDesk 头部遮住右侧按钮。修复 `FitClientToTarget=false` 后，最终截图 `carddesk-r23-notepad-fixed.png` / 头部裁剪图显示 `Untitled - Notepad` / `草稿` + 完整切换/添加/关闭按钮，下方 `File Edit Format View Help` 菜单栏和编辑区完整；窗口外边界从 CardDesk 头部下方开始。 |
| 自绘窗口回归未受影响 | PASS（分类测试 + 截图） | 同次运行 DSH、Edge 日志仍为 `class=Chrome_WidgetWin_1 custom=True`，截图正常三卡并列；`CHROME-03` 覆盖 Chrome/Qt/mintty/Console custom；`FitClientToTarget=true` 保留自绘窗口 `CompensateClientInsets` + 42 DIP 裁剪路径。 |
| 经典窗口鼠标守护 | PASS（代码核对） | `ShouldBlockManagedMouse` 对 `CustomChrome=true` 直接返回 false，避免把自定义窗口顶部菜单/工具栏/终端首行当作原生最大化按钮拦截；只有原生例外走旧坐标守卫。最终运行日志未见新的 `Mouse guard: blocked` 记录。 |
| 退出恢复原样式 | PASS | 管理期间 Notepad style `0x96000000`、Edge style `0x96000000`；正常 `--exit` 后 P/Invoke 读得 Notepad `0x14CF0000`、Edge `0x36CF0000` 且 visible=True；重新启动最终版本日志再次 `custom=True` 附着，卡片仍为 `dsh | edge | notepad`。 |
| 剩余例外明确 | PASS（设计核对） | `ApplicationFrameWindow`（UWP 共享宿主）与 `CASCADIA_HOSTING_WINDOW_CLASS`（Windows Terminal）仍保留原生标题栏，`CHROME-02` 覆盖；本轮没有谎称已统一这两类。 |

## 2026-12-27 R22：VS Code 身份修复、Git Bash 接管、等待卡片按钮、随机相位

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `F679C728CF6EF42A3114CB313652B7235538D07F762A4A4763FDC8C1D43E69EA`。最终规则测试 `41 passed, 0 failed`（原37项 + `IDENT-01..04`）。测试后按原设置重启 CardDesk/EdgeGlide 正常，settings SHA256 前缀 `9B529BF3144D72DF` 与备份一致。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| VS Code 身份误匹配根因 | PASS | 10:25 用户日志：删除 `Microsoft.VisualStudioCode` 时两个真实 Code 窗口 `0x7A0868/0x1068A` 收到 `WM_CLOSE` 后只余 `0x1068A` 反复超时；随后该 HWND 实为 PID 20948 `MicrosoftSecurityApp.exe` 的隐藏 `Microsoft Defender` 窗口。根因是 `InstalledAppService` 提供点分 shell 身份 `Microsoft.VisualStudioCode`，`BuildPatterns` 误用 `Path.GetFileNameWithoutExtension` 生成通配进程模式 `microsoft`，把 Defender 当作 VS Code 实例。 |
| VS Code 身份修复 | PASS | 仅剥离已知可执行/快捷方式扩展名（`.exe/.lnk/.msc/.cpl/.appref-ms/.url/.bat/.cmd/.com/.scr`），点分 shell 身份保留全名。`IDENT-01..03` 通过：新模式为 `microsoft.visualstudiocode|visual studio code`，不包含 `microsoft`；对隐藏 Defender 候选 Score=0/IsMatch=False，对真实 `Code.exe` 候选仍匹配；安装版实测当前候选 `vscode.matches=0`，最近应用不再出现虚假 VS Code 项。 |
| Git Bash 无法接管根因 | PASS | 中间卡片实验显示“Git Bash / 等待应用”且无操作按钮；系统启动器 `git-bash.exe` 没有顶层可见窗口，Git Bash 的真实窗口由 `mintty.exe` 创建（类名 `mintty`），旧规则既未把该进程加入目标模式，也把 `mintty` 默认按原生框处理，导致无法 attach、只当等待卡片。 |
| Git Bash 接管修复 | PASS | `BuildPatterns` 对 `Git Bash`/`git-bash.exe` 目标追加 `mintty` 进程模式；`IsNativeFramedWindow` 将类名 `mintty` 归为 custom chrome。最终安装版启动日志 `handles=0x304E8,0x2C028E,0x550528`、`Attach hwnd=0x2C028E class=mintty custom=True`；实机全屏截图显示中间卡片标题 `MINGW64:/c/Users/wangwei` / `Git Bash`、终端内容正常、标题栏有切换/添加/关闭按钮，三卡 DSH/Git Bash/Edge 并列正常；实时候选探测 `gitbash.matches=1 mintty#23528`，模式含 `mintty`。 |
| 等待/未运行绑定卡片操作按钮 | PASS（代码核对） | `DrawCardHeader`/`HitKey` 的按钮条件改为 `slot.HasWindow \|\| !string.IsNullOrWhiteSpace(slot.AppKey)`，等待中/启动失败/刚关闭但有绑定的卡片显示并可命中切换、添加、关闭；`OnWindowControl` 关闭路径不再因 `_managed` 为空而直接 return，可移除等待卡片。空槽/无绑定卡仍只显示添加选择入口。 |
| 每个最近按钮随机初始角度 | PASS | 进入编辑态时为每个最近应用键生成独立 `offset ∈ [0,2π)`，角度 `sin(phase+offset)×4°`；最终安装版长按 `holdMs=2033` 进入编辑态，`RecentEditState angles=[-2.40,+0.12,-3.44,-2.39]`（4项各不相同、不同正负方向）；先前同构建字段为 `[-2.50,-3.91,+3.72,+0.31]`、`[+1.55,+3.88,-2.92,-3.47]`，确认每次进入重新随机且不再整组同步；实机截图底部 4 个图标各自不同倾斜角度、全部显示右上角小叉，应用目录/模式/消息保持不动。 |
| 回归 | PASS | `CardDeskRuleTests` 41/41；最终发布与安装 DLL hash相同；原 `RecentAppFixture` 双实例与 8 秒超时测试（R20）逻辑未被本轮改坏；CardDesk/EdgeGlide 正常 Responding，无测试夹具进程残留，settings 与备份一致。 |

边界说明：本会话无物理鼠标注入，`recentpress`/`recenteditstate` 复用同一计时/渲染路径；Git Bash 与 VS Code 修复依据日志、窗口枚举、实际种子截图和单元测试验证，未强行关闭用户当前 Git Bash。VS Code 实际已不在运行；隐藏 Defender 现不再匹配为 VS Code。

## 2026-12-27 R21：长按 2 秒进入晃动编辑态验证

部署：Release 0 警告 0 错误；最终安装 `%LOCALAPPDATA%/Programs/CardDesk/CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `2BA4863E31A8EACB82AE69E8BE6106D258C8BA20666083C787FB0E98975C5317`。实机窗口在 150% DPI；测试后正常 `--exit`、恢复原用户设置并重启，settings SHA256 前缀恢复为 `9B529BF3144D72DF`，最终 CardDesk/EdgeGlide 均 Responding，原卡片 `dsh | microsoft.autogenerated.{...} | edge` 保留。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 平时无叉号 | PASS | 进入编辑态前截图底部 dock 无任何删除叉号；仅普通圆角图标/选中边框；图标悬停提示含“长按 2 秒可删除” |
| 短按不误触 | PASS | 通过同一按下计时入口 `recentpress:dsh`，按约0.3秒发 `recentrelease`；日志仅 `press-start ... accepted=True`，2秒阈值过后 `RecentEditState: active=False angle=0.00`，无 `RecentEdit: enter`，没有激活/切换记录 |
| 不足2秒不进入 | PASS | 长按验证中 `press-start` 后约1.53秒查询：`RecentEditState: active=False angle=0.00 count=9`，无叉号/编辑态 |
| 达到2秒进入编辑态 | PASS | 持续按住：`RecentEdit: enter trigger=recent:dsh buttons=9 holdMs=2032`；`RecentEditState: active=True angle=2.53 count=9`；截图显示9个最近应用右上角均出现 `×`，应用目录无叉号 |
| 顺/逆时针摆动与自转范围 | PASS | 连续帧角度日志出现 `+2.53°`（另次 `+3.79°`）到 `-1.41°`、`-2.78°`；实现 `sin(phase)×4°`。三张编辑态截图 A/B/C 相互像素不同；`before→A` 仅最近按钮区 `(763..1329,135..194)` 改变 9218 像素，模式按钮/应用目录/消息区 diff 均为0；`A↔B` 最近按钮区 9494 像素变化，其余3区仍0；`B↔C` 最近按钮区5292、其余0；说明只有最近应用按钮在自身中心旋转，应用目录等多区静止 |
| 退出编辑态 | PASS | `recenteditexit` 后日志 `RecentEdit: exit buttons=9`，状态 `active=False angle=0.00`；退出后截图与原底栏相比仅顶部应用内容有变化，底栏控制区恢复一致（无叉号/恢复直立） |
| 编辑态中删除全部实例 | PASS | 启动两个 `RecentAppFixture`，最近 dock 增至10项并长按进入编辑（`buttons=10 holdMs=2003`，`angle=3.79`）；确认删除日志 `instances=2`、两个 `request-close posted=True`、`completed requested=2 posted=2 postFailed=0`，两个夹具进程退出；dock 日志不含夹具，编辑态在剩余9项上保持 `active=True`，再次退出命令后 `RecentEdit: exit buttons=9` |
| 原规则回归 | PASS | R21 最终源码运行 `CardDeskRuleTests`：`37 passed, 0 failed`；R21 只涉及 `DeskView` 命中/动画与主控制器验证分支/自动退出，不改容量调度。最终构建0警告0错误、运行正常 |

边界：物理鼠标注入在本会话不可用；长按通过 `recentpress` 调用与真实按下相同的 `BeginRecentPress`/`DispatcherTimer`/`Stopwatch` 阈值与 `HitKey`，但省略了实际鼠标捕获/抬起的系统事件；动画/叉号/命中经真实 WPF 渲染与 GDI 全屏抓取验证。后续仍应人工用实际鼠标/触摸板长按、短点、按住移出8 DIP、点击叉号各体验一次。R20 的删除事务/自动摘除逻辑在本轮回归仍通过。

## 2026-12-27 R20：最近应用删除与全部实例关闭验证

最终安装 `CardDesk.dll` 与 `dist/CardDesk.dll` SHA256 均为 `9E44E457CABE737508BA43AF6776D544C909CE66F40C953B1E54988BEB6A7DA8`；Release 构建 0 警告 0 错误。隔离夹具为 `tests/RecentAppFixture`（WinForms，普通模式响应 WM_CLOSE，`--ignore-close` 主动拒绝关闭）；测试前备份用户设置并在结束后恢复，恢复后 settings SHA256 前缀 `9B529BF3144D72DF` 与备份一致；测试夹具进程全部清理。

| 用例 | 结果 | 证据摘要 |
|---|---|---|
| 双实例识别/计数 | PASS | 同一 `RecentAppFixture.exe` 启动两个顶层窗口，真实鼠标不可自动化但 UI 截图确认最近 dock 每图标右上角常显独立小叉；日志 `RecentApps: ...recentappfixture[... ]x2`，WinForms 0×0/1×1 的 Broadcast/GDI+/IME 辅助 HWND 不计数 |
| 删除确认取消 | PASS | `removeconfirm:` 弹出真实自绘确认窗，截图见 150% DPI 下标题“删除最近应用”、文案“2 个运行实例”、取消/关闭并移除按钮均完整；`recentdeletecancel` 后日志 `RecentDelete: cancelled`，两个夹具 PID 仍存活、最近项仍在 |
| 确认删除关闭全部实例 | PASS | `recentdeleteyes` 后 `RecentDelete: begin` → 两个 `request-close ... posted=True` → 两个夹具进程均退出 → `RecentDelete: completed ... requested=2 posted=2 postFailed=0`；随后 `RecentApps:` 日志不含夹具，dock 截图/日志一致；settings 中 `BoundApps` 仍保留夹具（归属不变） |
| 普通关闭后自动摘除 | PASS | 重新启动一个夹具由 CardDesk 在空槽 `AdoptPending` 后 `RecentApps ...x1`；`--command closeapp` 后进程退出，下一次 Tick `RecentApps:` 自动不含夹具；`BoundApps/AppKey` 保留为未运行占位 |
| 拒绝退出超时/失败保留 | PASS | `RecentAppFixture.exe --ignore-close` 被接管后直接 `removerecent:<key>`：日志 `request-close posted=True`，约8秒后 `RecentDelete: failed ... reason=timeout-remaining=1 ... remaining=1`；进程仍存活、条目仍含 `x1`；外部 Stop-Process 后再一次 Tick 自动移除 |
| 旧规则回归 | PASS | `dotnet run --project tests/CardDeskRuleTests -c Release --no-restore`：`RULE TESTS: 37 passed, 0 failed`，覆盖容量规则、BoundApps 归属/迁移 |
| 运行态恢复 | PASS | 结束后正常 `--exit`、还原备份 settings 并重启最终安装版；CardDesk/EdgeGlide 进程 Responding=True，原卡片 active 顺序恢复；无测试夹具残留 |

边界：自动化通过受支持的 `removeconfirm/recentdeleteyes/cancel/removerecent` 命令驱动真实确认窗/关闭流程，未用物理鼠标点击确认窗按钮；删除入口的命中区域由代码与全分辨率 dock 截图核对。该专项不改变旧 `closeapp/closecard` 的其余已知缺口；应用若一直拒绝关闭/藏着弹窗，不会静默强杀，保留条目并提示失败。

## 2026-12-26 迭代记录

| 用例 | 结果 | 说明 |
|---|---|---|
| A1 启动/默认卡片 | PASS | 启动成功，任务栏隐藏，默认 dsh/edge/clash 三屏加载 |
| A4 日志异常 | PASS（当前） | 修复无 fatal / Command error |
| B1 应用目录打开 | PASS | `appcatalog` 打开成功，日志记录 raw=125/filtered=125 |
| B2 目录条目完整性 | PASS | AppsFolder 与 Get-StartApps 均为 125 条有效应用；过滤后 125 |
| B3 非应用过滤 | PASS（静态） | `.url/http/chm/帮助/官网/主页/手册/卸载器` 过滤规则已实现 |
| B4 原生图标 | PASS（前次截图） | 百度网盘/3D Viewer/邮件等 Shell 图标显示，图标存在时首字占位 Visibility=Collapsed |
| B5 无图标首字 | PASS（静态） | 无 IconSource 时才显示首字，且居中于 46×46 格 |
| B6 慢速滚动目录 | PASS | 2 次滚轮滚动后视图从 360压缩 切到 R–Y 区域，可重复滚动 |
| B7 5px 白轨灰块滚动条 | PASS | 像素测量 x≈2488–2494，白色轨道(242,245,248)，灰色滑块(140,151,163) |
| B8 应用 hover 高亮 | PASS（模板已改） | 自定义 Button Template 透明底/悬停 #182938，不再出现系统亮蓝方块 |
| B9 关闭按钮 | PASS（截图前次） | 22px 圆形卡片关闭样式，已从方形大块改为矢量叉号；有 hover 红圈规则 |
| B11 目录覆盖中间区域 | PASS | 窗口 rect (18,66)-(1689,975)，中间区域(20,68)-(1687,973) 外扩2px，5列居中 |
| C1 三屏/两屏/单屏循环 | PASS | `carddesk-layout-smoke.ps1` 全通过 |
| C2 布局持久化 | PASS | 同脚本覆盖 |
| C3 翻页 next/prev | PASS | 同脚本覆盖 |
| C4/C5 关闭后动态分栏/span | PASS | 回归脚本 + 先前关闭2→1卡记录 |
| C6 reset | PASS | 同脚本 |
| D1 已知应用切换 | PASS | dsh/notepad/code/terminal 切换通过 |
| D2 目录动态应用切换 | PASS | 修复 dynamic ModeTarget；Calculator AUMID 切换成功 |
| D3 动态 AppKey 持久化 | PASS（本轮） | SettingsStore.Load 先 RefreshInstalledTargets；AppKey canonical lowercase；重启后保留 |
| D4 重复应用保护 | PASS（静态） | AppPicker usedKeys 排重 |
| D6 关闭中间卡后添加应用 | PASS | 早前回归：关闭2→1卡后 AddCard target=2 不覆盖 Clash |
| D7 Chromium/Tauri/Win32/UWP 适配 | PASS（部分） | Calculator UWP 通过 ApplicationFrameHost 匹配；其余见开放项 |
| D8 循环模式自动轮转 | PARTIAL | 字段/开关/定时 tick/设置 UI/命令已实现；interval 1min 自动轮转未跑满1分钟（计划下轮） |
| E1 focus | PASS | DSH focus 客户区 28..1678 × 108..964 |
| E2 focus返回 | PASS（脚本） | carddesk-layout-smoke 通过 |
| E3/E4 detail/fullscreen/return | PASS | `detail:0` DSH win (-7,0)-(1713,1073)，顶部 shield on；return 恢复 |
| F1 设置关闭无黑卡 | PASS | 新增模态命令 timer；settings → closesettings 成功 closed accepted=False |
| F2 Win+Shift+S 黑卡修复 | PASS（前轮） | 50ms backdrop guard 日志/实测 |
| F3 托盘固定 | 未做（本轮） | 已有功能，下轮执行 |
| F5 Ctrl+Alt 快捷键 | 未做（本轮） | 已注册；下轮执行 |

## 本轮回归命令与结果
- `powershell.exe -File tests/carddesk-layout-smoke.ps1` → **37 项全部 PASS**（更新了客户区对齐后的宽度断言，并用 `detail:0` 显式进入详情）。
- `--command appcatalog` → 日志 `AppCatalog: raw=125 filtered=125`，窗口可见并覆盖中间区域；`closeappcatalog` 成功关闭。
- `--command cyclemode:15` → settings `CycleModeEnabled=True, CycleIntervalMinutes=15`；`cyclemode:off` → `CycleModeEnabled=False`。
- Calculator 动态 AUMID 切换 → `ApplyConfig: completed 应用已切换`，三屏保持 `dsh,microsoft.windowscalculator_8wekyb3d8bbwe!app,clash`；`mode:default` 恢复。
- `settings` → `closesettings` → 日志 `Settings: dialog closed accepted=False`；无命令残留。
- 收尾状态：cards=dsh,edge,clash；layout=three；mode=default；cycle=False；无打开的设置/目录窗口；bin junction 已恢复。

## 第二轮（自动目标 round 1/12）

自动布局/页面/详情回归复跑：**37/37 PASS**。

| 用例 | 结果 | 说明 |
|---|---|---|
| D8 循环模式到点轮转 | PASS | `cyclemode:1` 后发现原实现把 `1` 误判为开启，修复后实测 65s：`CycleMode: rotate mode default -> programming interval=1m`，卡片自动变为 dsh/code/terminal。之后 `cyclemode:off` + `mode:default` 恢复。 |
| D2 动态目录应用 | PARTIAL | 输入 AUMID 小写 key 能保留并启动；直接传 `calculatorapp` 证明过程名不是有效启动 key（会 Launch error），这是错误用法，动态 key 应是 AppsFolder AppID。Calculator AUMID 之前通过。 |
| F3 托盘命令/固定 | PASS | `tray` 生成系统托盘窗口 0x5004A0；`pin:/unpin:` 增删 Pin 并写 settings；`closetray` 后窗口关闭。默认 `volume,clash,network` 恢复。 |
| F5 切换应用选择器 | PASS | 新增 `switchapp` 命令打开真实 AppPicker；新增 `closepicker` 命令可用命令关闭模态。AppPicker 新增搜索框，动态已安装应用通过 `GetAllTargets()` 列表。 |

### 本轮发现并修复
1. `cyclemode:1` 被当作 on/true 分支短路，interval 仍保持旧值；移除 `"1"`/`"0"` 的布尔别名，数字一律作为分钟并 clamp 1–240。
2. 增加 `cyclemode` 真正时间验证后发现初始值为0、保存被旧值覆盖的问题；通过实测 65s 轮转确认修复生效。
3. AppPicker 原本不能由命令打开/关闭；新增 `switchapp` / `closepicker`，并新增按名称/Key 实时过滤的搜索框。
4. `AppCatalog.GetAllTargets()` 之前只返回静态 7 项，导致 AppPicker 与最近应用只能看到静态目标；改为 `All.Concat(_dynamicTargets.Values)`，所有开始菜单应用进入动态列表。
5. 去掉 Calculator 专用的 `calculatorapp`/`applicationframehost` pattern 硬特判，改用 UWP package prefix/package 通用匹配规则（`ApplicationFrameHost` 窗口仍按标题名和 package prefix 通用匹配；若后续出现失败将改由 AUMID 解析进程名）。
6. 增加 `closepicker` / `closetray` 命令，补齐自动化能关闭模态浮窗的能力。

### 未解决/下轮
- UWP Calculator 在当前应用列表中有时通过 app frame、有时处于已有 Clash/设置窗口；需下一轮用更多 UWP 应用（Settings/WPS/记事本）验证通用匹配规则。
- 应用选择器目前仅命中动态 target key 或 label；搜索框可用，但尚未做虚拟化（125项 StackPanel）。
- 目录图标缓存耗时与更多应用图标。
- 托盘实际下拉 UI 手动视觉验证。

## 第三轮（自动目标 round 2/12：跨应用通用适配）

| 用例 | 结果 | 证据 |
|---|---|---|
| D7 Win32 KnownFolder GUID 启动 | PASS | Notepad AppID `{1AC14E77-...}\notepad.exe` 启动日志解析为 `C:\WINDOWS\system32\notepad.exe`，attach hwnd 0xAB0970 |
| D7 Win32 x86 GUID 启动 | PASS | 360压缩 `{7C5A40EF-...}\360\360zip\360zip.exe` 解析为 `C:\Program Files (x86)\360\360zip\360zip.exe`，成功启动 |
| D7 标准对话框类窗口管理 | PASS | 移除 WindowManager 对 `#32770` 的全局排除后，360压缩窗口 0x1407E0 class `#32770` 成功 attach；三屏保持 dsh/360zip/clash |
| D7 UWP ApplicationFrameHost 匹配 | PASS | Settings AUMID → ApplicationFrameHost 标题回退匹配，启动时 attach `0x5E0AE6` class `ApplicationFrameWindow`，卡片为 Settings |
| D7 UWP WinUIDesktopWin32WindowClass | PASS | Photos AUMID → attach `0x65081E`，完成应用切换 |
| D7 非路径 Shell AppID | PARTIAL | Explorer/ControlPanel 的 AppID 能走 shell:AppsFolder，但这两个 shell 虚拟入口没有独立可 attach 的旧式窗口；其余 UWP/Win32 均通过 |
| A/C 回归 | PASS | `carddesk-layout-smoke.ps1` 37/37 PASS |

### 本轮修复
1. `ResolveKnownFolderPath`：解析 `{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}`（System32）、`{6D809377-6AF0-444B-8957-A3773F02200E}`（Program Files）、`{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}`（Program Files x86）、`{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}`（SysWOW64）及 Windows 目录，解决 57 条已知文件夹 AppID 的启动 Win32Exception。
2. 非路径/非AUMID AppID（如 Microsoft.Windows.Explorer / Microsoft.Windows.ControlPanel）走 `aumid:` → `shell:AppsFolder` 兜底。
3. 新增 `AppCatalog.MatchesAnyWindow`：UWP AppKey 支持 SystemSettings 中文/英文标题匹配，ApplicationFrameHost 按目标显示名匹配（Settings/Calculator 等），删除逐应用硬编码。
4. WindowManager 不再全局排除 `#32770`，360 压缩等标准 Win32对话框窗口可被管理并进入卡片。

### 当前状态
- 最终恢复：`cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`；无 fatal/Command error；回归通过。

## 第四轮（自动目标 round 3/12：图标解析、缓存与本地化 UWP 匹配）

| 用例 | 结果 | 证据 |
|---|---|---|
| B4 目录图标策略 | PASS（改进） | KnownFolder GUID AppID（例如 `{1AC14E77-...}\notepad.exe`）的图标目标通过 `AppCatalog.ResolveKnownFolderPath` 解析成真实 exe，不再拿 shell GUID 路径硬解析造成无图标回退首字 |
| B1 目录首次打开性能 | PASS | 重启后 `--command appcatalog` 到日志 `AppCatalog: raw=125 filtered=125` 约 **109ms**（已有图标缓存）；打开目录窗口与关闭命令均可用，未出现异常 |
| AppPicker 打开性能 | PASS（测量） | `switchapp` 命令发出到 `CardDesk` 进程响应约 253ms；AppPicker 用 `closepicker` 关闭后无命令残留、进程 Responding=True |
| D7 系统应用 KnownFolder | PASS | 追加 `msinfo32.exe` KnownFolder GUID → 解析 `C:\WINDOWS\system32\msinfo32.exe` → attach hwnd `0x220840` class `#32770` |
| D7 Windows Security（UWP 本地化标题） | PARTIAL | AUMID `Microsoft.Windows.SecHealthUI_cw5n1h2txyewy!SecHealthUI` 在 ApplicationFrameHost 下显示本地化标题 `Windows 安全中心`；匹配函数对实机窗口可通过反射验证，但受系统安全 UI 重启时序/延迟影响，启动后 8 秒窗口枚举仍偶发未 attach，记为后续需要扩展等待/异步匹配。 |
| 回归 | PASS | 最终复跑 `carddesk-layout-smoke.ps1` **37/37 PASS** |

### 本轮改动
1. `Models.cs`：`ResolveKnownFolderPath` 公开给 `InstalledAppService.ResolveIconTarget`，开始菜单 GUID AppID 的图标从真实 exe 取（通用解析，不逐应用特判）；此前 57 条 KnownFolder 条目图标会走 `shell:AppsFolder\{GUID}...` 失败回退首字。
2. `Models.cs`：`MatchesAnyWindow` 对 UWP AUMID 不再只认 `SystemSettings` 和 `ApplicationFrameHost == 目标名`；增加 AUMID `!` 后 app 部分→进程名匹配、package 部分→进程名匹配，以及 ApplicationFrameHost 本地化标题场景的 package-prefix 安全回退（用于 `Windows 安全中心` 这类标题与英文显示名不一致的系统 UWP）；仍不针对某个应用写死名称。
3. 确认目录 UI 已全部样式完成、应用目录打开/关闭命令可靠；`AppCatalog` 日志只在首次启动扫描时记录一次属于缓存设计，并非故障。

### 当前状态
- 最终恢复：`cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`；无 fatal/Command error；37/37 回归通过；Get-StartApps=146、目录 filtered=125。

## 第五轮（自动目标 round 4/12：UWP 晚到窗口与真实帧匹配）

### 发现的真实根因
`Windows Security` 的 `ApplicationFrameHost` 窗口标题是本地化 `Windows 安全中心`，但 `RefreshInstalledTargets()` 会把动态 target 的 label 更新成 `Windows Security`。此前本地化回退只看 `expected.Contains(".windows")`（依赖旧的临时 label），所以在真实运行中匹配返回 False，15 秒后仍 `missing`。用独立探针复现：
- before refresh label=`microsoft.windows`，match=True
- after refresh label=`Windows Security`，match=False

### 修复
- `Models.cs` 的 `MatchesAnyWindow` 的 ApplicationFrameHost 回退改为依据 AppID 本身的不可变身份（`!` 后 app 部分 + package 部分 + 下划线包结构），不再依赖会刷新的 marketing label；保留标题同名直接匹配，无任何应用专用名称硬编码。
- `DeskController.ApplyConfigurationAsync` 的 UWP/冷启动等待由 **8 秒 → 15 秒**，轮询间隔从 350ms → **200ms**；普通应用仍命中即立即 attach，不会白等。

### 实测结果
- Windows Security AUMID 再次切换：`ApplyConfig: handles=0x304E8,0x300848,0x4065E`，立即 attach `0x300848`（class=`ApplicationFrameWindow`），**PASS**（之前数轮为 PARTIAL）
- `carddesk-layout-smoke.ps1` 最终复跑：**37/37 PASS**（一次运行出现瞬时 Access denied，清理后重复运行全通过）
- 无 fatal / Command error / Exception

### 最终状态
- `cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`；junction 已恢复；CardDesk 与 EdgeGlide 正常响应。

## 第六轮（自动目标 round 5/12：chrome 通用判定试验与回退）

### 尝试
- 目标：探索不依赖 `NativeChromeClasses` 类名清单的原生标题栏/自绘 chrome 通用判定，避免逐应用硬编码。
- 方案：按 `WS_CAPTION + WS_THICKFRAME` 判定原生 framed 窗口（保留原生标题栏与边框），Borderless 的 Chromium/Tauri/360zip 继续 custom chrome。
- 实测：Notepad 被识别为 `custom=False` 并 attach 成功（WindowManager 日志正常），但既有布局测试与窗口管理语义认为它已不符合卡片内容规格，出现 Notepad/Code 窗口识别/第二页回归失败。
- 结论：**回退**该启发式判定，恢复 `CustomChrome = !NativeChromeClasses.Contains(candidate.ClassName)` 的已验证行为；避免为了保留原生标题栏破坏已验证的卡片管理语义。

### 回归
- 回退后重新部署并复跑 `carddesk-layout-smoke.ps1`：**37/37 PASS**。
- 当前无 fatal / Command error / Exception；最终仍保持 `cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`。

### 后续建议
- 保留原生标题栏需先让布局检测/测试理解“原生窗口 = 含标题栏的完整窗口 rect”与“custom = 内容填满 body”的差异，并单独做视觉回归后再改进；本轮不冒险破坏现有已验证路径。

## 第七轮（自动目标 round 6/12：原生 chrome 通用判定并回）

### 根因确认
上一轮回退的真正原因是回归脚本 `Get-TiledWindows` 只接受 `Style == 0x96000000` 或特定 ConsoleWindowClass；native framed Notepad 的原始窗口样式为 `0x14CF0000`，被测试辅助错误过滤，并非真实布局不兼容。

### 改动
- `tests/carddesk-layout-smoke.ps1`：`Get-TiledWindows` 扩展到任何“可见、带标题、属于受管应用且具经典标题栏+高宽合理”的 native framed 窗口（保留系统类/隐藏窗口/浮层过滤），不再只识别 custom 风格。
- `WindowManager.cs`：恢复并正式采用通用判断 `IsNativeFramedWindow`：`NativeChromeClasses`（ApplicationFrameWindow/Console/CASCADIA）或原始样式同时含 `WS_CAPTION + WS_THICKFRAME` 时保留原生 chrome（`custom=False`）；Chromium/Tauri/无边框弹窗保持 `custom=True`。没有新增任何应用名特判。

### 验证结果
- Notepad attach：`class=Notepad custom=False style=0x14CF0000->0x14CF0000`，窗口 rect `28,76–555,965` 正常；Code 自带原生标题栏窗口同样 `custom=False`。
- 360压缩 `#32770` 原始样式无 `WS_CAPTION`（0xB60B004C）仍为 `custom=True`，保持原有裁切行为。
- DSH (`Chrome_WidgetWin_1 custom=True`)、Edge（msedge custom=True）、Clash（Tauri Window custom=True）行为保持不变。
- 全量 `carddesk-layout-smoke.ps1` 复跑：**37/37 PASS**。
- 无 fatal / Command error / Exception。

### 最终状态
- `cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`；CardDesk pid 16124、EdgeGlide pid 16196，均 Responding=True。

## 第八轮（自动目标 round 7/12：Chromium 类窗口判定修正与冷启动 Electron 实测）

### 实测发现
动态切换开始菜单 `Cursor`（Electron/Chromium，AppID `Anysphere.Cursor`）：
- 首次启动冷启动慢，ApplyConfig 15 秒结束时尚无窗口，之后 OnTick `AdoptPendingTargets` 成功接管（通用晚到窗口逻辑生效）
- 但新的原生 framed 样式判定把 `Chrome_WidgetWin_1` 的 0x14C70000 caption 样式误判为 `custom=False`，会让 Chromium/Electron 卡面失去去标题栏处理

### 修复
- `WindowManager.IsNativeFramedWindow` 对 `Chrome_WidgetWin_1` 始终返回 false（保持 `custom=True`），按窗口框架类（非应用名）泛化；原生 Notepad、Game 等 classic framed 仍保留 native chrome。
- 实测 Cursor 二次切换：`Attach: hwnd=0x7C0E56 class=Chrome_WidgetWin_1 custom=True style=0x34C70000->0x96000000`；DSH/Edge/Clash/Notepad 的行为不变。

### 其他实测
- OneDrive（`Microsoft.SkyDrive.Desktop`，shell AppsFolder 标识）可启动到后台，但没有顶层可管理主窗口 → 属应用自身无主窗口边界，不是 CardDesk 适配 bug。
- `carddesk-layout-smoke.ps1` 复跑 **37/37 PASS**。
- AppPicker 实测 `switchapp` 命令 drain 约 **130ms**，`closepicker` 约 **72ms**（PowerShell 命令行写入/消费路径），进程响应正常。

### 最终状态
- `cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、pins=`volume,clash,network`。

## 用户 UI 优先修复（第 8/9 轮自动目标中途插入）

### 1. 切换卡片弹窗统一主题风格
- `AppPickerWindow` 重构为无系统边框的圆角弹窗：`WindowStyle=None`、`AllowsTransparency=true`、22px 圆角 `Border`、主题描边 `#243645`、内边距 20/18/14/18。
- 列表重构为回收虚拟化 `ListBox`（`VirtualizationMode.Recycling`），同时保留搜索框实时过滤与全部动态 AppCatalog 目标。
- 禁用 ListBox 内建滚动条，改用 5px 圆角浅色轨道 `#F2F5F8` + 灰色滑块 `#8C97A3` 自绘滚动条；滚轮 delta/12 慢速滚动并同步滑块。
- 屏幕实测：切换应用弹窗 rect `643,209–1063,819`，`ex=0x80008 layered=true`，截图可见圆角外框、细长滚动条、深色列表。

### 2. 底部最近应用悬浮显示应用名
- `DeskView.UpdateTooltip` 的 `recent:` 分支改为读取 `State.RecentApps` 中对应项 Title，显示具体应用名称（例如 DeepSeek Harness / 浏览器 / 网络 / Code）；缺失回退显示 AppKey。

### 3. 移除卡片标题栏最小化按钮
- 删除标题栏的最小化绘制、命中区域、hover key、tooltip 与点击处理；卡片中只保留 切换应用、添加、关闭 三个按钮，自动、正确的布局不再需要手动最小化。
- 切换应用时旧窗口继续通过 `Detach(...,minimize:true)` 作为后台最小化窗口，卡片内仍只显示当前选中的应用；未改动该后台切换语义。
- 剩余按钮位置重新收紧（切换/添加/关闭中心从 right-104/76/20 调整为 -92/-64/-20 对应命中区），标题可用宽度从 `card.Width-46-118` 调到 `-88`。

### 验证
- `carddesk-layout-smoke.ps1` 复跑：**37/37 PASS**。
- 最终无 fatal / Command error / Exception；`cards=dsh,edge,clash`、layout=three、mode=default、cycle=False/1、pins=volume,clash,network；junction 已恢复。

## 用户 UI 第二轮修复：底部只保留最近应用、固定项稳定、高亮当前卡片

### 改动
- 移除底部“快速设置”区域：不再绘制 AI 对话 / 浏览器 / 重置网格 三个按钮，也不再占用命中区和宽度；`DrawRecentDock` 直接接在情景模式之后。
- 最近应用 dock 固定项：通过 `RefreshRecentApps` 始终加入 AI 对话（dsh）与浏览器（edge）作为固定入口，应用目录仍是最左独立按钮，不再因为窗口未打开而消失。
- 去重：用 AppKey + 语义桶（dsh/edge/clash/explorer/terminal/code/notepad）双重去重，修复同一 explorer/msedge/dsh 因多个动态 target 同时匹配造成最近应用重复图标。
- 稳定顺序：固定项顺序固定（应用目录 → AI 对话 → 浏览器），其余打开应用按语义桶优先级（clash → explorer → terminal → code → notepad → 其它）和 AppKey 稳定排序，绝不随 tick 的集合哈希顺序或点击最近重排晃动。
- 当前高亮：`RecentAppItem.IsActive` 依据 `SelectedCardIndex` 对应 `Card.AppKey` 设置；改绘制后三屏选中卡片 0（DSH）时 AI 对话图标橙色描边高亮，选中卡片 1（Edge）时浏览器图标橙色描边高亮，切换动作即时生效。
- 验证截图：24px/40px 命中区与实际绘制一致；最近应用 dock 固定 5 个图标（目录/对话/浏览器/网络/文件），无重复 DeepSeek Harness 或浏览器。

### 回归
- `carddesk-layout-smoke.ps1` 复跑：**37/37 PASS**；无 fatal / Command error / Exception。
- 最终状态：cards=dsh,edge,clash、layout=three、mode=default、cycle=False/1、pins=volume,clash,network；junction 已恢复，installedDll 19:55:14。

## 用户 UI 第三轮修复：最近应用点击联动、同卡片切换裁剪与 PowerShell 蓝线

### 改动
1. **最近应用点击联动**（`DeskController.OpenRecentApp`）：
   - 未选中的最近应用：只将卡片选中到对应槽位，不放大（三卡仍三卡，最近应用橙色高亮同步切换）。
   - 已选中的最近应用：`EnterFocus` 放大该卡片到全部卡片区域（focus）。
   - 不属于当前卡片的最近应用仍保留聚焦/启动行为。
   - 同时修正 `SelectCard` 的显式选中 override：记录当时前台窗口句柄，若前台未真正切换则不因 2 秒过期被错误拉回其他卡片（修复选中卡片 1 却把终端替换到卡片 0 的 race）。
2. **同卡片切换应用裁剪**：
   - `PositionManaged` 现在对 **native framed 窗口（PowerShell/Notepad 等）也设置 `ClipToCard` + 圆角 `ClipRect/ClipRadius`**，与 custom Chrome 窗口统一。
   - `WindowManager.Position` 的 region 逻辑从仅 `CustomChrome` 扩展到 `ClipToCard` 对所有窗口生效。
   - `UpdateCornerMasks` 同步包含 native 窗口（innerTop=card.Top+WindowInset，client 用 GetWindowRect），避免遮挡圆角失效。
   - 实测 native PowerShell 窗口 `GetWindowRgn=3(RGNDR_COMPLEXREGION)`，切换 terminal → notepad 后卡片 1 裁剪正确且不污染卡片 0。
3. **PowerShell 左侧蓝色竖线**：
   - 根因不是终端内容，而是 `DeskView.DrawCards` 给 native chrome 卡片额外画的左侧 accent 装饰条（4px、RGB 125/211/252）。
   - 删除该装饰竖条；PowerShell/Notepad/任意 native framed 窗口左侧不再出现蓝线。验证截图像素由 (124,209,250) 变为暗色背景。
4. **回归测试辅助**：
   - 修正 `carddesk-layout-smoke.ps1` `Get-TiledWindows`：增加 `IsIconic` 字段，避免将已最小化后台窗口误判为卡片 tiled 窗口。

### 验证
- 最近应用第一次 `recentapp:edge`：三卡保持原尺寸，仅选中卡片 1；第二次：Edge 放大为 `21,66–1685,971`，DSH/Clash 最小化。
- 同卡片切换：`selectcard:1` → `switchapp:terminal`（选中=1）结果 `dsh,terminal,clash`；再 `notepad` 结果 `dsh,notepad,clash`，不污染卡片 0。
- PowerShell 窗口无左侧蓝条；native 窗口四角被 `RGNDR_COMPLEXREGION` 裁剪。
- `carddesk-layout-smoke.ps1`：**37/37 PASS**；无 fatal / Command error / Exception。

### 最终状态
- `cards=dsh,edge,clash`、`layout=three`、`mode=default`、`cycle=False/1`、`pins=volume,clash,network`；CardDesk pid 18696、EdgeGlide pid 3244；junction 已恢复；installedDll 22:07:21（最新 build 时间戳以部署目录为准）。

## 用户 UI 修复：拖动分隔条右侧不再出现橙色异物

- 原因：`DeskView.DrawSplitters` 在拖动/悬停时把分隔把手画成 6×86 的橙色胶囊 + 3 个黑点，紧贴右边卡片左边线，视觉上像异物。
- 修复：把把手改成中性细线风格（常态 1×44，拖动/悬停 2×54，颜色 #7A90A4），**移除橙色高亮块与三个黑点**；拖动时的列宽提示 pill 保留，吸附逻辑/命中区域不变。
- 验证：`carddesk-layout-smoke.ps1` 复跑 **37/37 PASS**；无 fatal / Command error / Exception；最终状态恢复默认 three/default/dsh,edge,clash，junction 已恢复，installedDll 22:44:52。

## 用户反馈“还是有”：彻底移除分隔条拖动把手与浮动提示

- 根因：上一次仅把分隔把手改为中性色，仍保留 1/2px 竖线以及拖动中间的「x / y 列」橙色描边 pill，视觉仍像右边卡片左边线上的异物。
- 修复：`DeskView.DrawSplitters` 不再绘制任何分隔把手、竖线、黑点或「列」提示 pill；只保留两卡之间的空白间隙，间隙仍可拖动并按 12 列网格吸附改变宽度。
- 验证：重新构建发布并重启（installedDll 22:52:31，pid 6704）；`carddesk-layout-smoke.ps1` **37/37 PASS**；无 fatal / Command error / Exception；最终默认状态 dsh,edge,clash / three / default / cycle=False/1，junction 恢复。

## 发现并修复的阻塞项
1. 应用目录原生 Button 模板导致 hover 出现系统方块高亮 → 改为自绘圆角透明 Template。
2. 设置/目录模态 ShowDialog 阻塞 `ProcessCommandFile`，导致测试与自动化不能关闭模态窗口 → 新增 350ms 低优先级 `_commandTimer` 在模态打开时执行命令。
3. 应用切换/添加仅支持 7 个硬编码 `AppCatalog.All`，任意开始菜单应用会处于无 target 状态 → 新增 InstalledAppService → dynamic ModeTarget、SettingsStore 启动补齐、AppPicker 列出全部已安装应用。
4. Dynamic AUMID 首次切换时 Calculator 属 ApplicationFrameHost，未被旧 process pattern `calculator` 命中 → 加入 packagePrefix/package 名称等通用匹配规则，UWP 窗口 attach 成功。
5. AppKey 写入曾保持用户输入大小写，与动态 target 小写 key 不一致 → canonical lowercase。

## 非阻塞/待下轮
- 托盘下拉与固定项验证
- 循环模式实际到点轮转（需 ≥1 分钟真实/加速时钟验证）
- 目录目录图标缓存/性能测量
- 长时间多应用并发适配、DWM 边界、更多 UWP 应用

## R12：通用应用解析与全目录入卡

- AppPicker：虚拟化滚动器启用，滚轮 delta/12 慢速滚动，主题轨道/滑块与偏移同步；截图验证从 AI 对话首屏滚动到底部 WPS Office / WSL / WSL Settings / Xbox Console Companion / Yuanbao，行模板改为真实 InstalledIconSource 图标 + 纵向标题/副标题，无重叠。
- `AppCatalog.GetCardPickerTargets()`：123 个去重可选目标（排除 CardDesk 自身、同一可执行/应用身份别名；原 132 目标）。
- 新 `WindowIdentityReader`（AUMID + 进程镜像路径）、`ShortcutExecutableResolver`（开始菜单 lnk 目标/AppUserModelID）、`ApplicationWindowResolver`（身份评分，无 broad ApplicationFrameHost 跨应用标题误配）。接入 FindTargetCandidate / AdoptPendingTargets / CleanupOrphanManagedWindows / RefreshRecentApps / FocusOrLaunchApp。
- WindowManager：`WS_CAPTION` 自绘/原生判定改为包容固定尺寸 Win32 dialog；Chrome_WidgetWin_* 类→Electron CropTitlebar；`DeskSlot.AppIcon` 真实图标；动态窗口类别回退目录标签。
- 实测代表：Calculator UWP（直接 switchapp 动态 AUMID 启动、ApplicationFrameWindow 被正确 attach、卡片可正常显示）；Character Map（GUID known-folder key dynamic、启动 `C:\WINDOWS\system32\charmap.exe`，固定尺寸 native 窗口正确挂入并裁剪）；Paint（`mspaint.exe` 动态 key 成功启动 MSPaintApp 并 attach）；Anysphere.Cursor（非可执行 AppID，通过开始菜单 lnk 映射到 Cursor.exe，正确 attach Chrome_WidgetWin_1，显示 CardDesk 自绘标题栏与真实图标）。
- 回归：默认 dsh,edge,clash + three 下 `carddesk-layout-smoke.ps1` **37/37 PASS**（exit 0），无 fatal/Exception；最终状态 dsh,edge,clash / three / default / cycle=False/1，CardDesk pid 30424、EdgeGlide pid 14612，installedDll 23:27:15，junction 待恢复后说明。

## R13：启动器子进程追踪、模态选择验收
- 启动追踪：ApplyConfigurationAsync 在冷启动前缓存现有窗口快照，TryLaunch 记录新进程 PID；每 200ms 轮询用 NtQueryInformationProcess 读取父 PID 链（保留已退出启动器 PID 至本轮 finally），只把本次启动产生的后代新顶层窗口归属给未解析卡槽；RefreshLaunchCandidates 与 FindTargetCandidate 统一接入。不将其他应用的新窗口当作目标。
- 启动器辅助程序验证：临时 WinForms fixture Launcher.exe 启动 child\ChildUI.exe 后立即退出；CardDesk 日志 `LaunchOrphanWindow: ... launcher.exe hwnd=0x1120A86 pid=25728` → `Attach ... WindowsForms10... custom=False` → `ApplyConfig: completed 应用已切换`。随后 `closeapp` 使 ChildUI 进程退出，恢复 `mode:default`，清理临时 fixture。
- 模态添加/搜索验证：`openaddpicker` → `pickerfilter:画图` → `pickerchoose:{1AC14E77-...}\mspaint.exe`；Paint 在关闭状态下冷启动（pid13748），日志 `ApplyConfig: handles=...,missing,missing,missing` → `Launch mspaint.exe` → `Attach hwnd=0x2405C8 class=MSPaintApp` → `卡片已添加`；settings cards 增加第二页（6 槽）且 page=1。
- 动态应用关闭：`selectcard:3` → `closeapp` 后 mspaint 进程消失，返回默认后仍 Gone；smoke 内 app close 也正常。
- 验证其它：快照启动前存在窗口、启动器退出后父 PID 链仍归属；X64 Shell 等代表已在 R12 验证。桌面截图期间锁屏，未发送任何输入；以上结论来自进程/日志/状态检查并具有运行时证据。
- 最终回归 `carddesk-layout-smoke.ps1`：**37/37 PASS**（exit 0），无 fatal/Command error/Exception；最终 cards=dsh,edge,clash、layout=three、mode=default、cycle=False/1；CardDesk pid 20064、EdgeGlide pid 1772 Responding=True；installedDll 23:39:10；junction 已恢复。

## R14：微信 Qt 自绘壳、受限小窗居中与后台窗口残留修复
- **现象与根因**：微信主进程窗口类 `Qt51514QWindowIcon`，登录前小窗原生样式带 `WS_CAPTION|WS_THICKFRAME`，`IsNativeFramedWindow` 误当作原生框，原生标题栏（以及登录后的 Qt 自绘标题栏最小化/最大化/关闭）没有由 CardDesk 接管；Qt 对窗口尺寸有约束（`SetWindowPos` 请求整张卡片大小时仍维持自然尺寸 432×581 物理像素 = 286×387 DIP），被放到卡片左上；原逻辑还把尺寸差当 Fullscreen 触发 F11 退出请求。
- **通用修复**：
  - `WindowManager.IsSelfDrawnQtClassName`：Qt5/Qt6 `*QWindow*` 自绘壳统一走 custom chrome（不硬编码 Weixin 标题/AppID/进程名）；`ApplyCustomChrome` 剥离 caption/min/max 原生控件，CardDesk 标题栏提供应用图标、名称、分类、切换/添加/关闭按钮。
  - `RepositionAll` 对 `Chrome_WidgetWin_*`、Qt `QWindow*` 等自绘壳 `CropTitlebar=true`，通过窗口 region 裁掉 Qt/Chromium 自绘标题栏 42 DIP。
  - `WindowManager.Position`：尝试放到卡片槽位后若实际外框比目标小（被应用强制自然尺寸），记录 `IsSizeConstrained/NaturalWidth/NaturalHeight` 并在目标卡片区域内水平垂直居中；后续 tick 保持自然尺寸直接居中，不再每帧重复请求 resize/居中造成抖动；不再误报 native fullscreen F11。日志新增 `Position constrained center: hwnd... natural=WxH -> target=... (was ...)`。
  - **后台残留遮挡**：切换后原 Edge 被 SW_MINIMIZE 仍保留一份 stale DWM 画面（`IsIconic=true` 但桌面像素仍为浅蓝），盖住 WeChat 的卡片标题区域。`WindowManager.Detach(minimize:true)` 增加 SW_HIDE，并将 `_backgroundMinimized` 传入 `TrackHiddenBackground`，`GetCandidates(includeMinimized:true)` 包含已跟踪隐藏后台句柄，`ApplyConfiguration` / EnterFocus / SelectCard / Exit 恢复路径补 `!IsWindowVisible` 分支。来回切 WeChat→Edge→WeChat 成功恢复隐藏句柄且不留 ghost；Edge 状态实测 `vis=False iconic=True`。
- **验证**：
  - 登录前入口窗口（小卡片，286×387 DIP）之前 DWM 物理外框 `894,114–1316,685`（卡片中间区大约 x884..1675），左上对齐。部署新构建后小尺寸自然窗转换路径被实际测试：强制固定 320×380 的 WinForms fixture 附加后日志 `Position constrained center: hwnd=0x1C20774 natural=320x380 -> target=884,114,791x1333 (was 884,114)`，截图 visually centered（固定面板在中间卡片中央）；3 秒后该日志仍仅一次，确认不重复 resize/recenter；fixture 经 `closeapp` 真正退出。说明：原样微信入口页在最后一次截图前已由用户点击登录切换到了主窗；原始小窗本身未再次登录/登出（避免凭据/隐私操作），其自然尺寸拒绝 resize 与已被修复的 WinForms fixture 走同一 `IsSizeConstrained` 逻辑。
  - 登录后微信主窗 `0x31067E` `Qt51514QWindowIcon` 样式 `0x96C70000->0x96000000 custom=True`，截图确认卡片内仅 CardDesk 自定义头部（绿色微信图标 + Weixin / 微信 + 切换/添加/关闭）并裁掉 Qt 标题栏，无原生最小化/最大化/关闭；WeChat→Edge→WeChat 往返后头部稳定，Edge 隐藏不再遮挡。
  - `carddesk-layout-smoke.ps1`：**37/37 PASS**（exit0）；无 fatal / Command error / Exception。
- **最终状态（尊重用户当前使用）**：恢复为 `cards=dsh,{6D809377-6AF0-444B-8957-A3773F02200E}\Tencent\Weixin\Weixin.exe,clash`、`mode=custom`、`layout=three`、page=0、选中卡片2（WeChat）；CardDesk pid28248 Responding=True，EdgeGlide pid12440；installedDll 时间戳 00:55:41、大小324608，dist SHA256 与安装一致；junction 已恢复。临时 fixture / inspect 目录已清理。

## R15：最近应用切换出微信修复（按 01:06–01:07 日志）
- 用户操作日志：01:06:53 SelectCard index2 → 01:06:59 index0 → 01:07:03 index2 → 01:07:05 index1 → 01:07:49 index1；日志期间无 ApplyConfig，说明此前点击仅改变选中高亮，没有激活被覆盖的 WeChat。
- 根因：① 微信卡片不在某些固定最近项目（如 edge）的卡槽中，点击 `FocusOrLaunchApp` 把上一轮隐藏的后台 Edge 以原生窗口 SW_RESTORE 恢复为未管理浮窗压在 WeChat 卡片上；② `SelectCard` 仅 focus 模式激活目标窗口，桌面三卡点最近微信只调用 SelectCard 不高亮焦点；③ `MinimizeWindow` 只 SW_MINIMIZE 留下 DWM 残影。
- 修复：`OpenRecentApp` 记录 `RecentApp: key=... selected=... ...`；若应用不在任何卡槽，不再 FocusOrLaunchApp 松散浮窗，而是把目标 AppKey 写入当前选中卡片并走正常 ApplyConfigurationAsync（原选中应用进入受跟踪后台隐藏，仍可从最近恢复）；`SelectCard` 对所有可见桌面模式模式恢复被隐藏/最小化状态并 `_windows.Activate`（补 BringWindowToTop + SW_SHOW）；若目标在另一页则切换 CurrentPage；`WindowManager.MinimizeWindow` 补 SW_HIDE，`RestoreEverything` 对隐藏托管窗口 SW_SHOW。
- 验证：从 DSH 焦点执行 recentapp:WeChat → 日志 `RecentApp: key=... selected=0` + `SelectCard index=1`，Wx 窗口 foreground=True；recentapp:edge → `assign key=edge to selected slot=1` + `ApplyConfig handles=0x304E8,0x550528,0x4065E`，微信 vis=False、Edge 成为 managed custom=True 无松散浮窗；recentapp:WeChat → `assign ... slot=1` + `handles=0x304E8,0x31067E,0x4065E`，WeChat vis=True、Edge vis=False，foreground=True。截图确认微信卡可见、无被原生 Edge 遮挡、无原生标题栏按钮。
- `carddesk-layout-smoke.ps1`：37/37 PASS（exit0），无 fatal/Exception。最终恢复用户微信使用状态：cards=dsh,{knownfolder}\Tencent\Weixin\Weixin.exe,clash、mode=custom、layout=three；CardDesk pid10380 Responding=True，EdgeGlide pid1736；junction 已恢复，installedDll 01:17:18；日志新增 RecentApp 行为。

## R16：底部最近应用不得改写卡片归属（按 01:23 日志修正 R15）
- 日志证据：01:23:09 `RecentApp: assign key=clash to selected slot=2` → 01:23:19 Edge→slot2 → 01:23:23 Clash→slot0 → 01:23:28 DSH→slot2 → 01:23:31 Edge→slot2；最终 Cards 被轮换成 clash,dsh,edge。根因是 R15 将“未在卡片中的最近项”错误实现为写入当前选中 Card.AppKey（切换槽位）。
- 修复 `OpenRecentApp`：完全移除任何写入 `_settings.Cards[...] .AppKey`、MarkCustom、ApplyConfiguration 的最近项分支。现在先按已保存 Cards 找 homeSlot；找到则仅 `TouchRecentApp` + `SelectCard(homeSlot)`（bring-to-top/activation），必要时切到其所在页，不改变卡片绑定、位置、尺寸、当前模式。未绑定卡片的固定快捷项（如当前已无 Edge 卡）点击只提示“尚未固定到卡片，请用卡片标题栏的切换或添加”，`homeSlot=-1 action=no-card-change`，绝不恢复松散浮窗、不替换选中卡片。
- 恢复操作者此前被误改的布局为 `cards=dsh,{6D809377-...}\Tencent\Weixin\Weixin.exe,clash`、card mode custom/three；这是用显式 mode:default + selectcard:1 + switchapp:WeChat 恢复，不依赖最近 dock 写 Cards。
- 激活增强：`Native.ActivateWindow` 在当前 Foreground 线程与 UI 线程间临时 AttachThreadInput，再 BringWindowToTop/SetForegroundWindow；`WindowManager.Activate` 调它并输出 Activate focus pending 仅在失败时。实测从 WeChat 前台点最近 DSH → foreground=0x304E8 DSH；点 Clash → foreground=0x4065E Clash；点 WeChat → foreground=0x31067E WeChat；每次读取 settings.json 的 Cards ID 顺序均不变，键始终 dsh,weixin,clash。
- 未绑定 browser（当前 Cards 不含 edge）点 recentapp:edge → 日志 homeSlot=none action=no-card-change；所有 Cards ID/AppKey 不变、WeChat仍前台、Edge保持隐藏。
- 回归：`carddesk-layout-smoke.ps1` 37/37 PASS exit0；无 fatal/Exception。最终 CardDesk pid6040 Responding=True、EdgeGlide pid19164；junction 已恢复；dist 与安装 DLL hash 一致，installedDll 01:32:34；日志后续无 assign-slot。截图最终三卡 dsh/WeChat/clash 正常、微信前台。

## R17 多应用固定归属与满页翻屏实现记录
- 数据模型：`CardConfig.BoundApps`（最多3，有序固定归属）+ `AppKey`（当前卡片顶部显示应用）。旧settings的单一AppKey自动迁移；重复/超长被Normalize清理。Clone深复制。
- 路由：`CardPlacementPlanner.Plan(cards,currentPage,highlighted,buttonSlot)`。规则1占用卡<3先补空卡槽；规则2按钮卡优先，已满回退高亮有容量；规则3高亮满按C1..C3遍历第一可用；规则4全满向后找有容量屏或追加新屏（上限4屏）。
- 控制器：`PlaceNewApp` 统一添加、切换、最近未绑定；已绑定应用走`ActivateBoundApp`只更新该卡顶部并应用配置，保留card绑定和同卡其他应用。`OnCardAddRequested`不再提前把按钮卡设为高亮，pickers捕获`highlightedSlot`。`OpenRecentApp`不再提示未绑定（遵守容量路由）。
- 后台切换：同一卡可存3个应用，顶部切换时旧活动窗口进入跟踪隐藏后台，最近应用再点回。最近列表包含所有BoundApps，即使未运行也可调度。
- 界面：`DeskView.GetPageTabButtons` 底部绘画屏幕一..；HitKey `page:N`，MouseDown `PageSelectedRequested→GoToPage`。顶部1/2指示保留。
- 修复：AppCatalog ExplorerTarget改为`%WINDIR%\explorer.exe`；老冒烟脚本按规则1预期更新。测试工程`tests/CardDeskRuleTests`排除在主工程Compile/资源外。
- 实机最终状态：cards=[dsh], [WeChat,有道]=>有道, [clash], custom/three/page0，微信隐藏由CardDesk管理可恢复；CardDesk pid20956、EdgeGlide pid25068；安装DLL2026-12-27 03:20:47与dist hash一致，junction恢复。清理了我们启动的测试Code/Notepad/PowerShell/charmap/Explorer旧窗口及旧有道实例后重启干净有道。

## R50：微信声音提醒 + 数字角标

- 新增 AudioActivityMonitor（NAudio Core Audio）：每 100ms 轮询默认播放设备的进程音频会话，监听 Weixin.exe/WeChat.exe 的 AudioSessionState；仅在进程音频会话从 Inactive 变 Active 时算一次声音提醒（900ms 去抖），不读取、不录制、不改系统音量。
- 微信提示音触发时：工作台微信图标显示红色实心圆 + 淡灰外框/淡灰数字（AudioAlertCount）；右下角消息栏合并为一条“微信有新消息”；右上角 Toast 使用微信应用图标 + “您有一条新消息”，重复提醒刷新同一 Toast 而不堆叠。
- 微信窗口为当前前台窗口时不累计提醒次数（IsWeChatForeground）。
- 消息中心消息可点击：点击后清空该应用消息提示，关闭消息中心，并切换到对应应用。
- 实测：真实微信提示音 50ms 轮询日志从 0 累计到 7 次，右下角始终一条消息，工作台数字角标累计；微信前台期间不增加计数。

## 2026-12-29 R51：内嵌触摸板手势、HUD 与内存优化
- 内嵌手势服务启动；EdgeGlide 进程数 0；Precision Touchpad detected and Raw Input registered（日志）。
- HUD 左右两条透明竖条连续显示验证：亮度 72% 左侧太阳图标+橙色竖条；音量 72% 右侧喇叭图标+绿色竖条；切换后仍显示。
- 构建 0 警告 0 错误；CardDeskRuleTests 45 passed, 0 failed。

## 2026-12-30 内存驻留优化
- 空闲路径 GC/LOH compaction 与 SetProcessWorkingSetSize 移到每秒 OnTick 的 TrimMemoryIfIdle，避免仅在微信提示时触发；CardDesk 空闲维持约 5 秒周期。
- 渲染热路径消除高频 SolidColorBrush/Pen 临时分配，改为冻结静态缓存。
- Release 构建 0 警告 0 错误，CardDeskRuleTests 45 passed, 0 failed；最终部署哈希 E8EBB55D8EB504F43D50D34A4ACE203017BA1442DEC98F40A164EE3679747025。
- 20 秒空闲采样：Working Set 约 14–106MB（周期波动），Private Bytes 约 113–180MB；测试时 PID 30652 当前 WS 65.6MB、Private 148.4MB，进程响应正常，EdgeGlide 进程数 0。

## 2026-12-30 R52：里程碑 1 可靠性生命周期与崩溃恢复
- 统一关闭/退出事务（AttemptCloseAppInstancesAsync、RemoveCardTransactionAsync）；日志分级与 4MB×3 滚动；桌宠逐帧日志降为 DEBUG。
- 构建 0 警告 0 错误；规则测试 58 passed, 0 failed（新增 REC-01/02 恢复快照断言）。
- 正常退出：recovery.json 清除，任务栏恢复可见。
- 受控强制结束 CardDesk 再启动：Recover 恢复 7 个窗口（失败 0、跳过 0）并恢复任务栏，随后重新接管，新实例重建 recovery.json。
- 部署哈希 BB726A1E135BF7C9B5F73090F85E1299A677659333ABEC39296F3A6A09D8E2CD。

## 2026-12-30 R53：里程碑 2 可运维性（配置备份、自检报告、版本）
- SettingsStore 原子写入 + .bak + 启动备份 + 损坏回退；设置窗口显示版本并新增“生成自检报告”；SelfCheckService 生成 selfcheck.txt。
- 构建 0 警告 0 错误；规则测试 59/59 通过（新增 OPS-01）。
- 实机：Main: CardDesk v1.1.0；settings.json.bak / settings.startup-backup.json 生成；selfcheck 命令输出包含版本/进程/托管窗口/手势/恢复快照/配置摘要/日志归档；日志轮转已产生归档。
- 部署哈希 F5A6177694EEC7706ADCF7D65CC1E306B10774371CE08F060C25E2A01F4ED7BE。

## 2026-12-30 R54：里程碑 3 第一批（排除托管规则、显示器诊断、健康回归脚本）
- DeskSettings.ExcludedProcesses + 设置窗口输入区 + WindowManager 候选跳过 + 命令 exclude:。
- SelfCheck 增加显示器/DPI 与排除进程；启动日志输出 Display:。
- tests/carddesk-health-check.ps1：构建/测试/安装哈希/自检刷新/恢复快照/日志等级回归；实机 HC-03..11 全部 PASS。
- 构建 0 警告 0 错误；规则测试 63/63 通过；部署哈希 9A6E101D6313FDDE4AC383A8AA90DEBE91C5298A2C035D03D70E338E3C212195。
- 实机 exclude:notepad 测试：记事本窗口未被接管、未离屏；exclude: 清空后设置恢复。

## 2026-12-30 R55：里程碑 3 第二批（显示变化重排与健康脚本全量验证）
- DeskWindow 处理 WM_DISPLAYCHANGE：重新贴合主屏尺寸并调用 Controller.OnDisplayChanged() 重新布局卡片；命令 displayrefresh 可用于验证。
- 完整健康脚本（含构建）HC-01..11 全部 PASS；构建 0 警告 0 错误；规则测试 63/63 通过。
- 实机 displayrefresh 日志：Display: changed 1 屏 [\\.\DISPLAY1=2560x1600(primary)] DPI缩放=1.5。
- 部署哈希 72DC7E0C2D1D626BBE63C4D7832C3368507E6C143F84DF82197AFCB1EBF53E59。

## 2026-12-30 R56：里程碑 4 第一批（消息中心历史持久化与按来源静音）
- 新增 MessageStore：messages.json 原子保存、200 条上限、损坏回退、启动加载；“静音到达”消息不弹提示/不加未读但仍记录。
- DeskSettings.MutedMessageSources + 设置窗口“消息与免打扰” + 消息中心逐条静音按钮 + 命令 mute:。
- 自检增加消息中心字段（总数/未读/静音消息/静音来源），健康脚本新增 HC-12。
- 构建 0 警告 0 错误；规则测试 69/69 通过（新增 MSG-01..06，OPS-01 扩展）。
- 实机：消息保存、静音行为（未读 2→3 仅 QQ）、UI 静音按钮点击、重启后加载 4 条历史、HC-01..12 ALL PASS。
- 部署哈希 2A5701AB6BF57F108231210183C9C9BF61936635E98BF06F25169008363A7102。

## 2026-12-30 R57：里程碑 4 第二批（桌宠 provider 化）
- 新增 DeskSettings.PetAssetDirectory / PetPeekDirectory 与 PetProviders 解析（自定义优先、内置回退）；DesktopPetService.Reload 可即时重载状态图与偷看图。
- 设置窗口新增“桌面宠物”区域（两个目录输入框、选择/清除按钮）；命令 petassets: / petpeeks:；自检附带自定义目录。
- 构建 0 警告 0 错误；规则测试 74/74 通过（新增 PETPROV-01..05）。
- 实机：自定义素材/偷看图目录加载成功（source=自定义素材 + 自定义偷看图），无效目录 WARN 回退，清空恢复自动；品红色偷看图截图确认实际渲染；HC-01..12 ALL PASS。
- 部署哈希 414E339FC96E862EEBFEA5A93DE2EE04AAF6E9CAD10A05F1AAA8C4610A15563F。

## 2026-12-30 R58：里程碑 4 第三批（可自定义情景模式 + 桌宠多帧绘制修复）
- CustomScenarioMode / CustomScenarioModes（校验、上限 2、名称 6 字、保留 id、解析 Target）；DeskSettings.CustomModes + 当前情景匹配；ScenarioModes 动态注册表；底栏按钮宽度自适应。
- 设置窗口“自定义情景模式”（添加当前桌面 / 删除 / 保存）；命令 addmode:/delmode:/modes；控制器构造与保存后注册，ApplyMode/循环/标签支持自定义。
- 修复 DesktopPetService.DrawSprite 绘制整张精灵表导致多帧状态出现多个并排小人的问题（预裁剪 FrameImages，当前帧绘制；FrameImage 复用）。
- 构建 0 警告 0 错误；规则测试 82/82 通过（新增 CUSTMODE-01..08）。
- 实机：新增与点击切换自定义情景（ApplyConfig mode=custom-24c9936e）、底栏 5 按钮布局、设置界面添加/保存（accepted=True）、界面删除后 CurrentMode 回退 custom、上限校验、重启恢复；桌宠卡选中截图确认为单帧；恢复原 settings 后底栏与卡片堆栈还原；HC-01..12 ALL PASS。
- 部署哈希 7CE53E6DCE4825FFABE0297A84E316818D2A5B2B88108BE24D7D7E7E7EED36DF。

## 2026-12-30 R59：里程碑 4 第四批（内存/重绘/循环性能治理）
- 新增 RenderStats + perf 命令；定位并优化 OnTick 热点：UpdateMetrics 30.7ms→0.1ms、RefreshRecentApps 39.5ms/次（实际单次最高 637ms）→约 7.9ms、DSH 后台解析由同步改为后台线程并按文件体积分层节流。
- 发现 DSH 会话压缩约 36–38MB、解压后 3GB，ZstdSharp Unwrap 因 2GB 上限抛异常；旧实现每 2.5s 静默重试并重复读取 36MB。现大文件跳过解析、用文件增长推断状态；按 UTF-8 字节逐行解析并修复行游标；规则测试新增 DSH-01..04。
- 移除强制 GC/清空工作集策略（含 90 秒压缩 GC 试验），解决 GC 抖动；NetworkOnline 按需+15s 缓存；音频监控空闲退避；托盘扫描 15s；桌宠偷看窗口去重更新并复用 PetPlacementInfo；窗口守卫 50ms→150ms。
- 实测：CPU 8.6%→1.9%，OnTick 86.6→15.95ms/s，累计分配 45s 656MB→生命周期 33.8MB，私有内存 176–250MB→173–210MB，空闲渲染 1.0/s；记事本开关最近应用刷新回归通过。
- 构建 0 警告 0 错误；规则测试 86/86 通过；HC-01..12 ALL PASS；部署哈希 211ACB389AA31F36CAAEA344DF1154C25EEB04214093D2945A2681D68CD5D0C1。

## 2026-12-30 R60：里程碑 5（安装包、卸载还原、权限最小化与 CI）
- 版本升级到 1.2.0；新增 packaging/（Build-Package.ps1、Install-CardDesk.ps1/.cmd、Uninstall-CardDesk.ps1/.cmd、Test-PackageInstall.ps1）与 .github/workflows/ci.yml、docs/09-delivery-and-security.md、tests/delivery-m5.md。
- 生成 artifacts/CardDesk-1.2.0-win-x64.zip（14,600,312 字节，SHA256 68CEEE97C4D67CDE264C2EC04B1774B1C1542FEAA4B57F3278ACD23936D6FCE7）；负载 19 个文件逐一 SHA-256 校验，含桌宠素材与卸载器。
- 沙盒测试（发布目录与 ZIP 各一次）PKG-01..10 全部 PASS；真实运行实例在测试期间不受影响。
- 实机升级：安装器让运行中的 1.1.0 正常退出并还原任务栏，再安装 1.2.0（pid 4680，自检 管理员=否、托管窗口=2、任务栏隐藏），清理旧残留，注册 HKCU 卸载项/快捷方式/自启动，用户设置保留。
- 实机卸载（运行中）：自动退出并还原窗口/任务栏，删除安装目录并清空恢复快照，移除 Run 值、Uninstall 键、开始菜单快捷方式，保留用户数据。
- 实机全新安装（-Autostart）：pid 42240，自检 1.2.0；dist/安装版/包负载 DLL 哈希一致（C9326F0C...303）；warnaserror 构建 0 警告；规则测试 86/86；HC-01..12 ALL PASS。
- 权限最小化：manifest asInvoker（CI 强制校验）；安装/卸载全程普通用户、无 UAC。
- 未在 GitHub Actions 远端实际运行（本机逐条执行等价命令）；发布包为框架依赖；管理员实例卸载需先手动退出。

## 2026-12-30 R61：交付复核（M5 二次检查与修复）
- 复核发现并修复：① 开始菜单旧快捷方式 车机桌面.lnk 残留（安装器合并、卸载器清理两个已知名称）；② 崩溃后未运行状态下卸载不还原 recovery 快照（现正常模式下发现快照即先 --restore-recovery；实测强杀后卸载恢复 3 窗口+任务栏、退出码 0、两快捷方式/Run/卸载登记/安装目录清理、数据保留）；③ 补丁工具移除 .ps1 BOM 导致 PS5.1 解析失败（恢复 BOM + Build-Package 强制 BOM 校验）；④ 构建含提交号导致 HC-04 哈希漂移（csproj 关闭 IncludeSourceRevisionInInformationalVersion，可复现）。
- 应用目录自显示复核：Get-StartApps 会列出 CardDesk（exe 路径 AppID），InstalledAppService.GetAll/IsSelfApp 过滤；实际启动日志 AppCatalog: raw=124 filtered=123；--list-apps 123 项、自身匹配 0；--list-targets 121 项、自身匹配 0；应用目录截图显示共 123 个且可见列表无 CardDesk；新增 SELF-01/02 测试，规则测试 88/88。
- 最终发布包：14,600,488 字节，SHA256 9814ED556AC9FC1A9D4ADD4123DDAF5ED648A76DAACB4B0349088536899BE367（ZIP 沙盒测试 PKG-01..10 ALL PASS）；最终安装版 DLL E4E227321F996D1A3DD2847BCEF9A3D0F2254CC0C0AF77F327D3008AE53C1B4C 与 dist/包负载一致；重新安装后 pid 21516、版本 1.2.0、管理员=否、HC-01..12 ALL PASS。
- 文档：docs/09-delivery-and-security.md 增补崩溃卸载还原、旧快捷方式清理、BOM 守卫、可复现构建与“应用目录不显示自身”；tests/delivery-m5.md 增加第 10 节；修正根 README 过时表述与 tests/gesture-embedded.md 旧 GC 描述。

## 2026-12-30 R62：CardDesk 1.3.0 可配置全局快捷键
- 新增 Hotkeys.cs（11 个动作目录、HotkeyGesture 解析/规范化、NormalizeMap）；DeskSettings.Hotkeys 持久化；设置窗口“全局快捷键”区（点击录制、Esc/Delete 禁用、冲突/非法校验、恢复默认、保存即时重注册）；控制器 RequestStepCard/RequestStepPage、HotkeysChanged/HotkeySettings/HotkeysSuppressed；DeskWindow 动态 RegisterHotKey 与失败日志；命令 hotkeys / hotkey:<动作>=<组合键>。
- 默认键位：Ctrl+Alt+1/2/3 模式；Ctrl+Alt+←/→ 上/下一张卡片；Ctrl+Alt+PageUp/PageDown 上/下一页；Ctrl+Alt+F 应用切换；Ctrl+Alt+R 重置；Ctrl+Alt+S 设置；Ctrl+Alt+Q 退出。固定 Win+←/→/数字、F11 屏蔽不变；系统 Alt+Tab 不改动。
- 规则测试 94/94（新增 HOTKEY-01..06）；实机验证：11 项全部注册成功；真实按键 Ctrl+Alt+→/← 切换 C1↔C2；Ctrl+Alt+F 打开 PickerOpen；动态改绑 Ctrl+Alt+Down 生效且旧键失效、禁用生效、重绑定生效、Shift+R 与 Ctrl+Alt+Q 冲突被拒绝并保持默认；设置界面录制 Ctrl+Alt+G 保存成功并即时注册，随后恢复默认。截图确认设置区与录制状态。
- 版本 1.3.0；发布包 artifacts/CardDesk-1.3.0-win-x64.zip（14,608,534 字节，SHA256 0A8AE8AE5F53A24B01301760E1DDCB998619E8DA5ECD7E80C0FF3CDBFDAA23FF）；ZIP 沙盒 PKG-01..10 ALL PASS；升级安装 pid 25612；dist/安装版/负载 DLL 哈希一致（7D175B2C2A656B6EB3C7D299FCD11DA15DBD52C545AE95446629968810673639）；HC-01..12 ALL PASS。
- 文档：README.md、card-desktop/README.md、docs/09-delivery-and-security.md 更新至 1.3.0；新增 tests/hotkeys-1.3.md；tests/delivery-m5.md 增加历史版本说明。

## 2026-12-30 R63：CardDesk 1.3.1 应用目录滚轮调慢
- 根因：AppCatalogWindow 同时挂 PreviewMouseWheel 与 MouseWheel 两个处理器且均未标记 e.Handled；CanContentScroll=true 下偏移单位为行（viewport=7/extent=25/max=18），旧逻辑每格叠加 +10 行×2 加默认 ScrollViewer 处理，一格即钳制到顶/底。
- 修复：单一 PreviewMouseWheel 处理器 + e.Handled=true，移除重复 MouseWheel 处理器；WheelStepPerNotch=1.0 行/标准滚轮格；ScrollSlowly 返回 bool 避免空滚时吞事件；新增 ScrollDiagnostics 与控制器命令 catalogscrollinfo / catalogscrolltest:<行数>。右侧自绘滚动条拖动与触摸平移不变。
- 验证：1.3.1 实机（pid 5180）打开应用目录，初始 offset=0 viewport=7 extent=25 max=18 wheelEvents=0 stepPerNotch=1；真实滚轮向下 1 格→offset=1、再 4 格→offset=5、再 10 格→offset=15；catalogscrolltest:10→18、catalogscrolltest:-100→0；截图确认向下 5 格后首行由“360压缩”变为“写字板”，恰好 5 行。
- 构建 0 警告；规则测试 94/94；发布包 artifacts/CardDesk-1.3.1-win-x64.zip（14,609,027 字节，SHA256 3AE31520427DF0028F85A641738CDDBB0B5D5424DA66FB7AAD337E6B2B3F24DE）；ZIP 沙盒 PKG-01..10 ALL PASS；升级安装 1.3.1 成功（11 项热键注册成功）；负载/安装版/dist DLL 哈希一致 D9BD8C8FEC9197440D480E1551DAC7F43AAD86C2020DB0216BC64F17723276E1；HC-01..12 ALL PASS；用户配置与默认热键未变。
- 文档：新增 tests/catalog-scroll-1.3.1.md；README.md、card-desktop/README.md、docs/09-delivery-and-security.md、tests/delivery-m5.md、tests/hotkeys-1.3.md 更新版本/链接。

## 2026-12-30 R64：CardDesk 1.3.2 应用切换等待与启动置顶修复
- 根因：`ApplyConfigurationAsync` 的启动等待循环只判断“任意卡片缺窗口”，不区分本次是否发起启动、该卡是否可嵌入。一个已绑定但无可嵌入窗口的目标（如管理员权限的 Task Scheduler）会让每次切换/移除卡满 15 秒；修复前临时在 C5 绑定 Task Scheduler 后，切到已运行 Edge 耗时 15.16 秒（18:35:00.458→18:35:15.647）。
- 修复：新增 `LaunchWaitPolicy.PendingLaunches`（仅持有本次 `TryLaunch` 成功且窗口仍未解析的卡片下标；桌宠/未启动/启动失败/其他卡片不等待）；`ApplyConfigurationAsync` 只在 `waitSlots` 非空时轮询（仍最长 15 秒）；`completed` 日志加入 `elapsedMs / launched / waited`；新增规则测试 `APPLY-01..04`。
- 复测：同一临时状态（C5 缺窗口）下修复后 18:36:26.023→18:36:26.063 切换已运行微信 `elapsedMs=39`（修复前同类 15+ 秒）；最终安装版 1.3.2 自然切换 C2 微信→停放中的 Edge `elapsedMs=72`、切回微信 `elapsedMs=51`。
- 附带修复：启动 `EnsureDesktopPetBinding` 每次强制把中央卡 `AppKey` 改为 `desktop-pet`，导致用户选择的置顶应用重启后丢失；新增 `PetCardMigrationPolicy.ShouldPreserveUserTop`，中央卡已绑定桌宠且当前置顶是其他已绑定应用时保留置顶（桌宠仍以边缘陪伴显示），新增启动迁移测试（后重命名为 `PET-12`）。最终安装重启后 C2 保持 weixin，C5/C6 仍为空。
- 测试：构建 0 警告；规则测试 99/99；ZIP 沙盒 `PKG-01..10 ALL PASS`；发布包 `artifacts/CardDesk-1.3.2-win-x64.zip`（14,609,719 字节，SHA256 F31AAA83E741DE749051DF30DEB2123132C5487F58A0390B12BC14DBD97E427C）；升级安装 1.3.2（pid 23896，普通权限，11 项热键注册成功）；负载/安装版/dist DLL 哈希一致 629AC9C592DD64CCE100389BE7169F502D6DC05BAD2622AD5FE85EA53997D5EF；HC-01..12 ALL PASS。
- 文档：新增 tests/app-switch-latency-1.3.2.md；README.md、card-desktop/README.md、docs/09-delivery-and-security.md、tests/delivery-m5.md、tests/hotkeys-1.3.md、tests/catalog-scroll-1.3.1.md 更新版本/链接。

## 2026-12-30 R65：CardDesk 1.3.3 应用可在卡片之间移动
- 需求：应用原本固定在所属卡片，选择器把其他卡片的应用标记为“已用于其他卡片”并禁用，无法移动归属。
- 实现：新增 `CardAppMovePolicy`（一次原子移动、容量 3、桌宠固定、源顶部回退、移空/重复绑定处理）与 `MOVE-01..07` 测试；`PlaceNewApp(allowMoveOwned)` / `MoveBoundApp` 仅在针对目标卡片的选择器中允许移动（精确键和同身份别名均可，如 edge→msedge）；移动后设置目标顶部、回收空页、保存设置、写 `MoveApp:` 日志并以目标槽 `ApplyConfig` 移动窗口。`AppPickerWindow` 对可移动的已用应用显示“从卡片 K 移入”并允许点击；目标满载/桌宠固定时禁用；`AcceptTargetForVerification` 与点击共用可点击条件。卡片 + 悬停提示与卡片应用列表副标题补充移动入口；修正选择器标题在第二页最多显示“卡片 3”的旧问题。
- 实机（测试构建 pid 11868）：C5 选择器截图显示“浏览器 / 从卡片 2 移入”；将 Edge 从 C2 移到 C5：`MoveApp: key=msedge from=1 to=4 ... destinationTop=msedge`，`ApplyConfig handled` 中 C5 得到窗口 `0x2C0EF8`，`completed 应用已移动 elapsedMs=40`、`activated slot=4`；C2 bound 变为 [weixin, desktop-pet] 且顶部保持 weixin，C5 top=msedge。C2 选择器截图显示“浏览器 / 从卡片 5 移入”，移回 C2 成功（`elapsedMs=38`，C5 恢复为空）。C2 满载时尝试移入 dsh 被拒绝，C5 尝试移入 desktop-pet 被拒绝，均无配置变化。
- 最终：恢复 19:03 用户配置后升级安装 1.3.3（pid 25480，普通权限，11 项热键）；发布包 artifacts/CardDesk-1.3.3-win-x64.zip（14,612,553 字节，SHA256 E70C88D6BF4171BCCA9146D309DC6B140ED559855974D6D5C4C3D2B7EBFE4773）；ZIP 沙盒 PKG-01..10 ALL PASS；负载/安装版/dist DLL 哈希一致 82860AE2042E686C2C12084D65D707CA7B8C777BE7FF3B59477D9CF358636C5C；HC-01..12 ALL PASS；构建 0 警告，规则测试 106/106。
- 说明：本轮入口为目标卡片 + 选择器；不支持拖拽手势，跨页需先翻到目标页操作。测试期间一次真实鼠标尝试因用户切到豆包详情卡、选择器未打开而落到豆包空白区域，未输入或发送消息；后续未再使用系统鼠标测试。
- 文档：新增 tests/app-move-1.3.3.md；README.md、card-desktop/README.md、docs/09-delivery-and-security.md、tests/delivery-m5.md、tests/hotkeys-1.3.md、tests/catalog-scroll-1.3.1.md、tests/app-switch-latency-1.3.2.md 更新版本/链接。

## 2026-12-30 R66：CardDesk 1.3.4 拖拽移动应用 + 卡片顶部按钮去重
- 拖拽：`DeskView` 新增 `CardDrag` 状态、标题栏左侧应用图标命中键 `carddrag:{i}`、`CardAppMoveRequested(source,target)` 事件；鼠标按下捕获、移动超过 8 DIP 才开始拖拽（浮层标签、目标卡片强调色/满载红色描边），松手在另一张当前页可见卡片上触发移动；未拖动单击仍 `CardActivateRequested`；捕获丢失取消。`DeskSlot.BoundCount` 用于满载高亮。控制器 `OnCardAppMoveRequested` 调同一 `MoveBoundApp(origin="card-drag")`，沿用容量 3/桌宠固定/原子移动/源顶部回退/空页回收。仅当前顶部应用可拖，跨页需翻页或 + 选择器。
- 按钮审计：旧版 4 个标题栏按钮中，“切换应用”（`app:`）与“添加应用”（`add:`）都调用 `OpenAppPickerForCard` 打开同一个完整 `AppPickerWindow`，并都走 `PlaceNewApp` 设为顶部，仅标题/副标题不同；删除“切换应用”按钮、命中区域、`CardSwitchAppRequested` 事件和 `OnCardSwitchApp`。保留：卡片应用列表（卡内绑定应用切换）、+（添加/从其他卡片移入/完整搜索）、关闭（关闭当前应用并清理绑定）。`Ctrl+Alt+F` 热键和空卡点击仍打开完整选择器；标题最大宽度/按钮坐标同步调整。
- 真实鼠标验证（测试构建 pid 13656，使用 `DragAt`）：C2 微信图标（910,134）→ C3 卡片中心（2122,780）：`CardDrag begin 19:11:39.132 from=1`、`request 19:11:39.561 to=2 targetBound=1`、`MoveApp key=…weixin… from=1 to=2 origin=card-drag sourceTop=desktop-pet`、`ApplyConfig completed 应用已移动 elapsedMs=48`、`activated slot=2 hwnd=0x2B0ACA`；C3 绑定 [explorer,weixin]，C2 top=desktop-pet。拖回 C3→C2：`elapsedMs=37`，activated slot=1，C2 top=weixin、C3 top=explorer。拖 C3 explorer 到满载 C2：`targetBound=3`，`MoveApp: rejected … reason=目标卡片已满（最多 3 个应用）`，操作前后 settings 完全相同。最终 1.3.4 截图确认标题栏仅 3 个按钮。
- 最终：恢复测试前配置后升级安装 1.3.4（pid 29520，普通权限，11 项热键）；发布包 `artifacts/CardDesk-1.3.4-win-x64.zip`（14,614,829 字节，SHA256 03E827E699025FDF41A0B012AEE7339CB8C3A0FC538CE1C3B5A8D77235F58B54）；ZIP 沙盒 PKG-01..10 ALL PASS；负载/安装版/dist DLL 哈希一致 B8EDD3658DE5CEFBB79393487A8A21107213CD6EF7FE5A414F562714D350CF2C；HC-01..12 ALL PASS；0 警告；规则测试 106/106（拖拽复用 MOVE 策略）。
- 文档：新增 tests/drag-move-1.3.4.md；README.md、card-desktop/README.md、docs/09-delivery-and-security.md、tests/delivery-m5.md、tests/hotkeys-1.3.md、tests/catalog-scroll-1.3.1.md、tests/app-switch-latency-1.3.2.md、tests/app-move-1.3.3.md 更新版本/链接。

## 2026-12-30 R67：CardDesk 1.3.5 聚焦展开时 C1/C3 的桌宠顶部偷看
- 现象：用户反馈“桌宠在 C1 和 C3 展开时应该切换成顶部类似 C2 的偷看图片”。当前 Config：C1 top=dsh（绑定 dsh、任务管理器、微信），C2 top=desktop-pet（绑定 msedge、desktop-pet），C3=explorer。聚焦 C1 时桌宠仍停在旧三栏 C1 右侧边缘，显示侧边图。
- 根因：`RefreshPetVisualCore` 对所有 `_viewMode != "desktop"` 直接早退，只把主窗口 `PetPlacement.Visible=false`，没有更新/隐藏独立的 `DesktopPetPeekWindow`；进入聚焦后旧偷看浮窗留在上一帧位置/侧向。详情模式同样存在旧浮窗残留。
- 修复：`RefreshPetVisualCore` 仅在 `detail` 隐藏并显式 `_petPeekWindow.HidePeek()`；`focus` 继续按单列全宽卡片计算布局并清除 `_petWalkInProgress`。聚焦 C1/C3（非桌宠卡）→ `SideForCard(0,1,false)=Top`，偷看位置在展开卡片顶部居中，使用 `top.png`（与 C2 顶部偷看相同）；聚焦 C2 且顶部为桌宠仍保持 Inside 居中。三栏桌面左右侧偷看不变。
- 测试：启动迁移测试重命名 `PET-12`（消除与原 `PET-11 center pet remains inside C2...` 的编号冲突）；新增 `PET-13`（展开非桌宠卡→Top 顶部居中）、`PET-14`（展开桌宠卡→Inside 居中）；规则测试 108/108。
- 实机（测试构建 pid 23488，v1.3.5）：`focus:0`（C1）后 `DesktopPetState: card=1 col=0 side=Top anim=False ... peek=Top`，截图确认桌宠在展开卡片顶部居中并显示顶部正面偷看图；`focus:2`（C3）后同样 `side=Top peek=Top` 与顶部居中截图；`return` 恢复三栏。
- 最终：恢复测试前配置后升级安装 1.3.5（pid 17028，普通权限，11 项热键）；发布包 artifacts/CardDesk-1.3.5-win-x64.zip（14,614,794 字节，SHA256 C0111EA289D1666503E3C1D671626B44CE8078C358A9780FA713BBF5ADB74B02）；ZIP 沙盒 PKG-01..10 ALL PASS；负载/安装版/dist DLL 哈希一致 C57DBF81F804AD9A5CF68E8E6854F3DF48CD83553806DE4F0501A85CE625572B；HC-01..12 ALL PASS；0 警告；规则测试 108/108。
- 文档：新增 tests/pet-focus-peek-1.3.5.md；README.md、card-desktop/README.md、docs/09-delivery-and-security.md、tests/delivery-m5.md、tests/hotkeys-1.3.md、tests/catalog-scroll-1.3.1.md、tests/app-switch-latency-1.3.2.md、tests/app-move-1.3.3.md、tests/drag-move-1.3.4.md 更新版本/链接。

## 2026-12-30 R68：CardDesk 1.4.0 微信语音提示 + 全界面明暗色/中英文
- 语音：新增 `WeChatAudioDetector`，按微信音频会话持续时间分流——持续活跃约 2500 ms 为语音，安静约 3000 ms 结束；短音在安静约 700 ms 后仍走普通短提醒。语音开始时消息历史写入/合并“微信语音提示”，未静音则显示不自动消失的持久 Toast；语音结束或微信回到前台时关闭。静音来源仍只记录不提示。规则测试新增 `VOICE-01..04`。
- 语音实机验证边界：`voicetoast:on` 后立即与 7 秒后 `toastinfo` 均 `present=True visible=True persistent=True voice=True voiceAlertActive=True`，`voicetoast:off` 后全部 false；未实际拨打/接听微信语音通话，也未用真实长时间微信媒体验证误判范围。
- 主题/语言：`SettingsWindow` 新增“外观与语言”（深色/浅色、简体中文/English）；`Program.Main` 在窗口创建前加载 `settings.json` 的 `Theme/Language`，保存后需重启。`UiTheme` 覆盖自绘主壳、各弹窗、Toast、托盘、遮罩、HUD、桌宠与托管窗口标题栏；`Localization` 覆盖 CardDesk 自有静态/动态文案、计数、状态、错误和托盘 WinForms 菜单。第三方应用名/托盘项由 Windows/应用提供，保留原文。
- 视觉验证：临时设置 `light/en-US` 后截图检查主界面、设置上/中/下段、消息中心、应用选择器、应用目录、托盘弹层、最近应用删除对话框、悬浮状态提示和语音 Toast；补齐了设置本地路径说明、`1 message`、单数实例说明和选择器副标题换行。通过设置 UI 选择 Dark + Simplified Chinese 保存，验证 `settings.json` 变为 `dark/zh-CN`、底部提示重启，重启后确认深色中文界面生效；随后恢复测试前配置与消息。
- 稳定性修复：`TrayFlyoutWindow.OnDeactivated` 在关闭过程中再次 `Close()` 会抛未处理异常；加入 `_closing/IsVisible` 守卫后 `closetray` 复测进程存活、无异常日志。
- 最终验证：Release 0 警告、规则测试 112/112、ZIP 沙盒 PKG-01..10 ALL PASS、HC-01..12 ALL PASS；发布包 `artifacts/CardDesk-1.4.0-win-x64.zip`（14,631,424 字节，SHA256 `CBBC0E5D3CCA1A652B42DDD49298E36F2236DDF4BBBCEADAEF7D836FA0904EF1`）；安装版/dist/负载 DLL 哈希一致 `9100D1D4F0AA37CC826BACA629AB1D15522FA48321D1560F16A086EAB8C7784B`；最终安装 pid 36716（普通权限，1.4.0.0），自启动项指向安装目录，用户原 6 卡配置与空消息集恢复，`theme=dark`、`language=zh-CN`。
- 文档：新增 `tests/wechat-voice-and-i18n-1.4.0.md`；更新根 README、`card-desktop/README.md`、`docs/09-delivery-and-security.md` 与历史验证文档的当前版本指针。

## 2026-12-30 R69：CardDesk 1.4.1 微信音频频谱融合识别
- 新增 `WeChatAudioSpectrum.cs`：Hanning 窗 + FFT，三分频（低 <300 Hz、中 300–3400 Hz、高 >3400 Hz）能量、谱质心/带宽、节奏/瞬态密度与 33 维频谱指纹；`WeChatFingerprint.Score` 用余弦相似度。
- 新增 `WeChatAudioCaptureService.cs`：默认设备 WASAPI 回环采集，只在微信会话 Active 门控时把短时帧送分析器；本机 Windows 10 19045 实测回环收到 343 帧/6,692,864 字节，Inactive 时 `active=False` 且三分频均为 0；不保存原始音频。
- 新增 `WeChatFingerprintStore.cs`：WAV 固定新消息提示音提取 33 维指纹到 `wechat-notification-fingerprint.json`；`wechataudio:<path>` 导入成功，`wechataudio:remove` 删除成功；`wechataudio:selftest` 单帧宽带 0.667、三分频各 0.26354，未触发语音。
- `WeChatAudioDetector`：固定新消息提示音指纹优先判短消息；持续 4.5 秒宽带/节奏/提示音候选才升级语音；纯中频人声不升级；语音保留短静音宽限，`EndSession` 可立即清除；保留 LegacyDurationOnly 兼容旧 VOICE-01..04。
- 规则测试 121/121 PASS（新增 SPECTRUM-01..04、VOICE-05..09）；Release 构建 0 警告。未实际拨打/接听微信语音通话，未校准真实微信提示音/自定义铃声样本。
- 测试过程中发现 settings 状态曾为 light 且 C2 顶部变成 msedge；已退出测试，恢复用户原备份为 6 卡（C1 dsh/任务管理器/微信、C2 桌宠/msedge、C3 资源管理器、C4 豆包、C5/C6 空，page=0，custom），重启验证 theme=dark/language=zh-CN。\n- 最终 1.4.1 发布包：rtifacts/CardDesk-1.4.1-win-x64.zip（14,646,178 字节，SHA-256 $packageSha）；PKG-01..10 ALL PASS、HC-01..12 ALL PASS；DLL 哈希 $dllSha 三处一致；正式安装文件版本 1.4.1.0，pid 22316（普通权限），用户 6 卡配置/空消息集/深色中文/任务栏隐藏均保持。
## 2026-12-30 R70：CardDesk 1.4.2 语言与深浅色切换立即生效
- `UiTheme.ChangeMode` 改为进程内热切换：所有 `UiTheme.Brush` 注册颜色刷新，`DeskView` 的按钮/卡片/底栏刷子及渐变改为可刷新实例并整体重绘；`Localization` 增加英文到中文反向恢复表和 `RegisterReload` 回调。
- `DeskController.ApplyUiPreferencesHot` 在保存设置后原地切换主题/语言，刷新已打开设置、消息中心、目录、选择器、托盘、删除对话框、Toast、桌宠偷看、详情遮罩和边缘 HUD 的文字；已托管的原生标题栏刷新深浅色，不调用关闭/重启，也不触碰 Edge/微信等应用进程。
- 设置窗口“外观与语言”提示改为“保存并应用后立即生效，无需重启”；底部状态同样提示已立即应用。
- 热切换实测（临时构建 pid 40712）：深色中文 -> 浅色 English -> 深色中文，均在同一个 pid 内由真实设置 UI 的“保存并应用”触发；`UiInfo` 证明 `primary/pill/card/root` 颜色随主题同步变更，截图确认界面文字与颜色立即切换；Edge 保持 16 个进程、微信保持 5 个进程，CardDesk 进程启动时间始终 22:22:09。另保留设置窗口打开时直接热切换并截图验证。
- 最终 1.4.2 发布包：`artifacts/CardDesk-1.4.2-win-x64.zip`（14,648,631 字节，SHA-256 `B1562263DB700D7126E772476F7E6563E452F7C6328076393A41D239D0950D53`）；PKG-01..10 ALL PASS、HC-01..12 ALL PASS；规则测试 121/121；发布版本文件 1.4.2.0，正式安装 pid 44856，DLL 哈希 `8CFED9E572A42043C186764C589C940C164FF6C7F2A01E445EFA143B0886566A` 三处一致；用户 6 卡配置、深色中文、空消息集保持。

## 2026-12-31 R71：CardDesk 1.4.3 前台应用拉回卡片与切屏/设置动画
- 根因：前台追踪只按进程匹配当前 `_managed` 且要求卡片在 `VisibleCardIndices`，只改高亮，不切换卡片顶层、不拉回同卡未显示窗口，也不跨页跟随；系统 Alt+Tab 本身正常。
- 修复：新增 `ForegroundCardSwitchPolicy.FindHomeSlot`，只按 `BoundApps` 和 `ApplicationWindowResolver.Score` 归属真实前台 HWND；`TryActivateBoundAppForForeground` 通过 `_preferredInstanceHandle` + `ApplyConfigurationAsync` 拉回未显示/其它屏幕的卡片绑定应用并高亮，旧窗口只停放；启动时已在前台的应用在变化前不触发改写。
- 动画：切屏用 190ms 三次缓出、30 DIP 位移同步移动新页原生窗口与 `DeskView` 卡片框架、桌宠、圆角遮罩，前进右入/后退左入；设置窗口首帧渲染后淡入+轻微缩放+位移动画，关闭/失焦先淡出后真正 `Close`。
- 验证：Release `-warnaserror` 0 警告；规则测试 126/126（新增 `FG-01..05`）；真实同卡测试 C1 微信窗口从 `-21376` 拉回 `21,66,563,972` 且高亮 C1，跨屏测试切到第二屏 C4 并高亮；`PageSlide start/complete` 与设置打开/失焦关闭动画日志通过；用户原三卡配置和设置哈希 `CEB9AED46B4536462E5D4F8B405862393E8D31D56ECBF169D6B7449C875FFC78` 恢复；HC-01..12 ALL PASS、PKG-01..10 ALL PASS。
- 最终 1.4.3 发布包：`artifacts/CardDesk-1.4.3-win-x64.zip`（14,651,722 字节，SHA-256 `0F880865203F35AE0FCAB3E73AD4C41DC73ABF57D5872C7430D967F63DAB09ED`）；正式安装 pid 45792（普通权限，文件版本 1.4.3.0），发布负载/dist/安装 DLL 哈希均为 `1584A7FA91228950B3F96DA7771F4F49145F74BF4BDA9BA44D26DD55C00E0FC7`；自检版本 1.4.3、高亮 C1[dsh]、三卡/深色中文/空消息集、任务栏隐藏。详见 `tests/foreground-card-switch-1.4.3.md`。
