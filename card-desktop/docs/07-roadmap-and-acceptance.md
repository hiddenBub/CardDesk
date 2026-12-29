# 07 缺口优先级、修复路线与验收标准

> 以下全部是 `[建议]` / 目标，不是已实现承诺。当前基线：本地与 GitHub `main` 为 `cff1c6c`；文档审计日 2026-12-27。

## 1. 优先级路线

### P0-1 定义并落地“关闭事务”

**问题**：C1–C14（[关闭生命周期](./03-close-lifecycle.md)）——发消息后立即删卡/Forget，应用仍可能活着；关闭单应用留下陈旧绑定；退出与强制无协议。

**改动建议**：

1. 把 `CloseSelectedApp`、`RemoveCardAt`、`CloseOtherBoundApps` 的调用集中到一个 `AppLifecycleService`（或控制器内独立子模块），禁止 UI 直接 `PostMessage`+`Forget`。
2. 新建 `AppInstance` 状态 `Starting / RunningManaged / Parked / ClosingRequested / ClosingPending / Exited / CloseFailed`；连同 `ProcessId`、进程开始时间、原 HWND 集合/归属卡。
3. `CloseInstance`：WM_CLOSE 后异步等待（例如可配置 5–10s，不阻塞 WPF UI），期间 UI/日志更新；检测到退出后才移除 `AppInstance` 的窗口集合。若托盘/取消/无响应保留 `CloseFailed` 可重试/取消。
4. `CloseCard`：按实例逐个/并行发起，记录每个结果；全部成功才移除卡和绑定/Save；部分失败保留卡、显示失败项，不丢失原样式/位置缓存，不再用“已关闭”假状态。
5. `RemoveCardKeepRunning` 与 `Exit` 分离：前者先还原窗口原始样式/位置并解除绑定，不杀进程；后者还原所有 CardDesk 接管后退出。
6. 所有 `PostMessage` 返回失败要记录；事件日志字段：`Close opId source app card hwnd pid fromState result`。

### P0-2 统一顶部栏策略，不再按模糊启发式留原生栏

**问题**：R23 前 `IsNativeFramedWindow` 按 `WS_CAPTION` 把经典 Win32/WPF/WinForms 归为原生，导致卡内保留原生栏并隐藏 CardDesk 卡头；R23 已统一普通窗口，R24 已统一 UWP `ApplicationFrameWindow`（实测标题行裁剪）；仅 Windows Terminal `CASCADIA_HOSTING_WINDOW_CLASS` 仍为显式原生例外。

**改动建议**：

1. 提取 `ChromeClassifier`/`ChromePolicy` 单一决策点：`CustomManaged`、`NativeEmbedded`、`Unsupported`；把命中原因写入 Attach 日志；删除重复分散判断。
2. 对可安全去 caption 的应用（Chromium、Qt、自有无边框 WPF、经过验证的经典 Win32）一律 CardDesk 自绘标题栏，并保证 CardDesk 的关闭/切换/添加命中区唯一可见。对不能安全接管的类别（UWP共享宿主、提权等）明确声明例外并在卡头显示兼容提示或采用受控宿主，不能留两套不可预测控件。
3. 用实际窗口客户区/非客户区尺寸而非硬编码 42 DIP；多 DPI、显示器切换重算，不把视觉偏移用盲目 F11 补。
4. Windows Terminal/Console 若要继续支持，独立子项目用 ConPTY+终端渲染器在 CardDesk 窗口内承载，稳定之前将经典 Console 从“可统一 chrome”降级为明确 unsupported/compat 模式，不在主程序用窗口样式 hack。
5. 输入 guard 不应仅用固定坐标阻断系统按钮；与统一 chrome 后仅保留必要键盘快捷键保护，坐标 fallback 有实际验证矩阵。

### P0-3 修复显示/恢复生命周期

**问题**：[05](./05-visibility-restore-and-compatibility.md) 的合成窗口黑/白/残影、焦点返回内容不重绘、离屏策略未验收。

**改动建议**：

1. 一个 `VisibilityCoordinator`/明确状态驱动，所有 reduce/move/restore 走同一路径；禁止同时存在多个 `IsMinimized` 标志和 `HashSet` 各管一部分而 UI 自己推断。
2. 对每种合成器做最小复现实验室：Edge/Chromium、Tauri Clash、Qt WeChat、WPF经典、WinForms、UWP；确认是否能在隐藏后恢复像素。
3. 回归以**截图非空/内容一致**和输入可用为准，不以 `IsWindowVisible=true` 为准。若 offscreen 停放未达要求，回退到更可靠的低侵入方式（如 DWM cloaking+重建/宿主隔离）并记录指标，不仅靠 RedrawWindow 碰运气。
4. 保证原位置、原样式、原最小化/最大化/顶层在退出时恢复；保存足够持久化 journal 防崩溃。

### P0-4 对齐源码、安装版与测试

- 初始审计时安装 DLL 03:39:08，源码文件 04:26/04:27 更晚；R20 已用当前源码重新发布并对齐 `dist` 与安装 DLL（SHA256 `9E44E457...`）、记录构建时间与测试证据。但离屏停放/Console等试验改动仍未经全量专项验收，发布包含它们不等于已证明稳定；后续应继续坚持先完成回归再发布。
- 发布前记录 `git commit`、构建时间、dll SHA256、CardDesk 进程启动时间；文档测试章节只记当前 commit 的 fresh evidence。

### P1 运行态、持久化、恢复与可观测性

1. `DesiredBinding`（Card `BoundApps/AppKey`）与 `RuntimeInstance` 分离；R20 已在最近列表先做到“按实际运行实例显示并自动摘除”，但仍靠实时枚举而非持久运行实例模型。持久 JSON 仍保存期望；后续补 session journal、运行态字段和统一 EnsureRunning 点击。已绑定未运行应显示“未运行/点击打开”。
2. 持久化最小 `session-journal`（仅 CardDesk 修改过的窗口句柄、pid、进程创建时间、原始 style/exstyle/placement、原始 visible/minmax、所属卡、启动来源）。正常退出清理；启动检测到上次异常退出时恢复可恢复项、报告失败项。
3. 仅对自己创建的进程记录 Job Object/子进程树（可选），不对共享单实例直接杀树；对拒绝关闭使用超时与用户授权。
4. `ChromePolicy` 和关闭结果作为设置/诊断面板技能：能查看每个 app 命中了哪条规则、是否管理图形、是否在等待关闭、为什么失败；方便逐类适配。
5. 拆分 3347 行控制器职责（窗口生命周期、布局、数据、系统集成）或至少把关闭/恢复抽服务；增加单元测试，避免进一步扩大全局状态耦合。

### P2 产品增强（非先决条件）

- 卡片菜单/快捷键显示操作作用域（关闭应用/关闭卡片/仅移出卡片保留运行/取消）。
- 批量关闭进度、取消/重试、失败列表。
- 可选兼容性配置：每 app 是否接管标题栏、是否允许关闭/强制、是否保留后台、多窗口策略。
- 类似 Workspaces 的工作区捕获/启动与 layout 预设，仅当基础生命周期闭环后做。

## 2. 关闭验收矩阵（必须新建，不替代当前 37 项规则/旧冒烟）

前提：每例记录 `app`、卡号、操作来源、起始运行窗口、`BoundApps/AppKey`、关闭结果、最终进程/窗口/可见性、日志与截图。以下为最低子集：

| ID | 场景 | 期望可观察结果 |
|---|---|---|
| CL-01 | `closeapp` 关闭普通可配合应用 | 发 WM_CLOSE → 状态 Closing → 进程实际退出 → 从 managed 移除；绑定是否保留按明确规则；最近不显示为可切换活跃项；卡占位可重新打开 |
| CL-02 | 应用弹保存确认，用户取消 | 应用仍运行；状态恢复 Running；原卡样式/位置不变；底部不能显示已关闭；关闭整卡不删卡/不丢绑定 |
| CL-03 | 保存确认选不保存退出 | 进程退出得到确认；无残留窗口/句柄/集项；再次打开应用恢复绑定与卡归属 |
| CL-04 | 关闭请求被应用转为最小化托盘 | 判定 StillRunning/隐藏而非退出；提供恢复/重试；不立即 Forget；退出 CardDesk 后仍按原状态策略处理 |
| CL-05 | 应用 hung/忽略 WM_CLOSE | 在超时内 UI 可操作，状态明确 Pending/Failed；可取消/重试；只有用户确认才强制；不得自动重复发消息循环 |
| CL-06 | 三应用卡关闭整卡 | 三个实例均确认终态才删卡/绑定/左移；进度逐项；没有额外隐藏孤儿；保存 JSON 与 UI 一致 |
| CL-07 | 三应用卡中一个关不掉，其余退出 | 不显示整卡成功关闭；保留卡与失败条目、失败状态；已退出项标未运行；可重试/取消，不丢原样式 |
| CL-08 | 用户点应用原生标题栏 X/应用菜单退出 | CardDesk 能感知（轮询或 hook）到 Exited，更新运行态/占位/最近；不留错误“当前顶部仍运行”；不误杀同 PID 其他窗 |
| CL-09 | 应用崩溃/自行退出 | 等同 Exited 清理；无 stale HWND/后台项；绑定按规则保留为未运行或明确移除 |
| CL-10 | 关闭过程中快速重复点叉/重复命令 | 幂等：只有一个关闭 op；不重复 PostMessage / 不误删下一卡 |
| CL-11 | Closing 期间切卡/切视图/添加应用/ApplyConfig | 不被回吸为新 managed/不重新激活；状态和布局一致；冲突命令排队/拒绝日志清楚 |
| CL-12 | 点击 exit/系统关闭 CardDesk | 不关用户应用；所有被接管内容窗口原 caption/位置/可见性按原状态恢复；后台窗能重新看到；任务栏恢复；EdgeGlide 结束；无残留强制头 |
| CL-13 | 强杀 CardDesk 后重启 | 遗留 journal 检测；原窗口样式/位置/可见性恢复可恢复项并报告失败；不会重复 Apply 改坏或藏丢 |
| CL-14 | 高权限/不同架构 app | 接管失败或关闭失败有明确原因/状态；不能假装已管理/已退出 |
| CL-15 | 多窗口/多进程/单实例浏览器 | 记录并处理主窗+ owned 保存窗；共享单实例不杀错其他用户窗口；退出结果真实 |

## 3. 原生栏（Chrome）验收矩阵

每类至少真机窗口常规/聚焦/详情/回桌面各一次，截图检查“只存在一种顶部标题/控制栏”，点击关闭/返回/拖动/输入/焦点有效：

| ID | 类别 | 期望（目标规范） |
|---|---|---|
| CH-01 | Electron/Chromium：Edge、VS Code | CardDesk 头上只有切换/添加/关闭；无系统 caption；无背景残留，关闭命中 |
| CH-02 | Qt：微信登录/主窗 | 登录小窗居中不露原生标题；登录切换 HWND 后仍统一头部且可操作 |
| CH-03 | WPF single-window / WinForms classic | R23 起统一 CardDesk 头并移除原生 caption；带原生菜单/状态栏的经典窗口，这些栏应完整显示在 CardDesk 头部下方，不被遮挡 |
| CH-04 | UWP：Calculator/Settings（ApplicationFrameWindow） | R24 起走 CardDesk 头部并按实测标题行高度裁剪，不能同时出现原生最小化/最大化/关闭与 CardDesk 两套按钮；本轮实机验证 Calculator，Settings 等其余 UWP 仍需补截图矩阵 |
| CH-05 | Windows Terminal CASCADIA、经典 PowerShell | 不再作为普通可剥框窗口；若支持则使用内嵌终端宿主/受控窗口，文本/输入/缩放稳定 |
| CH-06 | 提权/系统窗口 | 明确拒绝或兼容模式；不误拦系统按钮、不残留样式 |
| CH-07 | Tauri/WebView2 Clash、其他 borderless | 裁剪区域与头部高度按实际测量；窗口背景不穿透遮住头部 |
| CH-08 | 应用自带设置/保存对话框 | 不被当卡；由正确 owner 显示；不误配成新卡、不在关闭后被漏管 |

## 4. 隐藏/恢复验收矩阵

| ID | 路径 | 断言 |
|---|---|---|
| RS-01 | desktop→focus→desktop；选中各类型循环 | 每类窗口返回后内容截图与原内容一致（非空白/非浅蓝/非旧位置残影），输入焦点可用 |
| RS-02 | 同卡多应用最近应用来回切换（WeChat↔Youdao 等） | 旧顶后台化、新顶内容真实显示；BoundApps 和各槽不变 |
| RS-03 | desktop→detail→desktop | 退出后 CustomChrome 恢复；原生类按策略；窗口 `CropTitlebar=false` 只影响 detail，返回恢复裁剪 |
| RS-04 | page1→page2→page1、三/两/单布局循环 | 不可见卡没残影、没有越界离屏窗口盖住任务栏；返回后原应用位置/内容正确 |
| RS-05 | 退出 CardDesk | 所有 managed 样式/位置恢复原样，background 与 parked 重新可见，不残留隐藏窗口/任务栏隐藏 |
| RS-06 | 强杀后恢复 | journal 能恢复已接管窗口，报告不可恢复项；原窗口不永久丢样式/隐藏 |

## 5. 测试分层建议

1. **纯逻辑单测**（快速稳定）：关闭状态机（fake clock、fake gateway）、规划器规则、BoundApps 迁移、Visible 集合推导、原始快照恢复顺序。
2. **原生窗口集成**（真实 HWND）：WinForms/WPF fixtures、对话框、控制台。以可自动化读回窗口样式、region、PID、进程退出、Z-order 和像素非空为主。
3. **实机矩阵**：Edge/VS Code/WeChat/Youdao/Clash/Windows Terminal/Calculator/Task Manager 等，截图保存；不把账号内容/私人聊天截图写入仓库文档。
4. **故障注入**：模拟 WM_CLOSE 返回 false、超时、保存取消、托盘隐藏、进程崩溃、CardDesk 被 kill、重启恢复。
5. **持续回归**：当前 37 项纯规则和旧冒烟只覆盖既有功能；每次修改关闭/进入新实验分支必须加本次矩阵对应项并更新证据标签。

## 6. 整个项目闭环的完成定义（DoD）

满足以下全部条件才可对外说“项目逻辑闭环”：

- [ ] 关闭实例、关闭整卡、移出卡保留运行、退出壳语义有清晰 UI、数据、日志且通过 CL 矩阵；
- [ ] 每个关闭结果由真实退出确认，失败/取消/超时、部分关闭均可恢复，不丢样式/绑定/用户数据；
- [ ] 应用自退/崩溃/托盘与恢复一致，无 stale `BoundApps`/最近应用/管理集合；
- [ ] 每类受支持应用只有一个顶部控制栏且可操作，不能用未验证的系统样式 hack 掩盖；
- [ ] 隐藏/恢复像素级内容正确，原样式/位置/焦点可还原，崩溃可恢复；
- [ ] `Binding` 与 `RuntimeInstance` 分离且所有入口统一，不靠多处猜 HWND 集合；
- [ ] 单元 + 原生集成 + 实机矩阵通过，安装 DLL SHA 与测试 commit 一致；文档/源码/证据一致；
- [ ] 未完成了实验（离屏停放/Console接管/terminal-host/HUD）有明确 feature flag 或不被当作稳定特性。

**当前状态：上述 DoD 尚未满足。** 下一步不建议继续增加应用卡片功能，先完成 P0-1 与 P0-2/P0-3 的最小可验证闭环；市场产品的成功做法可作为设计依据，但都需要在 Windows/CardDesk 的权限与窗口模型下重新验收。

## 7. 实施进度（2026-12-27 R20/R21/R22/R23/R24/R25/R26/R27/R28/R29/R30/R31/R32；2026-12-28 R33/R34/R35/R36/R37/R38/R39/R40/R41/R42/R43/R44/R45/R46/R47/R48/R49）

- `[已完成并实机验证]` **最近应用删除专项**：R21 平时无叉号；长按任一最近应用约2秒进入编辑态，除应用目录外的全部最近按钮绕自身中心晃动并显示右上角 `×`（应用目录、模式、消息等静止）；R22 每个按钮进入时获得独立随机初始相位/角度，不再同步摆动；退出后恢复。点击 `×` → 确认窗显示实例数 → 枚举目标应用全部真实顶层实例（含后台/隐藏真实窗口、多进程/多窗口，排除0×0辅助窗）→ 只发 `WM_CLOSE` → 等待真实退出 → 最近项/状态清理；最长8秒失败保留、不静默强杀；取消不关闭；普通关闭后自动从最近项消失（最多一 Tick）；普通关闭时卡片 `BoundApps` 保留为期望配置，R25 显式最近删除成功后则移除绑定并收起空卡。测试与日志见 [tests/test-results.md](../tests/test-results.md)。
- `[已完成并实机验证]` **R22 缺陷修复**：VS Code 点分 shell 身份不再退化为通配 `microsoft` 模式；隐藏 Microsoft Defender 不再被当作 VS Code 实例，真实 VS Code 关闭后不再残留虚假超时项（`IDENT-01..03`）。Git Bash 启动器映射到真实 `mintty` 自绘窗口，进入中间卡并显示 CardDesk 切换/添加/关闭按钮；绑定的等待中/未运行卡片也可用这三个按钮（`IDENT-04`；41 项规则测试通过）。
- `[已完成并实机验证]` **R23 统一普通应用顶部栏**：`IsNativeFramedWindow` 仅剩 `ApplicationFrameWindow`、`CASCADIA_HOSTING_WINDOW_CLASS` 两个原生例外；其余普通窗口（含 WS_CAPTION 的经典 Win32/WPF/WinForms/fixed dialog）统一 `CustomChrome=true` 并剥离原生 caption。经典外框 `FitClientToTarget=false` 保留菜单/状态栏在 CardDesk 头部下方，避免 Notepad 菜单栏顶住操作按钮；自绘壳保持 `CompensateClientInsets` + 42 DIP 裁剪。`ShouldBlockManagedMouse` 只拦原生例外。`CabinetWClass`（Control Panel）与 `Notepad` 实机截图确认 CardDesk 唯一头部/按钮完整/内容正常；退出 CardDesk 后 Notepad/Edge 原样式恢复；`CHROME-01..03` 通过，总测试 44 项。
- `[已完成并实机验证]` **R24 打开落卡与 UWP 头部**：应用目录回调不再直接 `InstalledAppService.Launch`，改为 `PlaceNewApp(origin:"catalog", fromButton:false, highlighted=_selectedCardIndex)`；`Microsoft.Windows.Computer/此电脑` 补 `explorer.exe` 可执行身份提示，可匹配英文 `This PC` 窗口。实机 `catalogapp:Microsoft.Windows.Computer` 日志出现 `PlaceApp origin=catalog -> slot=2`、`Attach ... CabinetWClass custom=True`，右卡显示 CardDesk `This PC / 文件` 头部与 Explorer 内容，不再悬浮原生窗口。`ApplicationFrameWindow` 改为 custom chrome，`MeasureApplicationFrameTitlebarDip` 实测 Calculator 32.67 DIP @150% DPI，按 `CropTitlebarDip` 裁掉自绘标题行；截图确认只剩 CardDesk 头部、内容从 Scientific 开始；`IDENT-05` 通过，总测试 45 项。仅 Windows Terminal 仍为原生例外。
- `[已完成并实机验证]` **R25 多窗口/删除收尾修复**：`AdoptPendingTargets` 支持槽内托管窗口隐藏/最小化后由另一进程可见主窗口替换（百度网盘 `BaiduNetdisk.exe` 欢迎窗 → `BaiduNetdiskUnite.exe` `Chrome_WidgetWin_1` 主界面；`AdoptReplacement` 日志与截图确认主界面落卡并显示 CardDesk 头部）。最近应用删除 8 秒宽限后仅对全部剩余窗口隐藏/最小化的托盘应用强制结束进程树并补杀目标启动器（豆包 pid 12496 tree、百度网盘 pid16812+启动器29544），成功后从所有卡片移除绑定、空卡收起（日志 `cardBindingsUpdated=True activeSwitchNeeded=False`；截图删除豆包后只剩 DSH/Edge 两卡）；可见保存确认/拒绝退出仍保留不杀。`PositionManaged` 仅窗口实际覆盖显示器时才 F11，`UpdateSelectedCardFromForeground` 在切换中不抢选中卡，豆包新启动 `activated slot=2` 无 F11。
- `[已完成并实机验证]` **R26 工作台与卡片关闭语义**：底部“最近应用”更名“工作台”，每项显示真实应用图标（Start Menu 或可执行关联图标）+ 应用名称，标签和图标均可见（截图 `carddesk-r26-workspace.png`）。卡片头部按钮提示“关闭”；单应用卡 Notepad 日志 `CardClose ... boundCount=1` → `cardBindingsUpdated=True activeSwitchNeeded=False` → C3 空卡消失；多应用卡（C3：Notepad+Calculator）`CardClose ... boundCount=2` 只关闭 Calculator → `activeSwitchNeeded=True` → C3 保留并切到 Notepad。`--command closecard` 仍是旧 legacy `RemoveCardAt`。
- `[已完成并实机验证]` **R27 工作台纯图标**：工作项改为 42×42 纯图标 tile（30×30 真实应用图标），移除名称文本；截图 `carddesk-r27-workspace-crop.png` 确认底部“工作台”下方只有放大的 AI 对话/浏览器图标，无名称标签；保留长按编辑/删除、真实图标来源、关闭后同步移除；R27 时最多 10 项，R33 起扩为 20 项。
- `[已完成并实机验证]` **R28 应用目录点击加固**：`HitKey` 先判目录按钮；`OpenAppCatalog` 清理/激活目录窗引用并记录日志；提示窗显式 `WS_EX_TRANSPARENT` 穿透。实测 `DeskView: catalog click` → `AppCatalog: open apps=124`；悬停提示后点击、点 X 后重新点击均打开；目录内记事本条目可启动并落入 C3。
- `[已完成并实机验证]` **R29 应用接管检查**：新增 `--command "adoptcheck:<AppId|应用名|静态key>"` 与 `tests/carddesk-adopt-check.ps1`；实测 `adoptcheck:notepad`、已安装 AppId、已绑定应用复检、`NOT_FOUND`。`ADOPTED` 输出 slot=2、hwnd、class=Notepad、pid、`customChrome=True`、`cropTitlebar=False`、`fitClient=False`、`resolverScore=960`；检查后已清理并恢复配置。适配模型说明见 [01 §7](./01-architecture-and-state.md)。
- `[进行中]` **R30 全量应用适配审计**：新增 `adoptaudit:static`，本机 124 个安装应用静态清单为 75 EXE / 35 UWP / 14 Shell（报告 `%LOCALAPPDATA%\CardDesk\adopt-audit-static.tsv`）。动态逐应用启动/接管审计尚未执行；已撤回“通用规则已验证/正确”的结论，后续按窗口类/样式/身份匹配实测结果归纳通用 profile，只有不可归入通用规则的部分才保留应用级例外。详见 [01 §8](./01-architecture-and-state.md)。
- `[进行中]` **R31 第一批 20 应用动态审计**：17 ADOPTED / 3 NOT_ADOPTED（截图工具、步骤记录器、任务管理器）；经典 Win32/对话框 9 个样本、UWP ApplicationFrameWindow 5 个样本均接管；Git GUI 走标题 token；Windows PowerShell 控制台接管；任务管理器 shell AutoGenerated score=0，截图工具/步骤记录器候选被过滤；固定归属/每卡 3 应用/跨页/单多应用关闭规则均通过；360zip helper 残留、Everything 既有实例、Task Manager 权限无法结束；详见 [adopt-audit-batch1.md](../tests/adopt-audit-batch1.md) 与 [01 §8](./01-architecture-and-state.md)。
- `[已完成并实机验证]` **R32 空屏回收与卡片应用列表**：完全空的三卡页自动移除，实机 `CardClose: slot=3 app=explorer boundCount=1` → `PagesTrim: cards=3 page=0 selected=2`，第二屏消失；`RemoveEmptyPages` 同步修正当前页、选中卡及后续页托管槽位。卡片头部新增列表按钮，弹窗只列该卡绑定应用并支持点击切换；实机 `CardAppsOpen: slot=0 ... bound=[dsh,CardDesk.exe,microsoft.visualstudiocode]` → `CardAppsSwitch: slot=0 from=dsh to=CardDesk.exe`。分页规划仍要求当前屏三张卡各满 3 个应用，并非只看 C3。详见 [04 调度](./04-card-and-recent-dispatch.md)。
- `[已完成并实机验证]` **R33 弹窗/页点/工作台与同身份修复**：应用目录、设置、卡片应用列表改为非模态并由 `Deactivated` 延迟关闭，`_closing` 防关闭重入，弹窗打开时阻止鼠标穿透；实机点击外部均关闭、CardDesk 存活。列间新增 5×64 宽度提示条（截图确认）。底部工作条顶部新增页点并支持 Win+1..9、Win+Left/Right 切屏（实机 `afterDot1=1`、`afterDot0=0`、`Win+2=1`、`Win+1=0`、`Win+Right=1`、`Win+Left=0`）。工作台上限 20 项、自适应间距、不再按语义去重。记事本静态/动态别名验证 `already-bound-identity-home=0 boundKey=notepad`，第二屏停放后 `removerecent:notepad` 成功关闭并恢复 C1 `dsh,code`。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md)。
- `[已实现，待用户重试验证]` **R33 Clash Verge 工作台删除修复**：根因是 Clash Verge 窗口由 C2 静态 `clash` 绑定持有、C6 `io.github.clash-verge-rev.clash-verge-rev` 为同身份别名重复绑定；该窗在非当前页被停靠后仍 `IsWindowVisible=true`，旧 `anyVisible` 误判为可见确认窗，8 秒后拒绝强制结束（日志 `RecentDelete: failed ... reason=timeout-remaining=1 requested=1 remaining=1`）。修复为停靠窗排除出 `anyVisible`，工作台删除按应用身份清理所有别名绑定；尚未实际强制结束 Clash Verge 进程（避免关闭用户代理），需用户重试或明确同意后复测。
- `[已完成并实机验证]` **R34 默认单实例与工作台右键新建实例**：`TryLaunch` 启动前检查 `GetAppInstanceHandles`（含可见/最小化/后台/未跟踪隐藏实例），已有实例时跳过并记录 `Launch: skip existing-instance`；`ApplyConfigurationAsync` 增加隐藏已有实例回退与同身份 in-flight 去重；`GetAppInstanceHandles` 修复切换顶部应用时按新 `AppKey` 误认旧托管窗口的问题（首次测试 Notepad 曾因此被误判已有实例，修正后启动成功）。工作台右键图标直接调用 `OpenRecentAppNewInstance`，`allowNewInstance:true` 绕过守卫并异步检查新窗口；左键保持只切换/落卡。实机：Notepad 1→1（左键）、1→2（右键，工作台 `[notepad]x2`）、2→2（再左键），清理 `requested=2 posted=2` 后 Notepad 0 个，设置恢复测试前哈希 `CFA32FFC168EE42B`。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md)。
- `[已完成并实机验证]` **R35 全量闭环验收与修复**：修复应用目录点击崩溃（移除控制器重复的无保护 `Deactivated → Close()`）；修复 IE 目标 token 误匹配 Explorer；启动 `NormalizeDuplicateIdentityBindings` 将 6 卡收敛为 3 卡（移除 C4/C5 explorer、C6 Clash 重复别名并 `PagesTrim`）；`RefreshRecentApps` 按 `AppIdentityKey` 聚合为唯一 6 个图标，`GetAppDisplayInstanceHandles` 对高置信主窗只保留主窗用于计数/循环，删除仍关闭全部实例；`OpenRecentApp` 多实例循环、`ApplyConfigurationAsync` 的 `preferred-instance` 接管、右键新实例 `attach-to-card`；`hide-unhandled` 扩展到可见但最小化的窗口，Resolver 增加 `TieRank` 主窗优先（微信 0x300988 主窗优先于 0x21051E Photos and Videos）。实机 Notepad：1 实例 → 右键新建并接入 C1（x2）→ 左键循环接管旧实例（仍 2）→ 长按删除 `requested=2 posted=2` 全部关闭。剩余未在本轮重新覆盖：卡片头部关闭、外部关闭后是否自动重启、设置弹窗、多页页码/快捷键、宽度拖拽、聚焦/详情往返；真实 Clash 删除未执行。详见 [04 调度](./04-card-and-recent-dispatch.md) 与 [测试记录](../tests/test-results.md)。
- `[已完成并实机验证]` **R36 关闭闭环与启动范围控制**：`ApplyConfigurationAsync` 增加 `launchSlot`（`LaunchAllSlots=-2` 启动/模式切换、`LaunchNoSlots=-1` 删除后自动切换、具体槽位用于新增/切换顶部/点击等待卡片/实例接管）。实机：C1 多应用卡头部关闭 Notepad（`CardClose boundCount=3` → `RecentDelete requested=1 posted=1` → C1 `dsh,code`）；Notepad 从自身 Alt+F4 关闭后工作台移除但绑定保留，点击 C2 Clash 切换时 `ApplyConfig handles=missing,...` 不再 `Launch notepad`（Notepad 0 个）；点击 C1 等待卡片才 `Launch notepad pid=8108` → `Attach 0x5B00FE`。最终清理并恢复 3 卡/C1=dsh/C2=clash/C3=微信。设置弹窗、多页页码/快捷键、宽度拖拽、详情往返本轮未重跑，仍以 R33 历史验证为主；真实 Clash 强制删除未执行。
- `[部分完成]` **R37 UI 边界复验**：真实点击设置按钮后点击窗外，`Settings: dialog closed accepted=False`，CardDesk 存活；真实拖动列间分隔条 `ThreeSpans 4/4/4→3/5/4→4/4/4` 且哈希恢复；详情模式未重跑（设置滚动区未定位到“单屏”），多页页码/Win 快捷键沿用 R33 历史验证。
- `[已完成并实机验证（Clash/Edge）]` **R38 应用切换闪屏修复**：旧托管窗口后台化改为 `ParkOffscreen` 保留 Chromium/Tauri 渲染表面；`TrackAndPark` 预停靠 visible/iconic/hidden 绑定窗口（屏幕外用 `SW_SHOWNOACTIVATE` 恢复渲染）；`ApplyConfig` 先 attach/`RepositionAll` 新窗口再停靠旧窗口；退出恢复 `_backgroundParked` 原位置，`anyVisible` 排除停靠窗口。帧对比：修复前 Edge 黑屏约 100–150ms；修复后 Clash→Edge（f11 Clash→f12 完整 Edge）与 Edge→Clash（f05 Edge→f06 完整 Clash）均无异常帧。截图采样约 120–140ms/帧，亚帧级闪烁仍需肉眼确认；其他应用未逐个录帧。
- `[已完成并实机验证]` **R39 CardDesk 自过滤、单实例与 EdgeGlide 接管**：应用目录/工作台/卡片选择全部排除 CardDesk 自身（`AppCatalog: raw=124 filtered=123`）；已有单实例互斥量补充重复启动日志并实测第二实例不创建（`Main: another instance already running; exiting`）；新实例接管已有 EdgeGlide 孤儿并在退出时结束（退出后两进程均 0，重启 helper pid 6372）；Resolver token 回退长度 ≥5，修复 `Task Scheduler` 的 `"task"` 误匹配 `taskmgr`。任务管理器仍保持未适配；07:14 的 `Application Hang`（Cross-thread，无托管异常）已记录，重启后正常，具体阻塞点待进一步观察。
- `[已完成并实机验证]` **R40 UWP 关闭宽限与陈旧命令修复**：`RecentDelete` 对超时后仅剩共享系统宿主的场景延长 6s 等待且不杀共享宿主（Weather 首次 8s 超时失败、窗口约 1.8s 后自行关闭；复测约 7.5s 内成功）；`--exit/--command` 在无运行实例时不再写 `command.txt`，新实例取得互斥量后删除陈旧命令文件，修复测试脚本重复 `--exit` 导致新实例 1s 后自动退出；新增全满卡片探测页 runner，batch2/3/4 共 33 个应用（8/4、9/2、10/0），累计审计 53/124，剩余约 69 个可继续（Git Bash 因用户正在使用而跳过，CardDesk 自身已过滤）。
- `[已完成并实机验证]` **R41 NVIDIA Control Panel 别名适配与审计续测**：`AddInstalledTarget` 为 NVIDIA Control Panel 追加 `nvcplui` 进程别名，复测由 NOT_ADOPTED 变为 ADOPTED（`#32770`、score=900、约 0.34s 接管、0.39s 清理）；batch5 9/1、batch6 4/1；累计审计 68 个唯一应用（58 ADOPTED / 10 NOT_ADOPTED），静态表剩余 56 行（含 CardDesk 自身与用户正在用的 Git Bash，约 54 个可继续）。Windows Media Player/Outlook (classic) 仅验证到首启/加载窗口，最终主窗口待后续。
- `[已完成并实机验证]` **R42 任务管理器适配**：Taskmgr 自动提权为高完整性（0x3000），UIPI 使中等 CardDesk 无法 SetWindowLongPtr/SetWindowPos（旧 `err=5`）。适配为识别任务管理器（名称/AppId）、补 `taskmgr` 别名、直接启动并注入 `__COMPAT_LAYER=RunAsInvoker`，使任务管理器以中等权限入卡（C1 接管与截图确认）；各候选/隐藏/preferred/visibleOthers/AdoptPending 路径过滤提权窗口，已有管理员实例只提示、不隐藏、不 Attach、无 Position failed；dsh↔Task Manager 往返复用同一窗口。最终 hash `8AEE20AB...`、CardDesk pid12880/EdgeGlide31056/Taskmgr28236、settings `51B4C07C2406691D`；累计审计 68 个应用 59 ADOPTED / 9 NOT_ADOPTED。限制：卡片内任务管理器为非提权实例，管理员专属操作受限；已有管理员实例需先关闭再由 CardDesk 重开。
- `[已完成并实机验证（UAC 确认路径待用户验证）]` **R43 配置“以管理员身份启动”**：设置窗口新增“启动方式 → 以管理员身份启动”开关与简短说明；`DeskSettings.RunAsAdministrator` 默认 false；`Program.Main` 启动时读取：已有实例直接退出不弹 UAC，否则 `runas` 自提权，UAC 取消/失败回退普通启动；权限过滤按“窗口权限高于自身”判断，管理员模式任务管理器不再注入 `RunAsInvoker`，可直接接管管理员任务管理器。实测 UI 保存 true/false、开启重复启动不弹 UAC、普通模式任务管理器回归通过；最终 hash `7B2602CB...`、CardDesk pid39292/EdgeGlide37492/Taskmgr28236、settings `045F217D1F82D208`。实际 UAC 安全桌面确认与管理员进程接管需用户点击验证。
- `[已完成并实机验证]` **R44 第七批应用审计**：Visual Studio Code、Logi Options+、Grok Build 3/3 ADOPTED（均 `Chrome_WidgetWin_1`、customChrome=True、cropTitlebar=True 42 DIP、fitClient=True、score=960）；VS Code 关闭后本批新启动的 Code pid29112 由 runner 兜底结束；settings 恢复 `045F217D1F82D208`、无残留。累计审计 71/124（62 ADOPTED / 9 NOT_ADOPTED）；剩余 53 行含 CardDesk 自身与用户正在用的 Git Bash，约 51 个可继续，多为系统管理/安全/远程/隐私/正在运行应用。详见 [batch7 报告](../tests/adopt-audit-batch7.md)。
- `[已完成，UAC 同意路径待用户验证]` **R45 “立即以管理员身份重启”按钮**：设置窗口“启动方式”区新增按钮（已提权时禁用并显示“当前已以管理员身份运行”）；点击自动勾选管理员启动、保存设置并关闭设置，`runas` 启动 `CardDesk.exe --elevated-takeover`，成功后旧实例退出，新管理员实例最多等待 15 秒获取互斥量；UAC 取消（err=1223）留在当前普通实例并提示。实测部署 hash `A669D668...`、45/45 测试；截图确认按钮/说明；真实普通启动 UAC 取消回退日志 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`，正常启动完成；最终 CardDesk pid29604/EdgeGlide28324/Taskmgr28236、settings `1292E614AFEE7F36`（`RunAsAdministrator=True`）。实际点击按钮并同意 UAC 的完整路径待用户手动验证。
- `[已完成并实机验证]` **R46 橙色复选框/单选框全局样式**：新增 `UiTheme`，`Program.Main` 创建 `Application` 后注册 `CheckBox`/`RadioButton` 隐式样式；选中填充橙色 `#FFFF8A3D`（白色对勾/圆点），未选中深色底、悬停/聚焦橙色边框、禁用半透明，支持复选框不确定态；两份 ControlTemplate 经 STA WPF `XamlReader.Parse` 解析成功。构建/部署 hash `F4A58293...`、45/45 测试；CardDesk pid20620（管理员）/EdgeGlide35348/Taskmgr28236、settings `1292E614AFEE7F36`、`RunAsAdministrator=True`；截图确认设置窗口可见的 4 个“显示”复选框均为橙色填充+白色对勾（管理员 UIPI 阻止普通自动化滚动/点击，下方同一样式复选框未逐一视觉验证；当前无 RadioButton 实例）。同时用户已实际点击“立即以管理员身份重启”并同意 UAC，R45 全链路验证通过。
- `[已完成调研]` **R47 消息接入可行性实测**：微信 4.2.1.11 主窗口 `Qt51514QWindowIcon` 的 UIA 子元素为 0、标题 `Weixin` 无未读数；企业微信 5.0.2.6008 测试启动为 `WeChatLogin` 登录窗口、UIA 仅 1 个空 Pane（未登录无法测消息列表，测试后已关闭）；钉钉未安装。`UserNotificationListener` 在非打包桌面进程可用（`GetAccessStatus()=Allowed`，读取 4 条活动 Toast 来源，测试时无微信/企微通知）。结论：可做消息栏与工作台角标，推荐 Toast 通知监听为主 + 标题回退，角标语义为“通知计数”而非真实未读会话数；需通知访问权限；微信/企微当前默认 UIA/标题不可靠，不建议读本地数据库；钉钉待安装后验证。详见 [可行性报告](../tests/message-integration-feasibility.md)。
- `[已完成并实机验证（本地 Toast）]` **R48 Windows Toast 消息接入**：新增 `NotificationMonitorService`（PowerShell 5.1 helper 每 2s 调 `UserNotificationListener` 读取活动 Toast，输出 JSON），`MonitorNotifications` 新通知写入消息栏、按活动通知数更新工作台角标，`RecentAppItem.NotificationCount` + `DeskView` 橙色角标，新增 `clearmessages`。构建/部署 hash `41F90605...`、45/45 测试；helper pid10136、`Allowed active=4`；本机微信 AUMID 测试 Toast 活动数 4→5、日志 `Notification: new kind=WeChat source=微信`、`RecentApps ...微信...:notify1`；底部截图确认橙色角标 `1` 与消息栏中文 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`；删除后回 4、角标消失、`clearmessages` 恢复“暂无消息”。最终 CardDesk pid2580/EdgeGlide11592/Taskmgr28236/helper10136、settings `1292E614AFEE7F36`。限制：计数是活动 Toast 通知数而非真实未读会话数；仅本地 Toast 验证微信映射，未收到真实微信/企微/钉钉消息；需通知访问权限。
- `[已完成并实机验证（本地 Toast）]` **R49 工作台角标改为纯红点**：不做 OCR，不显示数字；`DeskView` 图标右上角改为纯红点（`#FFEF4444`、5 DIP、深色描边），`NotificationCount > 0` 判定，消息提示栏不变。部署 hash `E0F066E3...`、0 警告 0 错误、45/45 测试；本地微信 AUMID Toast 后日志 `Notification: new kind=WeChat source=微信`、`RecentApps ...微信...:notify1`，底部截图确认红点无数字 + 消息栏中文提示；移除 Toast 后活动通知回 3、红点消失，`clearmessages` 后“暂无消息”。最终 CardDesk pid34868（管理员）/EdgeGlide17720/Taskmgr28236/helper5828，settings `1292E614AFEE7F36`。
- `[部分完成]` P0-1：最近删除入口有明确 `IsClosing`、退出确认、8 秒宽限、托盘隐藏进程强制收尾和成功后的卡片绑定清理；普通 `closeapp/closecard/RemoveCardAt` 和持久 `AppInstance` 服务尚未统一，整卡部分失败事务、可见保存框的强杀策略、完整持久恢复日志仍未实现。
- `[部分完成]` P0-2：普通经典/自绘窗口顶部栏统一已完成（R23），UWP `ApplicationFrameWindow` 也已完成（R24，实机 Calculator）；仅 Windows Terminal `CASCADIA_HOSTING_WINDOW_CLASS` 仍为显式原生例外，需后续宿主内嵌或明确不支持策略。`[部分完成]` P0-4：本轮继续对齐源码/安装 DLL/dist 与实机测试哈希，并在测试后恢复用户原设置；P0-3 隐藏/恢复像素级验收仍未完成。总体 DoD 仍未满足，不应因为 R24 可用而宣称整个项目闭环。
