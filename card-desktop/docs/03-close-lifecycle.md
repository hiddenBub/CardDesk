# 03 关闭、退出与生命周期：核心缺口

> **结论：关闭链路是当前最大的未闭环部分。** 现有实现能对简单、配合退出的应用“发出关闭请求”，但没有把关闭当成一个可暂停、可失败、可回滚、可验证结果的生命周期事务。

## 1. 先消除“关闭”的歧义

CardDesk 至少涉及五种不同语义，当前 UI 与代码没有统一命名：

| 语义 | 应当影响 | **不应**影响 |
|---|---|---|
| A. 切走顶部 / 后台隐藏 | 可见性、`_managed`/`_backgroundMinimized` | 进程、绑定、卡片 |
| B. 关闭单个应用实例 | 结束一个运行实例（优雅退出/确认保存）；可保留绑定为“未运行” | 其他无关绑定、整张卡（除非用户选移除） |
| C. 关闭整张卡片 | 关闭该卡拥有的全部实例；确认后移除该卡并整理布局 | 用户其他卡、非本卡拥有的其他窗口 |
| D. 仅移除卡片绑定（应用继续运行/保持独立） | 配置归属；按策略恢复窗口为普通桌面窗口 | 不应偷偷结束用户工作 |
| E. 退出 CardDesk 壳 | 还原它修改的原生样式/位置/可见性、任务栏、EdgeGlide；自行退出 | 默认不关闭用户应用、不清空其绑定 |

R26 起，卡片头部按钮（界面文本/提示改为“关闭”）不再直接执行旧的整卡 `RemoveCardAt`：卡片只有 **1 个绑定应用**时，关闭该应用全部实例并移除绑定，空出的卡片收起；卡片有 **超过 1 个绑定应用**时，只关闭当前顶部显示的应用，移除它的绑定，卡片保留并切换到剩余绑定应用。成功关闭后工作台（原“最近应用”）图标同步移除。`--command closeapp` / `--command closecard` 仍保留旧自动化语义；R20 新增的最近删除入口与 R26 卡片头部按钮共用同一关闭事务，详见 04 与本节第 8 节。

## 2. 当前所有关闭/退出入口事实表

基线 `cff1c6c`；方法名后数字为审计时源文件行号，可由符号搜索复核。

| 入口 | 调用链 | 实际行为 | 状态 |
|---|---|---|---|
| 卡片头部“关闭”按钮（R26，原“关闭卡片”） | `DeskView` 命中 `close:N` → `WindowControlRequested(N, Close)` → `OnWindowControl` → `RemoveRecentAppCloseAllAsync(card.AppKey)` | 单应用卡：关闭该应用全部实例→移除绑定→空卡收起；多应用卡：只关闭当前顶部应用→移除该绑定→切到剩余绑定应用；托盘隐藏会在宽限后强制收尾 | `[实现]` `[已实机验证]`；R26 起不是旧 `RemoveCardAt` |
| 原生标题栏关闭、任务栏关闭、应用自身菜单/快捷键 | 应用自己处理；可能退出、最小化托盘、弹出 owned 保存/确认窗、拒绝关闭 | CardDesk 不拦截 `WM_CLOSE`，不收到 Intent；只会在之后看到 HWND 消失 | `[实现]` 被动发现；`[缺陷]` 无结果语义 |
| `--command closeapp` | `CloseSelectedApp`（2004）→ `_windows.Close`（WindowManager 615：`PostMessage(WM_CLOSE)`） | 只向当前选中卡 `_managed` 活动窗口发请求；不 close 卡片、不 unbind；没有等待、反馈或重试 | `[实现]`；只是诊断/自动化入口，不是完整产品关闭 |
| `--command closecard`（旧自动化） | `RemoveSelectedCard` → `RemoveCardAt` | 仍保留旧整卡逻辑（立即关活动+后台并左移卡）；**不再等同于 R26 卡片头部关闭按钮** | `[实现]` legacy |
| `--command switchapp:`（旧兼容/测试钩） | `SetSingleApp`，旧 `_managed` 后续 ApplyConfig detach | 替换该卡的期望绑定；旧窗口可能进 `_backgroundMinimized`，**不是关闭**；可能留后台旧实例 | `[实现]`；仅测试/兼容语义，文档不可当 UI 推荐路径 |
| 切换顶部 / 切换卡片添加应用 / 换模式 | `ApplyConfigurationAsync` 不用的旧 `_managed` → `Detach(minimize:true)` | `Restore` 原状态 → `SW_MINIMIZE` → `SW_HIDE` → 入 `_backgroundMinimized`；进程保留 | `[实现]`；不是关闭 |
| 卡片头部最小化按钮 | `OnWindowControl(...Minimize)` → `MinimizeWindow` | 对 `_managed` 仅发最小化+隐藏；不改绑定；不是关闭 | `[实现]` |
| 旧 `RemoveCardAt`（`--command closecard`） | `RemoveCardAt` → `CloseOtherBoundApps` | 活动窗口 `_windows.Close` 后立即脱离管理；非活动绑定从 `_backgroundMinimized` 枚举匹配并 PostMessage，再移出集合/Forget | legacy `[缺陷]` 无确认、非完整所有权集合；R26 头部按钮不再调用 |
| `Exit` / `--exit` / 主窗关闭 | `DeskWindow.OnClosing` 取消系统关闭并 `RequestExit` → `Exit` → `RestoreEverything` | 还原受管窗口样式/位置；恢复后台最小化；关自己的 UI；停止 EdgeGlide；写设置；退壳 | `[实现]` `[历史验证]`；不结束用户应用；异常/强杀无保证 |
| 未处理异常 | `AppDomainUnhandledException` / `DispatcherUnhandledException` / `EmergencyRestore` | 尝试 `RestoreEverything` | `[实现]` 最佳努力；进程已被强杀时无效 |
| CardDesk 被任务管理器结束、断电、崩溃 | 无持久化恢复日志 | 已改样式的窗口可能留下一段时间/需重开；隐藏的后台可能找不到；任务栏可能仍隐藏 | `[缺陷]` 无崩溃恢复闭环 |

辅助事实：`WindowManager.Close` 只判断 `IsWindow(handle)` 后 `PostMessage(WM_CLOSE,0,0)`，**没有返回值，不检查 PostMessage 成败、不检查进程是否退出、不设置截止时间**。`CloseOtherBoundApps` 同样直接 `Native.PostMessage` 且立刻 `_windows.Forget`。

## 3. 逐条关闭路径审计

### 3.1 `RemoveCardAt`（旧自动化路径）：先把记录擦掉，再请求退出

R26 起卡片头部“关闭”按钮不再调用本方法，而是走 `RemoveRecentAppCloseAllAsync(card.AppKey)`（8 秒宽限 + 托盘隐藏强制收尾 + 成功后移除绑定/空卡收起）；本方法仍由 `--command closecard` / `RemoveSelectedCard` 使用，以下问题保留为该旧路径的缺口。

顺序（当前源码）：

1. `managed = _managed.FirstOrDefault(SlotIndex == index)`；
2. `_windows.Close(managed)` 发异步 `WM_CLOSE`；
3. **立即** `_managed.Remove(managed)`、`_viewHidden.Remove`、`_backgroundMinimized.Remove`、`_windows.Forget(managed.Handle)`，丢失 OriginalStyle/Placement；
4. `CloseOtherBoundApps` 对除 `AppKey` 外每个 `BoundApps` 键，从**此刻** `GetCandidates(includeMinimized:true)` 且仅 `_backgroundMinimized.Contains(hwnd)` 的窗口里 `ApplicationWindowResolver.IsMatch`；命中就 `PostMessage WM_CLOSE`、移集合、Forget；
5. 当前屏 `Cards` 左移，尾部新空卡；迁移 `_managed.SlotIndex`；选新选中卡；`MarkCustom/Save/UpdateVisibleLayout/BuildSlots/Reposition`；状态栏“已关闭卡片：X 等 N 个应用”。

固有缺陷：

- **C1 未确认就宣布成功**：`PostMessage` 成功只代表消息投递，不代表窗口退出；保存对话框、取消、错误弹窗、托盘驻留、应用拒绝关闭、子进程仍运行都未处理。底部“已关闭”是乐观状态。
- **C2 无回滚**：样式/位置缓存、`_backgroundMinimized`、`_managed` 已丢；用户取消保存后即使窗口还活着，CardDesk 也无法恢复原样式/位置或重新管理。
- **C3 所有权枚举不完整**：只关 `_managed` 活动窗口 + `_backgroundMinimized` 中匹配的窗口；不覆盖 `_viewHidden`、旧版本遗留的无跟踪隐藏窗口、应用实例的多个顶层窗口/owned 保存窗、托盘 helper、子进程。非活动绑定若根本不在 `_backgroundMinimized`，会从配置消失但进程继续。
- **C4 绑定与卡片立即删除**：即使某应用没关掉，`BoundApps` 已删除；退出失败无法从 UI 找回，只能查残留进程/窗口。
- **C5 无事务/并发保护**：只检查 `_modeSwitching`、`_exiting`，没有 per-card closing token；`OnTick` 的 `RefreshManagedMetadata/AdoptPendingTargets/ApplyViewVisibility`、50ms guard 与 `ApplyConfigurationAsync` 可能同时运行；异步退出完成后没有回调确认布局是否需再次重算。
- **C6 无“全部关闭/部分失败”呈现**：无法显示 1/3 关闭、2/3 等；无法让用户选择取消其余或强制结束。
- **C7 原生自定义边界**：只有 `CustomChrome` 正常态的 CardDesk 叉号可触发；`NativeChrome` 有窗口时 CardDesk 不画头，因此“关闭整卡”只能通过原生窗口自己的关闭行为或命令，交互不一致。

### 3.2 `CloseSelectedApp`：只发请求，不维护关闭状态

- 找当前选中卡的 `_managed`；没有活动窗口就直接返回，不尝试处理该卡其他绑定。
- `_windows.Close(managed)` 后调用 `RefreshManagedMetadata`。由于消息异步，此刻 `IsWindow` 往往仍为真，所以记录仍保留；等之后某个 Tick 发现句柄消失，`RefreshManagedMetadata` 才把该条从 `_managed`/集合移除。
- 在这段时间没有 `Closing` 状态、没有“正在关闭/等待响应/关闭失败”固定 UI；状态栏只是短暂“正在关闭应用…”。
- 应用真正退出后：`Cards[i].AppKey` 与 `BoundApps` **不变**，这是持久期望归属，不等同于还开着。`BuildSlots` 看到无 managed 会进入“等待应用/点击重试”分支。R20 起 `RefreshRecentApps` 不再因绑定而保留最近项：全部实例退出后该应用从最近 dock 自动消失；重新点击卡片空位“等待应用”可重新启动。旧的 `--command closeapp` 本身仍只处理活动窗口，并未升级为“全部实例关闭”；删除全部实例请用最近应用删除入口。
- `[建议]` 若保留绑定，应把运行实例标为 `NotRunning/ClosedByUser` 并提供明确“重新打开”；若关闭即解绑，则必须显式删除 `BoundApps/AppKey`，二者目前都没有定义清楚。

### 3.3 应用自行退出/崩溃：只有句柄探测，没有关闭协议

- `RefreshManagedMetadata` 只遍历 `_managed`，条件 `!_windows.IsAlive(managed)`（`!IsWindow || PID != original PID`）时移出 `_managed`、`_viewHidden`、`_backgroundMinimized`、`_windows.Forget`；不修改 `Cards`，不发用户通知，不清理 `_originalStates` 之外已 detached 的后台。
- `CleanupOrphanManagedWindows` 仅处理“`SlotIndex` 无效或对应 `AppKey` 为空”的托管窗口，以及同槽重复窗口（隐藏多余）；**不会处理正常卡片但应用自行关闭的条目**。
- 后台应用（`_backgroundMinimized`）不在 `_managed`，只有真正被恢复/重新纳入时才会再探活；若后台应用静默退出，集合中的失效 HWND 会在后续枚举/恢复时逐步淘汰，但没有结果确认，也不保证所有入口都会清理。
- owned 的保存确认框属于应用自己的另一窗口，不在托管集合；用户取消后主窗仍存活，CardDesk 不会“回滚”任何 UI 状态。

### 3.4 退出 CardDesk（不是关闭应用）

`Exit` 先置 `_exiting=true`、停定时器、关闭 CardDesk 自己的设置/选择器/托盘/弹窗，再 `RestoreEverything`：

- 停 guard/hooks、停 EdgeGlide、关圆角遮罩、清 detail chrome；
- 对 `_managed` 每个窗口 `_windows.Restore`（清 crop region、对 CustomChrome 恢复原样式/原扩展样式/framechanged、恢复深色标题栏偏好、SetWindowPlacement 原始位置；原先最大化则恢复后重新最大化），若先前隐藏则恢复后 `SW_SHOW`；
- 清空 `_managed`/`_viewHidden`；对 `_backgroundMinimized` 仍有效且 iconic/不可见的 handle `SW_RESTORE`；清集合；恢复任务栏；保存设置；tray 释放；通知关窗。
- **不** `WM_CLOSE` 用户应用，不清空 `BoundApps`，符合“壳退出、应用保留”的方向；但 detached 后台恢复没有逐窗口的原始 z-order/owner 恢复和失败结果；若进程已退出/被用户关闭，该句柄跳过。
- 强杀/崩溃不走完整 `Exit`；最多 unhandled exception 的 best-effort `EmergencyRestore`。没有持久化原始窗口快照，重启无法知道前次改过哪些窗口。
- `Dispose` 在未退出时也会停定时器并 `RestoreEverything`；`DeskWindow.OnClosed` 会释放热键并调用 `Dispose`。注意 `Exit` 是同步长流程，没有等待所有外部应用退出（因为不关闭它们）。

## 4. 其他关闭相关缺口

| 编号 | 缺口 | 影响 |
|---|---|---|
| C8 | “关闭应用”没有稳定的产品入口/确认策略 | 用户无法预测点哪个叉是退应用还是删整卡 |
| C9 | 没有关闭原因/请求来源/结果日志状态机 | 无法区分用户关闭、应用崩溃、托盘隐藏、CardDesk 清理；排障只能看零散 PostMessage/Attach 日志 |
| C10 | 只跟踪 root pid 15秒，`_launchedRootProcesses` 之后清空 | 无法证明某个运行实例由 CardDesk 启动，强制退出多进程树/共享单实例会有风险 |
| C11 | `Forget` 只是从 `_originalStates` 删除，不会恢复 | 过早 Forget 等于放弃还原用户原始窗口；关闭失败后无法回滚 |
| C12 | 绑定 × 打开状态分离缺失（R20 对最近应用已部分解决） | R20 最近 dock 改为运行实例驱动，绑定不再强留最近项；但尚未引入磁盘/会话级 RuntimeInstance，通用 closeapp/closecard 仍未走关闭事务 |
| C13 | 没有全局“退出前收尾”清单/取消保护 | 用户可能在关闭保存对话框时退出 CardDesk，恢复与关闭并发 |
| C14 | 没有安全强制结束边界 | 仅 PostMessage 无法处理无响应/拒绝关闭；若改 `TerminateProcess` 又可能丢失未保存数据或误杀共享实例其他窗口 |

## 5. 目标关闭状态机 `[建议]`

核心对象：每个 `(CardId, AppKey)` 的持久绑定独立于每次 `AppInstance`。

```text
BoundIdle ──用户打开──> Starting ──窗口匹配──> Visible(Managed)
   ^                       │失败                 │
   │                       v                    ├─切走顶部/聚焦隐藏──> Parked(Hidden)
   │                    LaunchFailed            │                         │
   │                                              <────选择/恢复──────────┘
   │                                                    │
   └────确认退出并保留绑定（可选）── Closed <──Exited── ClosingRequested
                                │                         │
                                │                    仍未退出/取消/超时
                                │                         v
                                │                  ClosePending / CloseFailed
                                │                    └─用户等待/重试/强制结束(明确授权)
                                └─关闭整卡确认：解除绑定并移除卡
```

### 目标关闭事务步骤

1. **确定意图**：`CloseInstance` / `CloseCard` / `RemoveCardKeepRunning` / `ExitShell` 四个命令分开；快捷键或原生 X 映射到 `CloseInstance`。
2. **进入 Closing 状态并阻止重复命令/切换调度干扰**：记录 operationId、目标 HWND/PID/进程启动时间、原绑定；UI 展示“正在关闭…”；可取消时保留原始快照直到终态。
3. **枚举实例窗口**：主窗 + 由同 PID 拥有的可见 top-level；保存/确认对话框走应用原生流程，不强制假装已退。多进程应用按身份/启动关系而非猜标题。
4. **优雅请求**：向主窗发 `WM_CLOSE`（或按适配器发应用自己的退出协议）；检查 `PostMessage` 返回值；等待窗口销毁/进程退出句柄，设置可配置超时；期间允许应用绘制保存确认框。
5. **判定结果**：
   - 进程退出/相关会话关闭 → `Exited`，再清理 handle、原始样式缓存（已无对象时安全丢弃）、布局/绑定（按意图）。
   - 应用只隐藏到托盘/仍运行 → `StillRunning`，不能宣告关闭；给“显示窗口/重试/强制结束/取消”选择。
   - 超时/无响应 → `CloseFailed/Pending`，保留所有快照与绑定；可重试或用户明确确认后强制。
6. **原子提交**：只有关闭整卡全部目标到终态后才 `Cards.Remove/shift` 和保存；如果部分失败：保留卡与失败项，已退出项标未运行，不要半删配置；全部成功后再释放 UI 状态和位置。`ExitShell` 不走强制关闭。
7. **释放与可观测性**：所有终态都清 `_managed/_viewHidden/_backgroundMinimized/_launchCandidates` 中该实例；写结构化 `CloseStarted → CloseRequested → ExitConfirmed/CloseFailed` 日志；重试和用户取消可测试。
8. **安全强制**：只对明确由本次 CardDesk 启动且有独立进程边界的实例，经用户同意才可终止；共享单实例（浏览器/聊天工具）不可用杀共享进程代替关闭窗口。考虑 Job Object 跟踪仅自己启动的子进程，退出前按进程树处理；不要仅靠 EXE 名。

### 对应用退出结果的持久化边界

- **绑定保留**：进程关掉后 `BoundApps` 仍是用户配置；新增持久化 `RuntimeState` 不必写每个成功退出，可由重启探活得到 `NotRunning`。UI 显示“未运行/点击打开”，Recent 不再把未运行绑定当“已打开”。
- **关闭整卡**：是显式删除绑定/卡片的操作，必须等终态确认后提交；若强制关闭失败/取消，布局不动。
- **崩溃恢复**：最小 journal 只记录 CardDesk 接管的原样式/placement/卡归属，按 PID 创建时间校验防 PID 重用；正常退出删除。启动检测到遗留 journal 时提供“还原上次接管窗口”的恢复流程，无法恢复的明确报告。

## 6. 关闭验收最低矩阵（摘要）

完整表见 [07-roadmap-and-acceptance.md](./07-roadmap-and-acceptance.md)。最低必须覆盖：

- 无修改简单应用、弹出保存确认并“取消”、弹出确认并“不保存退出”、只最小化到托盘、拒绝 `WM_CLOSE`、无响应；
- 多应用卡：顶部/后台/非活动绑定/应用自己退出后再次关闭整卡；
- 多窗口/多进程/共享单实例（浏览器、聊天工具）；
- 关闭期间用户再次点击叉号、切卡、切模式、退出 CardDesk；
- 强杀 CardDesk 后重启恢复；安装二进制与源码一致。

## 7. 结论

当前关闭代码是 **“发消息 + 尽力清内存”**，不是完整生命周期。要达到可交付闭环，优先级应为：先定义语义与状态 → 再加确认/超时/失败保护 → 最后才做强制结束和崩溃恢复。不要先引入 `TerminateProcess` 掩盖握手缺失。

## 8. R20 增量：最近应用删除（已实现并部署验证）

该专项不等待全项目状态机完成，先解决用户可感知的“删除最近应用 = 关闭它全部实例；全部退出就自动摘除”：

- **入口（R21/R22）**：平时完全不显示叉号。任意最近应用图标按住 2 秒进入最近应用编辑态；此时除应用目录外的所有最近应用按钮都绕自身中心晃动，才显示各自右上角小 `×`。R22 起每个按钮在进入编辑态时获得独立随机初始相位/角度（`sin(phase + offset) × 4°`，`offset ∈ [0,2π)`），不再整组同向同步摆动。点击 `×` 进入自绘确认窗，显示实例数量与关闭/保留规则；也提供 `removeconfirm:<key>`、`recentdeleteyes` / `recentdeletecancel` 自动化路径；本地 CLI `--command removerecent:<key>` 是绕过确认的直接执行测试入口。R21/R22 细节见 04。
- **实例枚举**：`GetAppInstanceHandles` 以 `ApplicationWindowResolver` 身份匹配实时枚举的全部真实顶层实例（含未跟踪的隐藏窗口），并要求隐藏窗口具备正常窗口尺寸，排除 WinForms/GDI/IME 0×0 或 1×1 消息辅助窗；同时并入在管 `_managed` 句柄防漏。比仅在 `_bottom...`/`_backgroundMinimized` 中找更全面，覆盖同 exe 多进程、同进程多主窗、被切走/藏到托盘的真实窗口。
- **事务（R25）**：确认后对全部实例仅发送一次 `WM_CLOSE`，每 180ms 重新枚举等待，最长 8 秒；期间条目置 `IsClosing`、图标变淡并有活动圈，其他会修改卡片/切模式/添加应用的操作被挡住。确认进程/所有目标窗口退出后，才 Forget 已销毁原始快照、清除历史项、刷新 dock/slots/布局并写 `RecentDelete: completed`。**成功删除会同时移除所有卡片中的该应用绑定**（`RemoveDeletedAppFromCards`）：卡片没有其他绑定应用时清空 `AppKey`，空卡由可见卡计算隐藏/收起；卡片还有其他绑定应用时选剩余应用为顶部并刷新。日志 `cardBindingsUpdated=True activeSwitchNeeded=False`（空卡收起）或 `True`（需要切换剩余顶部应用）。
- **托盘隐藏应用的强制收尾（R25）**：像豆包这类 Electron 聊天应用收到 `WM_CLOSE` 会隐藏主窗到托盘但进程继续运行。8 秒宽限期后，如果剩余目标窗口**全部隐藏或最小化**（没有可见的保存/确认/错误提示），CardDesk 强制结束目标应用的进程树：包含剩余窗口所属 PID 以及目标可执行路径对应的启动器进程（如 `BaiduNetdisk.exe` → `BaiduNetdiskUnite.exe`），避免启动器再拉起主进程。日志 `RecentDelete: grace timeout; app only hid/minimized, force-closing key=...`、`RecentDelete: force-kill pid=... name=... tree=true`。此强制路径仅用于最近应用删除，不用于普通关闭/退出 CardDesk。
- **失败/取消与保护**：点取消无任何关闭请求。若应用弹出保存确认/保持窗口可见地拒绝退出，CardDesk 不强制结束，仍按超时失败 `RecentDelete: failed reason=timeout-remaining=N` 保留目标进程、最近项和卡片绑定，显示失败提示；`explorer`、`ApplicationFrameHost` 等共享系统进程永不进入强制结束集合。可再次删除或由用户处理应用弹窗后重试。
- **普通关闭同步**：普通应用退出/被外部结束后，最近 dock 不再因 `BoundApps` 或 dsh/edge 固定键而保留；它只显示实际运行实例，已显示应用若只是藏到托盘仍有真实隐藏实例也保留；全部实例消失后下一次刷新（最多约1个 Tick）自动移除。`_backgroundMinimized` 的死亡句柄由 `RefreshManagedMetadata` 清理。
- **尚未覆盖**：最近应用删除是专项闭环，不表示通用 `closeapp`、`closecard`、自绘 `×` 或 `RemoveCardAt` 的乐观删卡已修复；最近删除的强制结束只覆盖隐藏/最小化到托盘的剩余进程，不处理可见的未保存确认框，也不提供完整持久化崩溃恢复；R25 测试记录见 [tests/test-results.md](../tests/test-results.md)。
