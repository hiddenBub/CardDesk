# 01 系统架构与状态归属

## 1. 组件和边界

CardDesk 是一个运行在当前用户桌面会话里的 WPF 壳，与外部应用是**不同进程、不同线程、不同权限边界**；它不是操作系统窗口管理器，不能理所当然地拦截所有系统消息。

| 组件 | 入口 | 职责 |
|---|---|---|
| WPF 外壳 | `DeskWindow`、`DeskView`、`Program` | 全屏背景、自绘卡片/底栏、鼠标与输入命中、热键 |
| 控制器 | `DeskController` | 保存配置、调度应用、枚举/匹配窗口、管理句柄集合、定时守护、布局、退出 |
| 窗口适配层 | `WindowManager`、`Native` | 枚举候选、改写样式、补偿客户区、定位、区域裁剪、最小化/隐藏/停放、恢复 |
| 身份解析 | `ApplicationWindowResolver`、`WindowIdentityReader`、`ShortcutExecutableResolver`、`AppCatalog` | 依据 AUMID、完整 exe 路径、进程名、别名、标题做候选评分；读取 UWP/窗口身份 |
| 配置 | `SettingsStore`、`DeskSettings`、`CardConfig` | JSON 持久化 `Cards[].BoundApps`、`AppKey`、布局、分页、托盘等 |
| UI 子窗口 | `AppPickerWindow`、`AppCatalogWindow`、`SettingsWindow`、`TrayFlyoutWindow` 等 | 选应用、目录、设置、托盘、提示；由主控制器创建/关闭 |
| 手势辅助 | 安装目录 `EdgeGlide.exe` / `edge-glide/` 源码 | 独立进程：触摸板边缘原始输入、亮度 WMI、Core Audio、HUD |

`terminal-host/` 是未完成且未上传的本地试验，不属于本审计基线，不引用为现有能力。

## 2. 持久状态（跨重启）

定义见 `Models.cs`；保存见 `SettingsStore.Save`，读取后调用 `Normalize`。

- `DeskSettings.Cards`：每项 `CardConfig { Id, AppKey, Span, BoundApps }`。
  - 每卡 `BoundApps`：最多 3 个固定归属应用；越界/重复在 `Normalize` 清理；旧版只有 `AppKey` 时迁移成单元素 `BoundApps`。
  - `AppKey`：当前顶部成员；必须是 `BoundApps` 的成员，否则 `Normalize` 改取列表最后一项或空。
- `CurrentMode`：`custom` 或预设（default/programming 等）。`MarkCustom()` 在用户改卡后把模式标为自定义。
- `Layout`（three/two/one）、`ThreeSpans`、`TwoSpans`、`CurrentPage`、壁纸、TopItems、pinned tray、循环模式。
- **注意**：`Cards[].BoundApps` 是“希望这个应用属于此卡”的配置，不保存进程句柄、PID、关闭状态、启动来源或崩溃恢复快照。因此重启后关掉的绑定仍存在是正常数据语义，但运行时需要能区分“已绑定未运行”。

## 3. 运行时状态（仅进程内）

| 状态 | 位置/类型 | 内容 | 生命周期风险 |
|---|---|---|---|
| 活动托管窗口 | `_managed : List<ManagedWindow>` | 当前每卡顶部应用对应的 HWND、PID、标题、`SlotIndex`、Original*、裁剪与缩放标记 | Close/Remove 提前 `Remove/Forget` 会失去恢复依据；应用自退时只移除本列表 |
| 原始窗口快照 | `WindowManager._originalStates : Dictionary<HWND, OriginalWindowState>` | 原样式、扩展样式、原始 placement、是否自定义 chrome | `Forget` 即删除；没有磁盘持久化；崩溃无法恢复 |
| 后台隐藏 | `_backgroundMinimized : HashSet<HWND>` | 被切走顶部的旧活动窗口及模式切换时其他可见窗口 | 以 HWND 为键；句柄失效/进程退出要同步清理；重启后丢失；后台应用不被 `_managed` 定时刷新 |
| 视图隐藏 | `_viewHidden : HashSet<HWND>` | `ApplyViewVisibility` 暂不展示的托管窗口 | 当前源码用 `ParkOffscreen` 实现 `[未验收]`；语义是暂藏，不是关闭 |
| 选中与视图 | `_selectedCardIndex`、`_viewMode`、`_settings.CurrentPage`、`_state` | UI 选中、desktop/focus/detail、每屏、槽显示数据 | 高亮与真实前台可能不同步；`UpdateSelectedCardFromForeground` 按前台修正 |
| 启动归属追踪 | `_launchedRootProcesses`、`_launchCandidates`、`_launchSnapshots` | ApplyConfig 轮询 15 秒内记录的根进程与候选 HWND | `finally` 一律清空；不是持久进程所有权，不覆盖之后新开的窗口 |
| UI 模态 | `_appPicker`、`_settingsWindow`、`_trayFlyout`、`_messageCenterWindow` 等 | 自建窗口引用 | `Exit` 依次 Close；大线程/UI 异常走 `EmergencyRestore` |

## 4. 主要控制循环

1. `ApplyConfigurationAsync`：目标来自 `Cards[].AppKey`（只取每卡顶部），收集候选并按 `FindTargetCandidate` 匹配；找不到则 `TryLaunch`；最多轮询约 15 秒。之后 detach 旧托管、attach 新命中、隐藏其余可见第三方窗口，保存并刷新。完成时仅 `activateSelected` 为真才置前。
2. `_timer` 周期 `OnTick`：命令文件 → 周期模式/指标/托盘 → `RefreshManagedMetadata` → `AdoptPendingTargets` → `CleanupOrphanManagedWindows` → `MonitorAppMessages` → detail 兜底 → `ApplyViewVisibility`。
3. 50ms `_windowGuardTimer`：`EnforceManagedWindowState`（仅把处于 zoomed 的窗口 SW_RESTORE）、`EnsureBackdropBehindApps`、`UpdateSelectedCardFromForeground`。
4. 交互：视图事件 → 控制器方法；鼠标低层钩子 `ShouldBlockManagedMouse` 根据坐标拦截指定区域的点击/双击；键盘钩子拦截 Win 方向键、F11 等。

关键源码：`DeskController.cs` 的 ApplyConfigurationAsync、OnTick、ApplyViewVisibility、PositionManaged；`WindowManager.cs` 的 GetCandidates、Attach、Position、Restore、Detach、Close。

## 5. 三组必须分开的事实

1. **配置关系**：`BoundApps` / `AppKey` 是长期归属和顶部。
2. **系统窗口**：HWND 是否存在、PID 是否相同、是否 visible/iconic/cloaked；外部可改变。
3. **CardDesk 视图**：被选中、被聚焦、被隐藏、被裁剪、被放到第几屏。

当前代码经常用“句柄还在/不在”同时推断以上多件事，是关闭不闭环的架构根源：

- 发 `WM_CLOSE` 后窗口可能处于“已请求但未退出”“等待保存”“被托盘拦截但仍运行”。
- `RemoveCardAt` 立刻把句柄从 `_managed` 和原始状态删掉，即使进程没退，CardDesk 已失去管理/恢复能力。
- 应用自行退出后 `RefreshManagedMetadata` 只删 `_managed`，不删 `BoundApps`，也没有独立“已关闭未运行”的呈现状态。

## 6. 目标所有权模型 `[建议]`

将“期望”与“实例”分离：

- `CardBinding(Id, AppKey, BoundApps)`：用户期望，关闭单次运行不应自动删除；只有删除卡片/显式移除绑定才改。
- `AppInstance(Key, ProcessId, RootHwnd, OwnedHwnds, LaunchSource, ProcessHandle?, State)`：一次运行实例；关闭状态、退出确认、窗口集合都在此记录。
- 持久化最小恢复日志：仅记录 CardDesk 主动改过的 HWND/进程创建时间/原始样式/位置/所属卡；退出时清理，异常启动时恢复可恢复项。不要持久化密钥或用户内容。

详见 [关闭生命周期](./03-close-lifecycle.md) 与 [路线图验收](./07-roadmap-and-acceptance.md)。

## 7. 应用适配模型与接管检查（R29）

从源码结构看，当前应用托管是“通用规则优先、少量专项例外”；但这只是实现结构判断，**不代表已经对全部本机安装应用逐应用验证过通用性**。R29 只实测了少量样本（Notepad、已安装 AppId 等）；R30 已完成全量静态清单，124 个安装应用的动态启动/接管审计尚未执行，因此不能据此断言现有通用规则正确或足够。以下 1–6 条是当前实现结构和待审计假设：

1. **目录目标**：`AppCatalog.All` 只有 7 个内置静态目标（`dsh`、`edge`、`clash`、`code`、`terminal`、`notepad`、`explorer`）；启动时 `RefreshInstalledTargets` 把 Windows 开始菜单安装应用全部加入动态目标（`AddInstalledTarget` 根据 AppId、名称、快捷方式 exe 生成 process patterns 与 launch path）。目录里的一百多个应用绝大多数没有专属代码。
2. **窗口身份匹配**：`ApplicationWindowResolver.Score` 按 AUMID 精确 1000 → exe 完整路径 960 → exe 基名/进程名 930 → 静态别名 900/850 → 标题/token 700/690/610 评分，阈值 300；`ApplicationFrameHost` 无 AUMID 直接返回 0，避免把共享宿主误配给某个 UWP 应用。多数应用靠 exe/进程/标题特征自动匹配。
3. **候选过滤与接管**：`WindowManager.GetCandidates` 用通用规则过滤无标题、owned、tool window、`WS_EX_NOACTIVATE`/`WS_EX_TRANSPARENT`、cloak、自身进程、排除类/进程、过小窗口；`Attach` 为命中 HWND 记录原样式/位置并生成 `ManagedWindow`。
4. **顶部栏策略**：`IsNativeFramedWindow` 目前仅 `CASCADIA_HOSTING_WINDOW_CLASS`（Windows Terminal）返回 true；其余走 `CustomChrome=true`。`IsSelfDrawnChromeShell`/`CropTitlebar` 再按窗口类/样式区分：`Chrome_WidgetWin_*`、Qt QWindow、`mintty`、`ApplicationFrameWindow` 等裁剪顶部条（UWP 用实测 `CropTitlebarDip`）；经典 Win32/WPF/WinForms/Notepad/`CabinetWClass` 不裁剪 42 DIP，保留菜单/状态栏。详见 [02-window-takeover-and-chrome.md](./02-window-takeover-and-chrome.md)。
5. **专项例外**：Windows Terminal 原生栏例外；UWP `ApplicationFrameWindow` 实测标题行裁剪；Git Bash 启动器补 `mintty` 进程模式；VS Code 点分 shell 身份修复；`Microsoft.Windows.Computer/Explorer` 补 `explorer.exe` 身份；百度网盘启动器/欢迎窗→主窗口替换、豆包托盘隐藏强制收尾由通用替换/关闭事务覆盖，是已实测案例。当前**没有**正式的 per-app `AdaptationMode` 字段；行为由身份、类名、样式和这些专项判断共同决定。02 §5 建议未来抽象成带 `matchedRule` 的 `ChromePolicy`。
6. **接管检查**：`--command "adoptcheck:<AppId|应用名|静态key>"` 通过正常 `PlaceNewApp` 路径启动/派发应用，最多等待 20 秒，在 `carddesk.log` 写 `AdoptCheck: begin/result=...`。`result=ADOPTED` 给出 slot/page/cardKey/hwnd/class/pid/process/title/`customChrome`/`cropTitlebar`/`cropDip`/`fitClient`/`originalStyle`/`resolverScore`/`elapsedMs`；`NOT_ADOPTED` 给出候选窗口的 class/pid/process/title/aumid/score/managed/new，便于判断是身份没匹配、候选被过滤还是窗口没出现；另有 `NOT_FOUND`/`BUSY`/`PLACEMENT_REJECTED`。脚本 `tests/carddesk-adopt-check.ps1 -App <...>` 自动发送命令并等待结果（Windows PowerShell 需 `-ExecutionPolicy Bypass`）；退出码 0=ADOPTED，1=其他结果，2=超时。检查走正常落卡路径，可能把应用加入卡片/新页，检查后请按需从卡片/工作台移除。

## 8. 本机安装应用逐应用审计（R30 进行中）

- **静态清单（已完成）**：`--command adoptaudit:static` 枚举 CardDesk 当前识别的全部安装应用，不启动任何应用，写入 `%LOCALAPPDATA%\CardDesk\adopt-audit-static.tsv`（列：Name/AppId/Kind/LaunchPath/ExecutableHint/Patterns）。本机结果：**124 个应用 = 75 EXE + 35 UWP + 14 Shell**；其中 14 个 Shell 含系统管理工具（本地安全策略、打印管理、服务、事件查看器、任务计划、防火墙等），UWP 含系统设置/安全/商店/登录类应用。
- **动态逐应用审计（第一批已完成，剩余待执行）**：必须逐个通过受控探测卡/临时配置启动、等待接管、记录窗口类/样式/`customChrome`/裁剪/`resolverScore`/候选，再关闭并清理。盲跑全部 124 个应用会弹出 UAC/登录/首次运行/重启提示并可能改动系统配置，因此需要明确的运行窗口和跳过/确认清单；不能把“静态清单 124 个”当作“已测试 124 个”。
- **通用化原则**：动态结果按窗口类/样式/身份匹配结果分组；高频且行为一致的类别提升为正式通用 profile（计划以 `ChromePolicy` + `matchedRule` 取代分散判断）；只有无法归入通用 profile 的窗口/启动器/宿主才保留应用级例外。
- **当前结论**：此前“通用规则已验证”的说法撤回；目前只有少量样本实测，全量通用性尚未证实。

### R31 第一批 20 应用实测（2026-12-27）

- **结果**：17 ADOPTED / 3 NOT_ADOPTED（截图工具、步骤记录器、任务管理器）；完整表格、窗口类/头部参数/耗时和清理说明见 [tests/adopt-audit-batch1.md](../tests/adopt-audit-batch1.md)。
- **重复验证的通用路径**：经典 Win32/对话框/自绘窗口（Notepad、MSPaintApp、WordPadClass、#32770、Everything、PotPlayer64、TkTopLevel 等）均接管，`customChrome=True`、`cropTitlebar=False`；UWP `ApplicationFrameWindow` 5/5（Calculator、3D Viewer、Paint 3D、Clock、Sticky Notes）AUMID score=1000、`customChrome=True`、`cropTitlebar=True`、`fitClient=True`；Photos 使用 `WinUIDesktopWin32WindowClass`（`customChrome=True`、`cropTitlebar=False`、score=900），仅 1 个 WinUI 样本；Windows PowerShell 使用 `ConsoleWindowClass`（`customChrome=True`、`cropTitlebar=True`），控制台路径仍属实验性。
- **未接管与缺口**：截图工具/步骤记录器候选为空（小工具栏窗口被通用过滤）；任务管理器 shell AutoGenerated 目标 score=0；360zip 关闭后残留隐藏 helper 进程；任务管理器进程因提权无法由当前进程结束；Git Bash 因已有用户会话跳过；PowerShell ISE 未执行（包装脚本在 Windows PowerShell 后异常退出）。`adoptcheck` 已修复切换期间把旧窗口误判为新应用的问题。
- **卡片规则**：固定归属（已绑定 Edge 命中 `already-bound-home=1` 并派发 C2）、每卡 3 应用容量、第 4 个触发新页、单/多应用卡关闭均通过；测试后已恢复 3 卡基线。
- **阶段性结论**：第一批证明经典 Win32 与 UWP ApplicationFrameWindow 路径具有可重复性，但仍不能宣称全面通用；下一批继续覆盖剩余应用，并为 shell AutoGenerated、小工具窗口、WinUI 窗口类收集更多样本后再抽象为正式 profile。
