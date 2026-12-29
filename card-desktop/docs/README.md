# CardDesk 处理逻辑总览（文档入口）

> 初始审计基线：Git `main` 的 `cff1c6c`。审计日期：2026-12-27。
> R20 增量：已实现并实机验证“最近应用删除 + 全部实例关闭确认 + 最近应用自动摘除”。
> R21 交互增量：默认不显示叉号；任一最近应用长按 2 秒进入编辑态，除应用目录外的全部最近应用按钮绕自身中心交替顺/逆时针晃动并显示右上角叉号；退出编辑态后恢复原样。
> R22 修复：VS Code 不再被通配模式误匹配隐藏 Microsoft Defender；Git Bash 启动器正确映射到真实 `mintty` 窗口并接管/显示卡片操作按钮；绑定但未运行/等待的卡片也显示切换、添加、关闭；编辑态每个最近应用进入时获得独立随机初始相位/角度，不再整组同步。
> R23 修复：普通带原生标题栏的应用（经典 Win32/WPF/WinForms/Notepad/CabinetWClass 等）统一改为 CardDesk 自绘卡片头部，移除原生 caption；经典窗口保留自身菜单/状态栏在 CardDesk 头部下方，自绘壳继续按原逻辑裁剪。
> R24 修复：应用目录点击改走 `PlaceNewApp` 规则落卡（不再直接启动原生窗口）；`此电脑/Microsoft.Windows.Computer` 补 explorer.exe 身份提示可被真实窗口匹配；UWP `ApplicationFrameWindow` 也改用 CardDesk 头部并按实测标题行高度（Calculator 32.67 DIP @150%）裁剪，原生最小化/最大化/关闭不再出现。仅 Windows Terminal `CASCADIA_HOSTING_WINDOW_CLASS` 仍是显式原生例外。详见 02、04、05、07 与 [测试记录](../tests/test-results.md)。
> R25 修复：`AdoptPendingTargets` 支持启动器/欢迎窗被真实主窗口替换（百度网盘 `BaiduNetdisk.exe` → `BaiduNetdiskUnite.exe` 的 `Chrome_WidgetWin_1` 自动接入卡片）；最近应用删除成功后移除卡片绑定、空卡收起；隐藏/最小化到托盘的应用在 8 秒宽限后强制结束目标进程树/启动器，可见保存确认仍保留。详见 03、04、05、07 与 [测试记录](../tests/test-results.md)。
> R26 界面/关闭语义：底部“最近应用”更名为 **工作台**，每个工作项显示真实应用图标 + 应用名称（R27 起改为纯图标，不再显示名称）；卡片头部按钮提示改为“关闭”：单应用卡先关闭应用再收起空卡，多应用卡只关闭当前顶部应用并保留其余绑定；卡片内应用关闭后工作台图标同步移除。内部字段 `RecentApps` 与历史文档中的“最近应用”名称保留为代码/历史术语。
> R27 工作台纯图标：工作台工作项改为 42×42 纯图标按钮，真实应用图标放大到 30×30，移除名称文本；“工作台”标题、真实图标、长按编辑/删除、最多 10 项以及关闭后同步移除保持不变。
> R28 应用目录点击加固：工作台“应用目录”按钮命中检测优先于工作项；目录窗口关闭/重开时清理失效引用并激活已有窗口；悬停提示窗显式设置 `WS_EX_TRANSPARENT` 鼠标穿透；新增 `DeskView: catalog click` 与 `AppCatalog: open/activate` 日志便于复核。
> R29 应用接管检查：新增 `--command "adoptcheck:<AppId|应用名|静态key>"` 和 `tests/carddesk-adopt-check.ps1`；通过正常落卡路径启动/派发应用并等待最多 20 秒，日志输出 `AdoptCheck: ADOPTED/NOT_ADOPTED/NOT_FOUND/...` 以及槽位、HWND、类名、PID、`customChrome`、裁剪参数、resolver 分数和候选窗口。当前适配为“通用身份+窗口特征规则优先、少量专项例外”，详见 [01 §7](./01-architecture-and-state.md)。
> R30 全量适配审计（进行中）：新增 `--command adoptaudit:static`，生成全部 124 个安装应用的静态清单（75 EXE / 35 UWP / 14 Shell，报告 `%LOCALAPPDATA%\CardDesk\adopt-audit-static.tsv`）。动态逐应用启动/接管审计尚未执行，因此撤回“通用规则已验证/正确”的结论；当前只能确认实现结构是通用规则优先，是否真正通用必须等逐应用实测后判定。
> R31 第一批 20 应用动态审计：17 ADOPTED / 3 NOT_ADOPTED（截图工具、步骤记录器、任务管理器）；固定归属、每卡 3 应用、第 4 个跨页新建、单/多应用卡关闭均实测通过；修复 `adoptcheck` 把切换前旧窗口误判为新应用的问题。详见 [adopt-audit-batch1.md](../tests/adopt-audit-batch1.md) 与 [01 §8](./01-architecture-and-state.md)。
> R32 空屏回收与卡片应用列表：三卡组完全无绑定时自动移除空页（第二屏在最后一个应用关闭/移除后消失），同步修正页码、选中卡和托管槽位；分页规划仍要求当前屏三张卡各满 3 个应用，不是只看 C3。卡片头部新增“列表”按钮，打开仅列出该卡绑定应用的弹窗（真实图标/名称/当前标记，点击切换）。
> R33 交互与删除修复：应用目录/设置/卡片应用列表改为非模态弹窗，失活（点击弹窗外）延迟关闭且用 `_closing` 防关闭重入；背景层在弹窗打开时阻止鼠标穿透。卡片列间居中显示 5×64 宽度提示条（悬停/拖动强调色）。多页时在底部工作条顶部绘制圆点（当前页白色、其余灰色），支持点击和 Win+1..9/Win+Left/Win+Right 切屏。工作台最多 20 项、按数量自适应间距且不再按语义去重。新应用按应用身份复用已有绑定；工作台删除同时清理同身份别名绑定，停靠/视图隐藏窗口不再误判为“可见保存确认”而阻止强制关闭。详见 [04 调度](./04-card-and-recent-dispatch.md)、[05 可见性](./05-visibility-restore-and-compatibility.md)、[07 路线](./07-roadmap-and-acceptance.md) 与 [测试记录](../tests/test-results.md)。
> R34 默认单实例与右键新建实例：普通启动前检查同一应用是否已有运行实例（可见/最小化/后台/隐藏顶层窗口），已有则跳过 `TryLaunch` 并复用或显示已有窗口；同一应用身份在单次 `ApplyConfigurationAsync` 中只允许发起一次启动。工作台图标左键仍只切换/落卡，右键直接创建新实例（`allowNewInstance` 绕过单实例守卫）；右键后异步检查是否出现新窗口，若应用不支持多实例则在底部提示。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md)。
> R35 全量闭环验收与修复：修复应用目录点击“记事本”触发 `Deactivated` 重入关闭导致 CardDesk 崩溃；修复 Internet Explorer 目标因标签 token 误匹配所有 Explorer 窗口的虚假工作台项；启动时按 `AppIdentityKey` 归一化旧重复绑定（本次移除 C4/C5 的 explorer 重复别名和 C6 的 Clash 重复别名，6 卡→3 卡、空第二屏回收）；工作台改为按应用身份聚合（唯一 6 个图标），左键多实例循环并把目标实例接管进卡片，右键新实例在卡片顶部时自动接入卡片；未处理窗口隐藏扩展到可见但最小化的窗口；Resolver 增加主窗优先 tie-break（微信选 `Weixin` 主窗而非 `Photos and Videos` 辅助窗）。详见 [04 调度](./04-card-and-recent-dispatch.md)、[05 可见性](./05-visibility-restore-and-compatibility.md)、[07 路线](./07-roadmap-and-acceptance.md) 与 [测试记录](../tests/test-results.md)。
> R36 关闭闭环修复：`ApplyConfigurationAsync` 增加 `launchSlot` 启动范围控制——启动/模式切换默认允许启动全部缺失目标；新增应用、切换顶部应用、点击等待卡片只启动明确目标；删除后的自动切换、实例循环接管和右键新实例接管不启动其它缺失目标。修复“从应用自身 Alt+F4 关闭后，切换其他卡片会把它自动重启”的缺陷。实机验证卡片头部关闭多应用卡（Notepad 关闭并从 C1 绑定移除）、外部关闭后点击 Clash 不再自动启动 Notepad、点击等待中的 C1 卡片才启动 Notepad。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md)。
> R37 UI 边界复验：真实点击底部设置按钮打开设置，再点击设置窗外空白，日志 `Settings: dialog closed accepted=False`、CardDesk 存活；真实拖动 C1/C2 列间分隔条，`ThreeSpans` 从 4/4/4 吸附为 3/5/4，再拖回 4/4/4，settings 哈希恢复 `F6DD5D6BC8334021`。多页页码圆点/Win 快捷键沿用 R33 历史验证；详情模式因设置窗口滚动区未定位到“单屏”按钮，本轮未重跑，保持为未验证边界。
> R38 应用切换闪屏修复：普通应用切换不再用 `Detach`（先 Restore 原样式/位置再 SW_MINIMIZE/SW_HIDE），旧托管窗口改为 `ParkOffscreen` 保留渲染表面；`TrackAndPark` 为已绑定但非当前顶部的可见/最小化/隐藏窗口记录原始位置，把正常位置改到屏幕外后在屏幕外用 `SW_SHOWNOACTIVATE` 恢复渲染；`ApplyConfigurationAsync` 先 attach 并 `RepositionAll` 新窗口、再停靠旧窗口；退出时 `RestoreEverything` 恢复停靠窗口原位置，`anyVisible` 排除停靠窗口，`visibleOthers` 跳过已停靠窗口。高频截图验证 Clash↔Edge 双向不再出现黑屏内容、空卡片或原位置闪窗（测试截图见 [测试记录](../tests/test-results.md) R38）。
> R39 CardDesk 自过滤、单实例与 EdgeGlide 接管：`InstalledAppService.GetAll`、`AppCatalog.Get/GetAllTargets/AddInstalledTarget`、`NormalizeDuplicateIdentityBindings` 统一过滤 CardDesk 自身（`AppCatalog: raw=124 filtered=123`），应用目录/工作台/卡片不再出现“车机桌面”。`Program.Main` 已有 `Local\CardDesk.Desktop.Singleton` 互斥量，重复启动写日志后退出（实测第二实例未创建，CardDesk 进程数保持 1）；`StartEdgeGlideHelper` 接管已有孤儿 EdgeGlide 并在退出时结束（实测退出后 CardDesk/EdgeGlide 均 0，重启启动新 helper pid 6372）。Resolver token 前缀回退要求 token 长度 ≥5（或完整相等），修复 `Task Scheduler` 的 `"task"` 误匹配 `taskmgr`。任务管理器保持未适配（R31 NOT_ADOPTED）；另记录一次 07:14 `Application Hang`（Cross-thread，无托管异常）调查，重启后应用正常。
> R40 UWP 关闭宽限与陈旧命令修复：`RecentDelete` 对超时后仅剩共享系统宿主（ApplicationFrameHost 等）的场景延长 6s 等待（`SharedHostCloseGraceMs`），仍不杀共享宿主；Weather 首次 8s 超时失败后窗口约 1.8s 自行关闭，补丁后复测约 7.5s 内成功清理。`--exit/--command` 在无运行实例时不再写命令文件（`--command` 返回 1），新实例取得互斥量后删除启动前遗留的陈旧 `command.txt`；修复了测试脚本残余 `--exit` 写入命令导致新实例 1 秒后自动退出的问题。应用审计新增全满卡片探测页 runner（`tests/carddesk-adopt-batch-full.ps1`），batch2/3/4 共 33 个应用：batch2 8 ADOPTED / 4 NOT_ADOPTED，batch3 9 / 2（Git Bash 因用户正在使用而跳过），batch4 10 / 0；累计审计 53/124，剩余 71 行含 CardDesk 自身（自过滤），实际可继续审计约 69 个。
> R41 NVIDIA Control Panel 别名适配与 batch5/6 审计：`AppCatalog.AddInstalledTarget` 为 NVIDIA Control Panel（名称或 AppId 含 `NVIDIACorp.NVIDIAControlPanel`）追加显式进程别名 `nvcplui`（与 Git Bash 的 `mintty` 同类），修复 UWP/shell 入口启动后实际窗口 `nvcplui` score=0 的问题；复测从 NOT_ADOPTED 变为 ADOPTED（`#32770`、score=900、约 0.34s 接管、0.39s 清理）。batch5 10 个应用 9/1（仅“运行”NOT_ADOPTED），batch6 5 个应用 4/1（仅 Outlook UWP NOT_ADOPTED）；累计审计 68 个唯一应用（58 ADOPTED / 10 NOT_ADOPTED），静态表剩余 56 行含 CardDesk 自身，约 54 个可继续。Windows Media Player 与 Outlook (classic) 当前接管到首启/加载窗口（setup_wm / MsoSplash），最终主窗口尚未验证。
> R42 任务管理器适配：确认 `Taskmgr.exe` 自动提权为高完整性（0x3000）而 CardDesk 为 0x2000，UIPI 使 `SetWindowLongPtr/SetWindowPos` 失败（旧日志 `Position failed ... err=5`）。适配后识别任务管理器（名称“任务管理器”/`Task Manager` 或 AppId 含 `5E8FC15D-96C5-8C7D-B1AF-2757B67E4C6D`），补 `taskmgr` 进程别名并以 `%SystemRoot%\System32\Taskmgr.exe` 直接启动，注入 `__COMPAT_LAYER=RunAsInvoker` 使任务管理器以中等完整性运行后入卡（custom chrome、定位、切换、清理正常）。所有候选/隐藏/preferred/visibleOthers/AdoptPending 路径过滤提权窗口；已有管理员权限 Taskmgr 时只提示且不隐藏、不 Attach、不反复失败。实测中等权限 Taskmgr 入 C1、截图确认、dsh↔Task Manager 往返复用窗口、提权实例边界无 Attach/Position failed。最终 hash `8AEE20AB...`，CardDesk pid `12880`、EdgeGlide `31056`、Taskmgr `28236`，settings `51B4C07C2406691D`。累计审计 68 个应用：59 ADOPTED / 9 NOT_ADOPTED。限制：卡片内 Task Manager 为非提权实例，管理员专属操作受限；已有管理员实例需先关闭再由 CardDesk 重开。
> R43 配置“以管理员身份启动”：设置窗口新增“启动方式 → 以管理员身份启动”开关及说明（保存后下次启动生效；开启会弹出 UAC 请求管理员权限，可直接接管管理员任务管理器；开机自启同样遵循；关闭则普通启动）。`DeskSettings.RunAsAdministrator` 默认 false；`Program.Main` 启动时读取设置：已有实例直接退出不弹 UAC，否则用 `runas` 重新拉起自身，UAC 取消/失败记录日志并回退普通启动。权限过滤改为“窗口权限是否高于自身”判断，管理员模式不再对任务管理器注入 `RunAsInvoker`，直接接管管理员任务管理器；普通模式保持 R42 行为。实测：设置界面真实勾选/保存 true（哈希 `1292E614AFEE7F36`）、开启时重复启动不弹 UAC/进程数保持 1、取消勾选保存 false（哈希 `045F217D1F82D208`）、普通模式任务管理器接管回归通过。实际 UAC 提权确认后的管理员模式运行尚未自动化验证（需用户点击 UAC）。最终 hash `7B2602CB...`，CardDesk pid `39292`、EdgeGlide `37492`、Taskmgr `28236`。
> R44 第七批应用审计：`Visual Studio Code`、`Logi Options+`、`Grok Build` 3/3 ADOPTED（均 `Chrome_WidgetWin_1`、customChrome=True、cropTitlebar=True 42 DIP、fitClient=True，score=960）；VS Code 关闭后本批新启动的 `Code` pid 29112 残留由 runner 兜底结束，其余无残留；settings 恢复 `045F217D1F82D208`、`RunAsAdministrator=False`。累计审计 71/124（62 ADOPTED / 9 NOT_ADOPTED）；剩余 53 行含 CardDesk 自身（已过滤）与用户正在用的 Git Bash（跳过），约 51 个可继续，多为系统管理/安全/远程/隐私/正在运行应用。
> R45 “立即以管理员身份重启”按钮：设置“启动方式”区在复选框右侧新增按钮；点击自动勾选管理员启动、保存当前设置并关闭设置，由 DeskController 用 `runas` 启动 `CardDesk.exe --elevated-takeover`，成功后 `RequestExit()`，新管理员实例最多等待 15 秒获取旧实例释放的互斥量；取消 UAC 记录 `AdminRestart: elevation failed/cancelled err=1223` 并留在当前普通实例。实测构建 hash `A669D668...`、45/45 测试；截图确认按钮及说明；真实触发普通启动 UAC（用户 20:59 保存 `RunAsAdministrator=True` 后重启），用户取消后日志 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`、正常启动完成；最终 CardDesk pid `29604`、EdgeGlide `28324`、Taskmgr `28236`，settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。实际点击新按钮并同意 UAC 的完整管理员接管路径待用户手动验证。
> R46 橙色复选框/单选框全局样式：新增 `UiTheme.cs`，`Program.Main` 创建 `Application` 后注册 `CheckBox`/`RadioButton` 隐式样式；选中填充橙色 `#FFFF8A3D`（白色对勾/圆点），未选中深色底、悬停/聚焦橙色边框、禁用半透明，支持复选框不确定态；两份 ControlTemplate 解析通过。部署 hash `F4A58293...`，CardDesk pid `20620`（管理员）、EdgeGlide `35348`、Taskmgr `28236`，settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。设置窗口截图确认可见的 4 个“显示”复选框均为橙色填充+白色对勾；管理员窗口 UIPI 阻止普通权限自动化的滚轮/点击，下方同一全局样式的复选框未逐一滚动验证；当前源码无 RadioButton 实例，仅模板解析验证。另：用户随后已实际点击“立即以管理员身份重启”并同意 UAC（21:08 日志 `Controller: Exit` → `Main: RunAsAdministrator=true; already elevated` → `elevated-takeover` → `Main: starting`），R45 全链路已验证通过。
> R47 消息接入可行性实测：微信 4.2.1.11 主窗口（`0x300988`，`Qt51514QWindowIcon`，标题 `Weixin`）UI Automation 子元素为 0、标题无未读数；企业微信 5.0.2.6008 未运行，测试启动为 `WeChatLogin` 登录窗口（UIA 仅 1 个空 Pane，未登录无法测消息列表，测试后已关闭）；钉钉本机未安装。Windows `UserNotificationListener` 在本机非打包桌面进程可用，`GetAccessStatus()=Allowed`，读取到 4 条活动 Toast 来源（Defender、Explorer×2、截图工具，无微信/企微通知）。结论：右下消息栏和工作台角标可做，推荐以 Toast 通知监听为主（角标为通知计数，非真实未读会话数，需要通知访问权限），保留标题回退；当前微信/企微 UIA/标题无法可靠读取真实未读数，不建议读本地数据库；钉钉待安装后验证。详见 [消息接入可行性实测报告](../tests/message-integration-feasibility.md)。
> R48 Windows Toast 消息接入：新增 `NotificationMonitorService`（后台 PowerShell 5.1 helper 调用 `UserNotificationListener` 读取活动 Toast，每 2 秒输出 JSON；父 PID 检查/Dispose 结束、15s 重试、`Unspecified` 时请求一次通知权限）；`DeskController.MonitorNotifications` 将新的微信/企业微信/钉钉 Toast 写入右下消息栏并按活动通知数更新工作台角标；`RecentAppItem.NotificationCount` + `DeskView` 绘制橙色角标；新增 `clearmessages` 诊断命令。实测部署 hash `41F90605...`，helper pid `10136`、`status=Allowed active=4`；本机微信 AUMID 测试 Toast 活动数 4→5，日志 `Notification: new kind=WeChat source=微信`、`RecentApps: ...微信[...]x1:notify1`；底部截图确认微信图标橙色角标 `1`、消息栏显示中文 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`；删除 Toast 后计数回 4/角标消失，`clearmessages` 后“暂无消息”。最终 CardDesk pid `2580`（管理员）、EdgeGlide `11592`、Taskmgr `28236`、helper `10136`，settings `1292E614AFEE7F36`。限制：计数是活动 Toast 通知数而非软件真实未读会话数；仅用本地 Toast 验证微信映射，未收到真实微信/企微/钉钉消息；需通知访问权限。
> R49 工作台角标改为纯红点：按你的要求不做 OCR，也不在角标显示数字；只保留“消息提示+有消息工作台图标红点”。`DeskView` 角标由橙色数字圆改为纯红点（`#FFEF4444`、5 DIP、深色描边），内部仍按 `NotificationCount > 0` 判定；消息提示栏不变。部署 hash `E0F066E3...`、0 警告 0 错误、45/45 测试；本地微信 AUMID Toast 后日志 `Notification: new kind=WeChat source=微信`、`RecentApps ...微信...:notify1`，底部截图确认红点无数字 + 消息栏中文提示；移除 Toast 后活动通知回 3、红点消失，`clearmessages` 后“暂无消息”。最终 CardDesk pid `34868`（管理员）、EdgeGlide `17720`、Taskmgr `28236`、helper `5828`，settings `1292E614AFEE7F36`。

## 一句话结论

**整个项目仍未闭环。** 卡片容量、固定归属、最近应用调度和跨页规则已形成较完整闭环；R20 的最近应用删除已加入“全部实例优雅关闭、确认退出、超时保留”的专项事务；R23/R24 已统一普通经典应用与 UWP Calculator 的卡片顶部栏，并修正应用目录打开不落卡。但通用关闭卡片/退出、Windows Terminal 宿主、隐藏/恢复和异常回收之间仍缺少统一状态机；`--command closeapp`、自绘卡头关闭卡片、应用自绘标题栏 X 仍未全部切换到该事务。

## 文档地图

| 文档 | 负责的问题 | 读者重点关注 |
|---|---|---|
| [01-architecture-and-state.md](./01-architecture-and-state.md) | 系统组成、状态归属、数据流、运行循环 | 为什么同一个“应用”会在多个集合里失去同步 |
| [02-window-takeover-and-chrome.md](./02-window-takeover-and-chrome.md) | 窗口枚举、匹配、接管、改样式、裁剪、原生控制栏 | 普通/经典/UWP 窗口如何统一为 CardDesk 顶部栏及剩余例外 |
| [03-close-lifecycle.md](./03-close-lifecycle.md) | 所有关闭入口、退出、关闭卡片、关闭应用、缺口与目标状态机 | **核心文档**：关闭逻辑缺在哪里 |
| [04-card-and-recent-dispatch.md](./04-card-and-recent-dispatch.md) | 多应用卡、容量规则、最近应用、分页、聚焦/详情 | 哪些逻辑已相对完整，不能与关闭逻辑混为一谈 |
| [05-visibility-restore-and-compatibility.md](./05-visibility-restore-and-compatibility.md) | 隐藏、最小化、离屏停放、恢复、特殊应用、部署漂移 | 为什么“隐藏后还能切回”并不稳定 |
| [06-market-comparison.md](./06-market-comparison.md) | 同类/相邻产品的公开资料及可借鉴设计 | 别重复造轮子，也别照搬不适用的机制 |
| [07-roadmap-and-acceptance.md](./07-roadmap-and-acceptance.md) | 缺口优先级、实施顺序、验收矩阵、完成定义 | 下一步怎么改、怎样才算真的闭环 |
| [08-other-subsystems.md](./08-other-subsystems.md) | 外围 UI/托盘/系统集成/EdgeGlide/构建测试 | 除关闭、接管、调度之外还有哪些处理逻辑和状态 |

## 状态标签约定

所有专题文档统一使用以下标签，避免把“写了代码”写成“已经可靠”：

| 标签 | 含义 |
|---|---|
| `[实现]` | 当前源码中能找到对应路径；不等于已通过实机验收 |
| `[历史验证]` | 仓库测试文档或本轮之前的实际操作记录支持；不代表当前源码重新全量验收 |
| `[未验收]` | 当前源码有代码路径，但最近改动后没有完整证据；不得对外宣称稳定 |
| `[缺陷]` | 静态审计已确认缺少状态、同步或恢复闭环 |
| `[建议]` | 目标设计或路线图，不是现状 |

本文档集初始审计后按 R20–R23 增量更新；各轮实现、部署与验证记录见 [测试用例](../tests/CARD-DESK-TEST-CASES.md) 与 [测试结果](../tests/test-results.md)。

## 统一术语

| 术语 | 含义 |
|---|---|
| 卡片 / 卡槽 | `settings.Cards[i]`。现代码固定每屏 3 个槽，可多屏；卡片删除时同屏后项左移、尾部补空槽 |
| 绑定应用 / `BoundApps` | 某卡“拥有的应用集合”，最多 3 个；是持久化的期望归属，不等同于进程还活着 |
| 顶部应用 / `AppKey` | 卡当前展示的应用，必须属于该卡 `BoundApps`；切换顶部不改变归属 |
| 托管窗口 / `_managed` | 当前被 CardDesk 改写样式、定位、裁剪的**窗口句柄**记录，仅一张卡一个活动窗口 |
| 最小化后台 / `_backgroundMinimized` | 因切走顶部应用或模式切换而被 CardDesk detach 的句柄集合；仍存活、可再调度，但不在 `_managed` |
| 工作台（原“最近应用”） | 底部 dock，用户界面自 R26 起更名；内部 `State.RecentApps`/文档历史仍沿用旧名；每个工作项显示真实应用图标（R27 起放大为 30×30 纯图标，不再显示名称文本） |
| 视图隐藏 / `_viewHidden` | 因聚焦、详情或每屏可见卡数限制暂不显示的在管窗口；与“后台应用已关闭”无关 |
| `_originalStates` | `WindowManager` 缓存的原始样式、扩展样式、位置与自定义边框判定，用于恢复 |
| 视图模式 | `desktop` 分屏、`focus` 单卡放大、`detail` 全内容区 |
| 关闭 | 语义上应指结束应用进程/会话；**当前 UI 的叉号实际是“关闭整张卡片并发送关闭请求”** |
| 隐藏 / 调度 | 只改变可见性、前台或卡片顶部，不结束进程 |
| 退出CardDesk | 还原其改过的窗口和系统 UI，然后退出壳；不是关闭用户应用 |

## 当前闭环程度速览

| 领域 | 判断 | 依据 |
|---|---|---|
| 每卡最多 3 个固定应用、旧配置迁移 | 基本闭环 `[实现]` `[历史验证]` | `CardConfig.Normalize`、`CardPlacementPlanner`、37 项规则测试记录 |
| 新应用归属、最近应用选择顶部 | 基本闭环 `[实现]` `[历史验证]` | 规则 1–4、`PlaceNewApp`、`ActivateBoundApp` |
| 最近应用/应用目录/切换选择器打开应用都落卡 | 已修复 `[实现]` `[已实机验证]` | R24 应用目录回调改走 `PlaceNewApp(origin:catalog)`；`Microsoft.Windows.Computer` 补 explorer.exe 身份；R25 启动器/欢迎窗后出现的主窗口可替换接管（百度网盘） |
| 启动器/欢迎窗被另一进程主窗口替换 | 已实现 `[已实机验证]` | R25 `AdoptPendingTargets` 检测槽内隐藏/最小化托管窗与另一进程可见候选；`AdoptReplacement` 接入百度网盘 `BaiduNetdiskUnite` 主界面 |
| 底部最近应用不改卡归属 | 基本闭环 `[实现]` `[历史验证]` | R16/R17 日志与测试 |
| **工作台（原最近应用）删除：关闭该应用全部实例** | 专项闭环 `[实现]` `[已实机验证]` | R20 事务 + R21 交互 + R25 收尾 + R26 改名：长按 2 秒编辑 → 确认 → 枚举真实实例 → `WM_CLOSE`；8 秒宽限后若只剩隐藏/最小化（托盘驻留）则强制结束进程树及目标启动器；可见保存确认仍保留。成功后最近项与卡片绑定同时移除，空卡收起（豆包/百度网盘实机通过）。R33 起 `_viewHidden` 停靠窗不参与“可见保存确认”判断，工作台删除并清理同身份别名绑定（真实 Clash Verge 删除需用户重试验证；记事本停放删除已实测） |
| 工作台显示与命名（R26/R27/R33） | 已实现 `[已实机验证]` | 底部标签/删除对话框/状态提示改为“工作台”；工作项显示真实应用图标（Start Menu 图标/可执行关联图标），R27 起改为 42×42 纯图标按钮、图标 30×30、不再显示名称文本（悬停 tooltip 仍显示名称）；R33 起最多 20 项、按数量自适应间距，不再按 `SemanticBucket` 去重（同一应用的静态/动态别名可同时显示） |
| 工作台应用目录点击（R28） | 已实现 `[已实机验证]` | 目录按钮命中优先；目录窗关闭/重开清理 `_appCatalogWindow` 失效引用、已打开时重新激活；提示窗强制鼠标穿透；实测悬停提示出现后点击可打开，点 X 关闭后再次点击可重新打开，目录内记事本条目可启动并落卡 |
| 应用接管检查（R29） | 已实现 `[已实机验证]` | `--command "adoptcheck:AppId/应用名/静态key"` + `tests/carddesk-adopt-check.ps1`；`adoptcheck:notepad`、已安装 AppId、已绑定应用复检、`NOT_FOUND` 均实测；`ADOPTED` 输出 slot/hwnd/class/pid/process/title/`customChrome`/裁剪/`fitClient`/`originalStyle`/`resolverScore`/耗时；检查走正常 `PlaceNewApp`，可能把应用加入卡片/新页，检查后按需移除 |
| 全量应用适配审计（R30，进行中） | 部分完成 `[待动态验证]` | 静态清单 124 个安装应用：75 EXE / 35 UWP / 14 Shell；`adoptaudit:static` 不启动应用，报告写入 `%LOCALAPPDATA%\CardDesk\adopt-audit-static.tsv`。逐应用启动/接管验证尚未执行；动态审计需受控运行并跳过或确认系统管理工具、UAC、登录/首次运行类条目 |
| 第一批 20 应用动态审计（R31） | 部分完成 `[已实机验证]` | 17/20 ADOPTED，3 NOT_ADOPTED（截图工具/步骤记录器/任务管理器）；经典 Win32 与 UWP ApplicationFrameWindow 通用路径重复验证；固定归属、每卡 3 应用、跨页新建、单/多应用关闭规则通过；详细表见 `tests/adopt-audit-batch1.md` |
| 空屏回收与卡片应用列表（R32） | 已实现 `[已实机验证]` | 完全空的三卡页自动移除（日志 `PagesTrim: cards=3 page=0 selected=2`）；卡片头部列表按钮弹出该卡绑定应用（日志 `CardAppsOpen` / `CardAppsSwitch`），实机在 C1 查看 3 个应用并切换到 CardDesk；分页规则仍检查当前屏三张卡容量 |
| 弹窗外点关闭、宽度提示条、页点与快捷键（R33） | 已实现 `[已实机验证]` | 应用目录/设置/卡片应用列表打开后点击弹窗外空白均关闭且 CardDesk 不崩溃；列间显示 5×64 宽度提示条（截图确认）；底部工作条顶部绘制页点（当前白/其余灰），点击与 Win+1/2/Left/Right 切屏实测通过；详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md) |
| 默认单实例与工作台右键新建实例（R34） | 已实现 `[已实机验证]` | `TryLaunch` 默认检查 `GetAppInstanceHandles`，已有实例时写 `Launch: skip existing-instance` 并跳过；`ApplyConfigurationAsync` 复用隐藏已有窗口并做同身份 in-flight 去重。工作台左键不新增实例（实测 1→1、2→2）；右键记事本创建第二个实例（1→2，`RecentNewInstance: created before=1 after=2`），工作台显示 `[notepad]x2`；清理后 Notepad 0 个、C1 恢复 `dsh,code`。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md) |
| 全量闭环验收与回归修复（R35） | 已实现 `[已实机验证]`（部分边界待补测） | 修复应用目录点击崩溃与 IE 误匹配；启动同身份绑定归一化（6→3 卡）；工作台按身份聚合 6 图标；多实例左键循环/右键接入卡片；hide-unhandled 包含最小化可见窗；微信主窗优先选择。实测覆盖应用目录、工作台长按取消/确认删除、多实例循环与删除、卡片应用列表切换；卡片头部关闭/外部关闭自动重启/设置弹窗/多页页码/宽度拖拽尚未在本轮重新覆盖。详见 [测试记录](../tests/test-results.md) |
| 关闭闭环与启动范围控制（R36） | 已实现 `[已实机验证]` | `ApplyConfigurationAsync` 增加 `launchSlot`：启动/模式切换可启动全部，点开/切换/点击等待卡片只启动指定目标，删除后自动切换不启动其他应用。实测 C1 多应用卡头部关闭（`CardClose boundCount=3`、Notepad 退出、C1 恢复 `dsh,code`）；Alt+F4 关闭 Notepad 后点击 C2 Clash，Notepad 保持 0 个不被自动重启；点击 C1 等待卡片才 `Launch notepad` 并 Attach。设置弹窗/多页页码/宽度/详情仍以历史 R33 验证为主，本轮未重跑。详见 [测试记录](../tests/test-results.md) |
| UI 边界复验（R37） | 设置外点关闭/宽度拖拽 `[已实机验证]`；详情 `[未验证]` | 真实点击设置按钮后点击窗外：`Settings: dialog closed accepted=False`，CardDesk 存活；真实拖动列间分隔条 `ThreeSpans 4/4/4→3/5/4→4/4/4`，settings 哈希恢复。详情模式未重跑；多页页码/Win 快捷键沿用 R33 历史验证。详见 [测试记录](../tests/test-results.md) |
| 应用切换闪屏修复（R38） | 已实现 `[已实机验证，限 Clash/Edge]` | 旧窗口改为屏幕外停靠保留渲染表面；新窗口先定位再停靠旧窗口；iconic/hidden 绑定窗口预停靠到屏幕外。截图对比：修复前 Edge 切入时内容区黑屏一帧；修复后 Clash→Edge 与 Edge→Clash 均直接显示完整目标页面，无空卡片/黑屏/原位置闪窗。截图采样约 120–140ms，亚帧级闪屏仍需肉眼确认。详见 [测试记录](../tests/test-results.md) |
| CardDesk 自过滤与单实例（R39） | 已实现 `[已实机验证]` | 应用目录过滤后 `raw=124 filtered=123`，工作台无“车机桌面”；重复启动 CardDesk 被互斥量拦截并记录 `Main: another instance already running; exiting`，进程数保持 1；EdgeGlide 孤儿被新实例接管并在退出时结束；Resolver token 前缀需长度 ≥5，修复 Task Scheduler 误匹配 taskmgr。详见 [测试记录](../tests/test-results.md) |
| UWP 关闭宽限与陈旧命令（R40） | 已实现 `[已实机验证]` | 共享系统宿主超时后额外等待 6s 再判定失败、不杀共享宿主；无实例时 `--exit/--command` 不写命令文件，启动清理陈旧 `command.txt`；审计 runner 支持全满卡片探测页。batch2/3/4 共 33 应用（8/4、9/2、10/0），累计 53/124。详见 [测试记录](../tests/test-results.md) R40 与 [batch2](adopt-audit-batch2.md)/[batch3](adopt-audit-batch3.md)/[batch4](adopt-audit-batch4.md) |
| NVIDIA 别名与 batch5/6 审计（R41） | 已实现 `[已实机验证]` | 为 NVIDIA Control Panel 追加 `nvcplui` 进程别名，复测由 NOT_ADOPTED 变为 ADOPTED（`#32770`、score=900）。batch5 9/1、batch6 4/1；累计 68 个应用（58/10），剩余 56 行含自身/跳过的 Git Bash。Outlook classic/Windows Media Player 仅验证到加载/首启窗口。详见 [测试记录](../tests/test-results.md) R41 与 [batch5](adopt-audit-batch5.md)/[batch6](adopt-audit-batch6.md) |
| 任务管理器适配（R42） | 已实现 `[已实机验证，中等权限入卡]` | 识别 Taskmgr、补 `taskmgr` 别名，直接启动并注入 `__COMPAT_LAYER=RunAsInvoker` 以中等权限入卡；提权候选全路径过滤，已有管理员实例只提示、不隐藏、不 err=5；实测 C1 接管、往返复用窗口、管理员实例边界通过。详见 [测试记录](../tests/test-results.md) R42 与 [任务管理器适配报告](task-manager-adaptation.md) |
| 管理员启动配置（R43） | 已实现 `[设置/保存/重复启动已实机验证；管理员 UAC 确认路径待用户验证]` | 设置“启动方式 → 以管理员身份启动”开关 + 说明；`RunAsAdministrator` 保存到 settings；启动时 `runas` 自提权、取消回退普通启动、已有实例不弹 UAC；权限过滤按相对自身权限比较，管理员模式可直接接管管理员任务管理器。详见 [测试记录](../tests/test-results.md) R43 与 [管理员启动配置报告](admin-startup-option.md) |
| 第七批应用审计（R44） | 已实现 `[已实机验证]` | Visual Studio Code、Logi Options+、Grok Build 3/3 ADOPTED（Chromium/Electron，customChrome、crop 42 DIP、fitClient）；VS Code 本批新启动残留进程已兜底结束；基线 `045F217D1F82D208` 恢复。累计 71/124（62/9），剩余 53 行约 51 个可继续。详见 [batch7 报告](adopt-audit-batch7.md) |
| 立即以管理员身份重启按钮（R45） | 已实现 `[已实机验证，含用户点击按钮+UAC 同意]` | 设置“启动方式”区新增按钮；点击先保存并 `runas` 启动 `--elevated-takeover` 子进程，旧实例退出，新实例等待互斥量；取消 UAC 记录 err=1223 并留在当前普通实例。用户 21:08 实际点击并同意 UAC：`Controller: Exit` → `RunAsAdministrator=true; already elevated` → `elevated-takeover` → `Main: starting` → `ApplyConfig: completed`，管理员接管通过。详见 [测试记录](../tests/test-results.md) R45/R46 与 [管理员重启按钮报告](admin-restart-button.md) |
| 橙色复选框/单选框样式（R46） | 已实现 `[已实机验证（可见复选框）；RadioButton 无实例仅模板解析]` | `UiTheme` 注册全局 CheckBox/RadioButton 隐式样式；选中橙色 `#FFFF8A3D` 填充+白色对勾/圆点，深色未选中底、橙色悬停/聚焦边框；截图确认设置窗口 4 个显示复选框橙色；部署 hash `F4A58293...`、CardDesk pid20620（管理员）/EdgeGlide35348/Taskmgr28236。详见 [测试记录](../tests/test-results.md) R46 与 [橙色控件样式报告](orange-toggle-style.md) |
| 消息接入可行性调研（R47） | 已完成 `[实测]` | 微信 UIA 0 子元素、企微登录窗口仅 1 个空 Pane、钉钉未安装；通知监听 API 可用（Allowed，4 条活动 Toast，无微信/企微样本）；建议 Toast 通知监听为主 + 标题回退，角标显示通知计数。详见 [报告](../tests/message-integration-feasibility.md) |
| Windows Toast 消息接入（R48） | 已实现 `[已实机验证（本地微信 AUMID Toast）]` | 后台 helper 每 2s 读活动 Toast；新微信/企微/钉钉通知写入消息栏；工作台图标右上角橙色角标显示活动通知数；本地测试 Toast 4→5、角标 1、中文消息栏正常；删除后回 4/角标消失。最终 hash `41F90605...`、CardDesk pid2580/EdgeGlide11592/Taskmgr28236/helper10136；settings `1292E614...`。详见 [测试记录](../tests/test-results.md) R48 与 [通知接入报告](notification-integration.md) |
| 工作台红点提示（R49） | 已实现 `[已实机验证（本地微信 AUMID Toast）]` | 纯红点无数字；本地测试 Toast 后微信图标红点 + 消息栏中文提示正常；移除后红点消失、消息栏“暂无消息”。部署 hash `E0F066E3...`、CardDesk pid34868（管理员）/EdgeGlide17720/Taskmgr28236/helper5828。详见 [测试记录](../tests/test-results.md) R49 与 [通知接入报告](notification-integration.md) |
| 卡片头部“关闭”按钮（R26） | 已实现 `[已实机验证]` | 单应用卡：关闭该应用全部实例→移除绑定→空卡收起；多应用卡：只关闭当前顶部应用→移除其绑定→保留卡片并切到剩余绑定应用；与工作台删除共用 8 秒宽限/托盘隐藏强制收尾；`--command closecard` 仍是旧 legacy 路径 |
| 通用“关闭单个应用”入口（`closeapp`） | **未完整闭环** `[缺陷]` | 仍只向当前选中卡活动窗口发异步请求；生产删除入口已有事务，但其他打开的关闭路径未统一 |
| 关闭整张卡 | **未闭环** `[缺陷]` | 立即移除跟踪和绑定，不等应用真正退出；后台枚举只覆盖一类隐藏状态 |
| 应用自行退出/关闭后的最近应用收尾 | **已实现** `[已实机验证]` | 最近应用只保留实际运行实例；全部实例关闭后的同 Tick/下一次刷新自动移除。普通关闭仍保留卡片绑定作为期望配置；显式最近删除成功后同时移除卡片绑定并收起空卡（R25） |
| 统一顶部控制栏 | 普通经典与 UWP 已实现 `[已实机验证]`；Windows Terminal 仍是显式例外 `[未闭环]` | R23 经典 Win32/WPF/WinForms/Notepad/CabinetWClass 统一走 CardDesk 自绘头部、去掉原生 caption；R24 UWP `ApplicationFrameWindow` 也走自定义头部并按实测标题行裁剪（Calculator 32.67 DIP @150%）；仅 `CASCADIA_HOSTING_WINDOW_CLASS` 保留原生栏 |
| 隐藏后恢复内容正确 | **未闭环** `[未验收]` | 最小化+隐藏造成合成窗口黑/白/残影；源码已改离屏停放等策略，但无当前全类回归，且安装版落后于源码 |
| CardDesk 退出还原 | 部分闭环 `[实现]` `[历史验证]` | 对 `_managed` 做原样式/位置恢复、后台还原、任务栏与 EdgeGlide 收尾；缺崩溃持久化恢复与关闭并发 |
| 持久化与部署一致 | 本轮已对齐 `[已核实]` | 初始审计时安装 DLL 落后于源码；R20 已用当前源码重新 Release 发布，安装与 `dist` SHA256 一致。后续每次发布仍需保持该纪律 |

## 文档维护规则（逻辑一致性）

1. **单一事实来源**：初始审计基线为 `cff1c6c`，R20–R23 增量以当前源码与最新提交为准；历史迭代文字保留在 [card-desktop/README.md](../README.md)，若与本系列冲突以本系列为准并修其中一方。
2. **不升级证据等级**：有代码写 `[实现]`，有测试证据才写 `[已验证]`/`[历史验证]`，缺证据写 `[未验收]`，设计内容全部标记 `[建议]`。
3. **术语不漂移**：关闭、隐藏、移除归属、退出壳分别表述；不再用单独“关闭卡片会真正关闭应用”概括所有情况。
4. **改代码同步改文档**：任何涉及 `RemoveCardAt`、`CloseSelectedApp`、`OnWindowControl`、`IsNativeFramedWindow`、`ApplyViewVisibility`、`ApplyCustomChrome` 的修改，必须同步更新 02、03、05 及 07 验收矩阵。
5. **源码与二进制分开**：未经部署、重启、截图/进程实测的修改继续标 `[未验收]`；构建产物不入库。
