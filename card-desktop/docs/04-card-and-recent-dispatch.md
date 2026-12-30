# 04 卡片容量、固定归属与最近应用调度

> 这一子系统是当前项目中**相对最闭环**的部分。它的目标边界是“把已在运行的窗口放进哪张卡、哪次显示”，不负责决定进程何时结束。

## 1. 数据模型

`Models.cs` 的 `CardConfig`：

- `Id`：卡片稳定标识；删除中间卡时对象左移，尾槽新 GUID。
- `BoundApps : List<string>`：最多 3 个固定归属应用，键统一小写；去重全局 `Normalize`；拒绝第 4 个绑定。
- `AppKey`：当前顶部显示/调度目标，不改变归属，不改变数组顺序；同卡最近应用只改它。
- `Span`：网格跨列；与 `ThreeSpans/TwoSpans` 共同决定分屏。

`DeskSettings.Normalize`：

- `Cards` 为空按当前模式补齐；少于 3 或多屏非 3 倍数会补空槽；最多截 12 槽（4 屏）。
- 旧配置只有 `AppKey` 时迁移 `BoundApps=[AppKey]`；绑定重复/越界/`AppKey` 不属于绑定则修复。保留活动顶部。
- 至少 3 槽，仍保持每屏 3 个槽位。实际可见卡由 `ComputeVisibleIndices` 按非空顶部应用、当前布局和选中卡过滤，不足 3 张时按一/两列自适应铺满。

持久化边界：普通关闭/应用自行退出不会自动改 `BoundApps`（保留为期望配置，显示未运行占位）；R20/R25/R26 的显式工作台删除、卡片头部关闭在确认实例退出后会移除绑定并收起空卡。当前没有独立的 `RuntimeState`。

## 2. 新应用放置：规则与唯一决策器

所有新应用放置统一由纯函数 `CardPlacementPlanner.Plan(cards, currentPage, highlightedSlot, buttonSlot?)` 决定，不访问 UI/窗口：

1. **规则 1：当前页占用卡 < 3**（一个卡有 `BoundApps.Count>0` 即占用）→ 找该页最早空槽成为新卡；即使高亮卡还有容量，也不塞进去。
2. **规则 2：当前页 3 张均占用，高亮卡未满 3**：
   - 最近应用 → 高亮卡；
   - 高亮卡自己的添加/切换 → 高亮卡；
   - 非高亮卡添加 → 该按钮所在卡若有容量；已满 → 回退高亮卡。
3. **规则 3：3 张占用且高亮卡已满（=3）**：
   - 添加按钮所在非高亮卡有容量 → 仍进按钮卡；
   - 否则（最近应用、或高亮卡按钮、或按钮卡也满）按卡 1→卡 2→卡 3 找第一张 `BoundCount<3` 的卡；
4. **规则 4：当前页三卡全满 3×3=9** → 从当前屏向后的已有屏找第一张可接收的屏并切过去；若后面无可用屏且总屏数 <4 则以 `NeedsNewPage=true` 追加新屏并放在该屏第一卡；4 屏全满返回 null，提示“所有屏幕的卡片已满（每卡最多 3 个应用）”。

边界语义：

- “满3”是容量上限，`BoundCount()` 只数绑定，不要求在运行。
- 空槽以无绑定计数；关闭应用保留绑定卡不等于空槽。
- 当前实现 `CurrentPage` 切到新屏后才 `PlaceApp`；`highlightedSlot` 只在当前屏 3 个占用卡内有效；后续屏规则按空槽/可用卡遍历。
- 规则 1 的“少卡”以当前页占用槽数判断，不以物理数组长度（总是≥3）判断。

## 3. 放置与调度流程

### 3.1 入口统一

| 用户入口 | 控制器 | 传给规划器/处理 |
|---|---|---|
| 最近应用 dock 已绑定应用 | `OpenRecentApp` → `ActivateBoundApp` | 固定归属优先；不修改 `BoundApps` |
| 最近应用 dock 未绑定但实际在运行的应用 | `OpenRecentApp` → `PlaceNewApp(fromButton:false)` | 最近应用上下文，高亮卡；无 `buttonSlot` |
| 卡片头部 `+` 添加 | `OnCardAddRequested(index)` → 选图窗，保存 `_pickerSourceSlot/index`、`_pickerHighlightedSlot` 为打开时高亮 | `fromButton:true`, source=按钮卡, highlighted=打开前高亮；**不再先把按钮卡设为高亮** |
| 卡片头部切换/当前 `switch-picker` | `OnCardSwitchApp(index)` 设定选中该卡 → picker → `PlaceNewApp` | 同一放置策略；已绑定其他卡的项在 picker 中禁用；同一卡其他绑定可选但仍只调度，不重复绑定 |
| `--command addcard:key` | `AddCardToWorkspace` 兼容包装 | 仍走 `PlaceNewApp`，source=当前选中卡 |
| `--command recentapp:key` | 直接 `OpenRecentApp`（不要求 key 当前出现在 dock） | 便于集成测试 |

`OnCardAddRequested` 不抢高亮是正确的边界：非高亮按钮和当前高亮是两个不同上下文。

### 3.2 `PlaceNewApp`

1. `_modeSwitching` / `_exiting` 时拒绝。
2. `CanonicalAppKey` 规范化；若已属于任一卡，绝不重复/移动，转 `ActivateBoundApp(home)`。R33 起还会用 `FindHomeCardByIdentity` 检查同一应用身份的其它别名绑定（例如静态 `notepad` 与安装应用 `{1AC14E77...}\notepad.exe`）；命中时激活已有的 `boundKey`，不再把同身份应用重复塞进另一张卡。
3. 调用纯规划器；null → 底部提示已满并返回。
4. `NeedsNewPage` 时追加 3 个空 `CardConfig`；补足目标索引。
5. `Card.TryAddBoundApp(key,3)`：新键追加到 `BoundApps` 尾部并把 `AppKey=新键`；不覆盖旧成员。
6. 选中目标卡/目标页、桌面模式、`SetDetailChrome(false)`、`MarkCustom`、`EnsureLayoutSpans`、`TouchRecentApp`、`UpdateVisibleLayout(false)`、`Save`、刷新 UI。
7. 异步 `ApplyConfigurationAsync(...,activateSelected:true)`，旧活动同卡窗口由 ApplyConfig 后台化，新/恢复的目标由 Resolver 找句柄或 `TryLaunch`，完成后拉前台。
8. 结构日志 `PlaceApp: key origin highlighted button -> slot page count reason needsNewPage pages cards=[...]`。

**R34 默认单实例守卫**：`TryLaunch(target, launchToken, allowNewInstance=false)` 在启动前先调用 `GetAppInstanceHandles(target.Key)`；只要该应用已有任一可见、最小化、后台或尚未跟踪的隐藏顶层窗口，就写 `Launch: skip existing-instance key=... instances=N hwnds=[...]` 并跳过启动。`ApplyConfigurationAsync` 在启动前用 `GetCandidates(includeMinimized:true, includeUntrackedHidden:true)` 做一次隐藏已有窗口回退，命中时写 `ApplyConfig: existing hidden key=... hwnd=... -> reveal`，并把窗口 `Unpark` 显示到卡片；同一次 ApplyConfig 还用 `AppCatalog.AppIdentityKey` 维护 `launchIdentities`，对同一身份的多个别名只允许一次启动（日志 `Launch: skip duplicate-in-flight identity=...`）。`GetAppInstanceHandles` 的托管窗口回退按窗口真实进程/标题/身份匹配；仅在非切换稳定状态下才保留卡片 `AppKey` 归属回退，避免切换顶部应用时把旧托管窗口误判成新应用实例。`FocusOrLaunchApp` 同样把未跟踪隐藏窗口纳入查找，避免托盘/隐藏实例被再次启动。

### 3.3 `ActivateBoundApp`（绑定应用置顶）

- 断言 key 在 `card.BoundApps`；若已是 `AppKey`：同一页同卡再次点最近项进入 focus（已聚焦则保持），别的选中卡/其他页只 `SelectCard` 置顶并切页。
- 若 key 是绑定但非顶部：`card.ActivateBoundApp` 只改 `AppKey`；选中 homeSlot、页=homeSlot/3；清 detail 回到桌面/focus 原模式；`UpdateVisibleLayout(false)`、保存、刷新；写 `BoundActivate ... topChanged=true ... cards=[...]`；异步 ApplyConfig（`activateSelected:true`）把旧顶部 detach 进后台并恢复/置顶新顶部。
- **不改变** `BoundApps`、其他卡、卡片顺序、页内槽位（除必要切页）。
- 绑定在另一页时，`SelectCard`/`GoToPage` 会切 `CurrentPage`；页切换是视图状态，不改归属。

## 4. 最近应用 dock 的实际规则（R20/R21/R22 当前实现）

`RefreshRecentApps` 已从“固定入口 + 全部绑定/打开应用”改为**运行实例驱动**：

1. `visibleOrTracked = GetCandidates(true)` 枚举可见/最小化及受跟踪后台窗；`allInstances = GetCandidates(true, includeUntrackedHidden:true)` 额外包含同身份的隐藏顶层真实实例，但隐藏候选必须有正常的窗口矩形；WinForms/GDI/IME 等 0×0/1×1 辅助 HWND 排除在实例和计数外。
2. `openKeys` 只有两类：当前有可见/最小化/受跟踪候选命中，或**上一次已经在最近 dock 中且仍有隐藏真实实例**（防应用关闭主窗只藏托盘时被误判为已退出）。`BoundApps`、`AppKey` 或固定键本身**不再自动产生最近项**：关闭或删除后它们会消失，即使仍保留卡片绑定。重新从卡片占位启动后才重新出现。
3. 最近的稳定顺序仍是：正在运行的 `dsh`、`edge` 固定优先（缺席时后面的项左移），其余按 `SemanticRank`、`AppKey` 排序，不按点击时间；R33 起不再按 `SemanticBucket` 去重，同一应用的静态/动态别名可同时显示；最多 20 项，应用目录独立在左。`GetRecentAppButtons` 根据项数自适应间距：≤16 项 6 DIP、≤18 项 4 DIP、≤19 项 2 DIP、20 项 0 DIP，避免第 17–20 个已运行应用被旧上限挤掉。
4. 每项 `InstanceCount` 取全部真实实例数（含隐藏、多进程/多窗口），`IsActive` 比选中卡 `AppKey`，`IsClosing` 对应删除事务中的键；刷新后只在签名变化时写 `RecentApps:` 日志便于验证。
5. R34 工作台交互：左键 `recent:<key>` 仍走原 `OpenRecentApp`（已绑定则切换/聚焦，未绑定则按规则落卡），不会绕过单实例守卫；右键 `OnMouseRightButtonDown` 命中 `recent:<key>` 才触发 `RecentAppNewInstanceRequested`。悬停提示为“右键新建实例 · 长按 2 秒可删除”，编辑态右键会先退出编辑态再创建。

### 4.1 长按编辑态、删除入口与事务

- **平时无叉号**：普通最近按钮只有图标/边框，悬停提示“应用名 · 长按 2 秒可删除”。删除小 `×` 与 `removerecent:` 命中只在编辑态成立，普通点击仍只走切换。
- **长按计时**：在任一非 closing 的最近应用图标上按下鼠标左键，捕获鼠标并启动 `DispatcherTimer`（30ms Tick）+ `Stopwatch` 阈值 2.0 秒；`recentpress:<key>` / `recentrelease` 是复用同一按下计时入口的本地验证命令。移动超过 8 DIP、提前松开、失去捕获或计时到点时原位置不再命中该应用都会取消；计时到点且仍命中才进入编辑态，日志 `RecentEdit: enter ... holdMs≈2000+`。
- **各自随机初始角度晃动（R22）**：进入编辑态时给每个最近应用键生成独立随机相位 `offset ∈ [0, 2π)`；编辑态由 25ms 动画 Tick 驱动共同时间相位，单个按钮角度为 `sin(phase + offset) × 4°`，相邻按钮不会同向同步摆动；每按钮仍在自身中心用 `RotateTransform` 旋转（含背景圆角、图标、右上角叉号），不是绕整栏公转。退出后清空随机相位表，重新进入会重新随机。应用目录在循环之前绘制，不旋转；模式按钮、应用目录、返回/设置、消息区也不属于晃动集合。
- **何时显示叉号**：仅 `_recentEditMode==true` 且该项不是 `IsClosing` 时绘制右上角叉号；命中区在图标本体之前判定，点击触发 `RecentAppDeleteRequested(key)`。样式/像素对比见测试记录。
- **退出/保持**：点击任何空白/卡片区域、再次点击某个最近图标本体（只退出，不切换）、`recenteditexit` 命令、或所有最近项消失时退出；点击 `×` 后弹确认窗，取消/关闭失败保持编辑态以便重试；成功删除后若还有其他最近应用按钮则保持晃动以便连续删除，全部删空自动退出。退出时停止两枚计时器、清相位、隐藏 tooltip、恢复直立无叉号。点击应用目录或其它功能按钮先退出编辑态，再继续其原动作（应用目录始终不晃）。
- **防冲突**：普通最近点击从原来的鼠标按下触发改为按下计时、抬起仍命中才触发 `RecentAppRequested`；长按触发编辑态后抬起不再切换；编辑态中点击最近图标本体只退出不激活；删除事务期间 `IsClosing` 的项不显示叉号，`OnTick` 刷新时若没有最近项会自动退出编辑态。
- `OnRecentAppDeleteRequested` 异步弹出 `RecentAppDeleteDialog`，显示名称/实例数量，提醒会关闭全部实例、成功退出后同时移除卡片绑定并收起空卡；可见保存确认/拒绝退出会保留，仅隐藏/最小化到托盘会在宽限后强制结束进程。取消只写日志不发送关闭请求。`--command removerecent:<key>` 为直接验证入口（跳过确认）；`removeconfirm:<key>` 打开真实确认窗，`recentdeleteyes` / `recentdeletecancel` 用于自动化确认/取消。测试命令属于本地诊断，不改变普通点击的确认行为。
- 确认后 `RemoveRecentAppCloseAllAsync`：对 `GetAppInstanceHandles` 枚举的全部真实实例各发一次 `WM_CLOSE`，每180ms重新枚举，最长8秒。期间最近项 `IsClosing`，会修改调度/卡片的入口暂时拒绝以保证一致性；不阻塞 UI/dispatcher。
- **R25 强制收尾与 R33 停靠窗修复**：8 秒宽限后若剩余目标窗口全部隐藏/最小化（托盘驻留），`TryForceCloseTrayHiddenApp` 结束剩余窗口所属 PID 的进程树，并额外匹配目标 `ResolveExecutableHint` 可执行路径的启动器进程（BaiduNetdisk.exe 与 BaiduNetdiskUnite.exe 都结束，防止启动器重新拉起）；可见的保存确认/拒绝退出不强制，仍超时失败。共享系统进程（explorer/ApplicationFrameHost 等）跳过。R33 起 `anyVisible` 额外排除 `_viewHidden`：被 `ParkOffscreen` 移到 `(-32000,-32000)` 的停靠窗口虽然仍 `IsWindowVisible=true`，但用户看不到，不再被误判为“可见保存确认”而拒绝 force-kill。真实 Clash Verge 删除尚未重新实测（见测试记录）；记事本停放后工作台删除已实测。
- **R25/R33 卡片清理**：全部实例确认退出后 `RemoveDeletedAppFromCards(key, removeIdentityAliases)` 从所有卡片 `BoundApps` 移除该应用；工作台删除与 `--command removerecent:` 传 `removeIdentityAliases:true`，会按 `AppCatalog.AppIdentityKey` 同时移除同身份的其它别名绑定（例如 C2 静态 `clash` 与 C6 `io.github.clash-verge-rev.clash-verge-rev`）；卡片头部关闭只移除精确 key。若 `AppKey` 是它，则选剩余绑定应用为顶部（`activeSwitchNeeded=True`）或清空（空卡由可见卡计算隐藏）。日志 `cardBindingsUpdated=True activeSwitchNeeded=...`。普通关闭（非最近删除）仍保留绑定并显示等待/未运行占位。
- 正常关闭/崩溃/外部结束后，`RefreshRecentApps` 无运行实例即移除；刷新在每 Tick 末尾，因此自动消失最迟一个 Tick。普通关闭保留的绑定由 `BuildSlots` 显示“未运行”卡占位，可点击重开；显式最近删除成功后不再保留该绑定。

### 4.2 R33 弹窗外点关闭

- `AppPickerWindow`（卡片应用列表/切换/添加选择器）、`SettingsWindow`、`AppCatalogWindow` 均改为非模态 `Show()`，由调用方通过 `Closed` 回调读取 `Result` 并执行保存/切换。
- 三个窗口在 `Deactivated`（点击弹窗外）时延迟关闭：`Closing` 时置 `_closing`，`Dispatcher.BeginInvoke` 中再次检查 `_closing` 与 `IsVisible`，避免 WPF 在窗口正在关闭时重入 `Close()` 抛出 `InvalidOperationException`（R33 修复了 02:34 卡片列表点击外部导致 CardDesk 崩溃的问题）。`SettingsWindow` 在打开壁纸文件选择框期间用 `_suppressDeactivatedClose` 保护。
- 控制器在弹窗打开期间调用 `DeskView.SetOverlayInputBlocked(true)`，阻止鼠标移动/按下/抬起/滚轮穿透到底层卡片；关闭回调恢复输入并重绘背景。
- 实机验证：应用目录、设置、卡片列表打开后点击弹窗外空白均关闭，日志 `Settings: dialog closed accepted=False`，CardDesk 存活；详见 [测试记录](../tests/test-results.md)。

### 4.3 R34 工作台右键新建实例

- `DeskView.OnMouseRightButtonDown` 在非 overlay 状态下命中 `recent:<key>` 且该项非 `IsClosing` 时，取消长按计时、退出编辑态并触发 `RecentAppNewInstanceRequested`；无右键菜单，右键本身直接执行新建。日志 `DeskView: recent new-instance click key=...`。
- `DeskController.OpenRecentAppNewInstance` 先检查 `_exiting/_modeSwitching/_removingRecentKey`；若工作台 key 的同身份应用已绑定到卡片，则使用绑定 key 的 `ModeTarget` 作为 `launchTarget`，否则用当前 key。它调用 `TryLaunch(..., allowNewInstance:true)` 显式绕过默认单实例守卫；启动失败提示“无法创建新实例”，启动后 `ReportNewInstanceAsync` 每 200ms 检查工作台实例数，新增窗口则写 `RecentNewInstance: created key=... before=N after=M` 并提示“已创建新实例”，4 秒仍无新增窗口则写 `no-new-window` 并提示可能不支持多实例。
- 语义边界：右键新建的是新的顶层窗口/进程实例，不自动把第二个窗口塞进同一张卡（CardDesk 当前一卡一托管窗口）；新窗口保持普通顶层窗口，工作台实例计数会增加；之后的普通切换/ApplyConfig 可以选择其中一个实例并把其它可见实例最小化/后台化。对 Windows 11 记事本等自带多窗口/标签策略的应用，启动请求可能被应用合并到一个窗口，届时会收到不支持多实例提示；对微信、Clash 等强单实例应用也不能保证产生第二个窗口。
- 实机验证：记事本 1 个实例时左键后仍 1/1；右键后 2/2，日志 `RecentNewInstance: created before=1 after=2`，工作台 `[notepad]x2`；两实例时再左键仍 2/2。清理后 `RecentDelete: completed requested=2 posted=2`、Notepad 0 个、C1 恢复。详见 [测试记录](../tests/test-results.md)。

### 4.4 R35 身份聚合与多实例闭环

- **启动归一化**：`Start` 调用 `NormalizeDuplicateIdentityBindings`，按 `AppCatalog.AppIdentityKey` 只保留每个身份的第一个绑定；重复绑定从后续卡移除、修正 `AppKey`，再由 `RemoveEmptyPages` 回收空屏。R35 实测日志 `IdentityNormalize: removed=[microsoft.windows.explorer,explorer,io.github.clash-verge-rev.clash-verge-rev] cards=3 page=0`，原 6 卡（C4/C5 Explorer 重复别名、C6 Clash 重复别名）收敛为 3 卡，第二屏消失。
- **工作台按身份聚合**：`RefreshRecentApps` 先按 `AppIdentityKey` 分组，再为每组选代表 key：优先选有存活托管窗口的卡片绑定，其次任一绑定，再回退静态/固定 key。同一应用只生成一个 `RecentAppItem`，`InstanceCount` 使用 `GetAppDisplayInstanceHandles`。R35 实测工作台由 12 个别名项收敛为 6 项（DSH、Edge、Clash、VS Code、此电脑、微信）；IE 不再因 token `explorer` 误匹配 Explorer 窗口（`ApplicationWindowResolver` 的 token 回退只在无 executable hint 时启用）。
- **可展示实例过滤**：`GetAppDisplayInstanceHandles` 聚合同身份所有目标，当最高 `TieRank >= 6`（标题精确匹配目标标签/进程名）时只保留主窗及其同级主窗；否则保留全部窗口。微信因此计数/循环只包含 `Weixin` 主窗，不包含 `Photos and Videos` 辅助窗；Explorer 多个窗口（TieRank <6）仍全部保留，工作台显示 x3。删除仍用完整 `GetAppInstanceHandles` 集合，确保辅助/隐藏窗口也一起关闭。
- **多实例循环与接管**：`OpenRecentApp` 对同身份多实例调用 `CycleRecentAppInstance`，按窗口句柄稳定排序选下一个，设置 `_preferredInstanceHandle/_preferredInstanceKey/_preferredInstanceSlot`；`ApplyConfigurationAsync` 在候选匹配后写 `ApplyConfig: preferred-instance ...` 并覆盖该槽句柄，旧托管窗口照常 detach 到后台。右键 `ReportNewInstanceAsync` 检测到新窗口后，若该应用是当前卡片顶部，则调用 `TryAttachCreatedInstance` → `ApplyConfig` 把新实例直接接入卡片（日志 `RecentNewInstance: attach-to-card`），不再留下浮在卡片外的未托管窗口；若应用不是当前顶部，则保留新窗口供后续工作台左键循环。
- **残留窗口与主窗选择**：`ApplyConfigurationAsync` 的未处理窗口隐藏循环改为 `GetCandidates(includeMinimized:true)`，对可见但已最小化的窗口也执行 `MinimizeWindow`/隐藏并写 `ApplyConfig: hide-unhandled`；Resolver 的 `FindBest` 同分比较优先更高 `TieRank`（标题匹配标签/进程名），其次才是非最小化，修复微信主窗与图片窗同分时选错的问题。
- **R35 实机结果**：C6 死 Clash 别名入口随绑定归一化消失；真实点击“此电脑”工作台图标 `RecentCycle current=0x21051E next=0x2E0A92 instances=3` → `preferred-instance` 接管 C3；第二次点击 `current=0x2E0A92 next=0x880A6E` 再切另一个 Explorer，未新增实例；C3 卡片列表选微信后启动日志 `handles=0x404AE,0x4065E,0x300988`，正确接管 `Weixin` 主窗；右键 Notepad 新实例日志 `attach-to-card slot=0 hwnd=0x6A0C5E`、`preferred-instance`、`Attach ... Notepad`，工作台 `[notepad]x2`，左键 `RecentCycle current=0x6A0C5E next=0x1260842 instances=2` 切到旧实例，两个实例保留；长按删除 `instances=2` → `requested=2 posted=2 postFailed=0`，Notepad 进程 0，C1 恢复 `dsh,code`。
- **尚未在本轮重新覆盖**：卡片头部关闭多应用卡、应用自行关闭后的自动重启行为、设置弹窗点击外部关闭、多页时的页码圆点/快捷键、宽度拖拽与聚焦/详情往返；真实 Clash Verge 删除仍未执行。CUA provider 无法枚举 `WS_EX_TOOLWINDOW/NOACTIVATE` 的 CardDesk 主窗口，本轮 CardDesk UI 使用等价真实桌面鼠标/键盘输入并通过窗口截图与日志核对。

### 4.5 R36 关闭闭环与启动范围

- `ApplyConfigurationAsync(working, done, activateSelected, launchSlot)` 增加启动范围：`LaunchAllSlots=-2` 仅用于启动与模式切换；`LaunchNoSlots=-1` 用于删除后的自动切换；具体槽位用于新增应用（`decision.Slot`）、切换卡片顶部（`homeSlot`）、点击等待卡片（`slotIndex`）以及实例循环/新实例接管。启动循环只在 `launchSlot == LaunchAllSlots || launchSlot == i` 时对缺失目标调用 `TryLaunch`，末尾 `missingLabels` 也只统计本次允许启动的目标，避免普通切换时对其它已关闭绑定应用自动重启并误报“未找到”。
- 外部关闭闭环：应用自行关闭（例如 Notepad 自身 Alt+F4）后工作台会移除该项，但卡片 `BoundApps/AppKey` 仍保留，卡片显示等待；之后切换其他卡片只做现有窗口接管，不再自动重启该应用；只有用户点击等待卡片或通过工作台/目录明确选择该应用时才启动。R36 实测：Alt+F4 后 Notepad 0 个；点击 Clash 切换 C2 时 `ApplyConfig: handles=missing,0x4065E,0x300988` 无 `Launch notepad`，Notepad 保持 0；点击 C1 等待卡片才 `Launch notepad.exe pid=8108`、`Attach hwnd=0x5B00FE`、`ApplyConfig: completed 应用已启动`。
- 多应用卡头部关闭：R36 实测 C1 绑定 `dsh,code,notepad`、当前 Notepad 时点卡片头部 X：`CardClose: slot=0 ... boundCount=3` → `RecentDelete requested=1 posted=1` → C1 恢复 `dsh,code` 并切到 code；CardDesk 存活。删除/关闭后仍走 `RemoveDeletedAppFromCards` 与 `RemoveEmptyPages` 的绑定清理和空页回收。
- 仍需补测：设置弹窗点击外部关闭、多页时的页码圆点与 Win+1/9/方向键、列间宽度拖拽、详情模式；真实 Clash Verge 强制删除仍未执行。

### 4.6 R37 UI 边界复验

- **设置弹窗外点关闭**：真实点击底部设置按钮打开设置（`Settings: dialog open`），再点击设置窗外空白，日志 `Settings: dialog closed accepted=False`、CardDesk 存活；与 R33 的非模态延迟关闭实现一致。
- **列间宽度拖拽**：真实拖动 C1/C2 分隔条（物理约 858,780 → 700,780），`ThreeSpans` 由 `4/4/4` 吸附为 `3/5/4`；再从新分隔条拖回，恢复 `4/4/4`，settings 哈希恢复 `F6DD5D6BC8334021`。拖拽条为 5×64 圆角提示条，拖拽仅吸附整数列。
- **未重跑**：详情模式（设置滚动区未定位到“单屏”按钮，未修改布局）；多页页码圆点/Win 快捷键沿用 R33 历史验证；真实 Clash Verge 强制删除未执行。

### 4.7 R38 应用切换闪屏修复

- **现象与根因**：高频截图对比发现修复前 Clash→Edge 时，Edge 已进入 C2 正确位置但内容区全黑约 100–150ms 才恢复；根因是 `ApplyConfigurationAsync` 对旧托管窗口调用 `WindowManager.Detach`（先 `Restore` 原样式/原位置，再 `SW_MINIMIZE`+`SW_HIDE`），切回时 `Attach` 对 iconic/hidden 窗口 `SW_RESTORE`，触发 Chromium/Tauri 合成表面重建；同时旧窗口 Restore 原位置也可能短暂闪回原桌面位置。
- **停靠替代隐藏**：旧托管窗口从 `_managed` 移出时改为 `_windows.ParkOffscreen(managed)`（不 Restore、不 minimize/hide），记入 `_backgroundMinimized` 与 `_backgroundParked`；新目标从 offscreen 位置 `Attach`，`ApplyCustomChrome` 在屏幕外完成。`ApplyConfig` 先 attach 新窗口并调用 `RepositionAll` 定位（旧窗口此时仍留在卡片原位），随后再 `ParkOffscreen` 旧窗口（日志 `ApplyConfig: park-old`），避免“旧已停靠、新未显示”的空卡片帧。
- **预停靠**：`WindowManager.TrackAndPark` 为已绑定但非当前顶部的可见/iconic/hidden 窗口记录原始 `OriginalPlacement`/样式，将 `WINDOWPLACEMENT.rcNormalPosition` 改到 `-32000` 后用 `SW_SHOWNOACTIVATE` 在屏幕外恢复渲染（不激活、不显示原位置），随后 `SetWindowPos` 保持在屏幕外；`visibleOthers` 对绑定目标优先 `park-background` 而不是 `hide-unhandled`。`_backgroundParked` 的窗口退出时由 `RestoreEverything` 调 `_windows.Restore` 恢复原位置/样式并 `SW_SHOW`（若不可见），随后从 `_backgroundMinimized` 移除；`anyVisible` 排除 `_backgroundMinimized`（停靠窗口不算可见保存框），`visibleOthers`、`RefreshManagedMetadata`、`RemoveCardAt`、`CloseOtherBoundApps`、`AdoptPendingTargets` 等路径清理 `_backgroundParked`。
- **实测证据**：修复前帧目录 `%TEMP%\carddesk-flicker-before`：f05 显示 Edge 内容区全黑、f06 恢复页面；中间版本 `carddesk-flicker-after` f10 出现空卡片帧、`carddesk-flicker-after2` f04 出现 Clash 原位置原生标题栏闪窗。最终版 `carddesk-flicker-after3`：Clash→Edge 时 f11 仍是 Clash、f12 直接是完整 Edge 页面；`carddesk-flicker-after4`：Edge→Clash 时 f05 仍是 Edge、f06 直接是完整 Clash；采样帧中无空卡片/黑屏内容/原位置闪窗。切换日志 `Attach 0x3E087E` → `park-old 0x4065E` → completed，反向 `Attach 0x4065E` → `park-old 0x3E087E` → completed；启动日志 `park-background 0x3E087E`（Edge）。
- **边界**：截图采样约 120–140ms/帧（CopyFromScreen+PNG 开销），不能排除亚帧级闪烁；本轮只对 Clash（Tauri/WebView2）与 Edge（Chromium）双向切换做了帧对比，微信 Qt、Explorer、UWP/Console 的切换未逐个录帧；若其他应用仍出现闪屏再按同框架补测。

### 4.8 R39 CardDesk 自过滤、单实例与 token 匹配

- **自过滤**：`AppCatalog.IsSelfApp`（按名称“车机桌面/CardDesk”、AppId/快捷方式路径含 carddesk）用于 `InstalledAppService.GetAll` 与 `AddInstalledTarget`；`AppCatalog.IsSelfTarget`（标签、key 含 carddesk 或 executable hint 等于当前进程）用于 `Get`/`GetAllTargets`；`NormalizeDuplicateIdentityBindings` 移除已有的 CardDesk 自绑定。实测 `AppCatalog: raw=124 filtered=123`，工作台日志不含“车机桌面”。
- **单实例与 helper**：`Program.Main` 的 `Local\CardDesk.Desktop.Singleton` 互斥量已存在；重复启动写 `Main: another instance already running; exiting` 后返回，进程数保持 1。`StartEdgeGlideHelper` 若发现已有 EdgeGlide 孤儿则记为 `_edgeGlideProcess`（`EdgeGlide: adopted existing pid=...`），退出时 `StopEdgeGlideHelper` 结束；实测退出后 CardDesk/EdgeGlide 均为 0，重启新建 EdgeGlide pid `6372`。
- **token 修复**：`ApplicationWindowResolver` 的 token 回退仅允许 token 长度 ≥5 的前缀匹配（或完整相等），避免 Task Scheduler 的 4 字符 token `task` 匹配 `taskmgr`。任务管理器仍为未适配状态（R31 NOT_ADOPTED）；运行时窗口 `TaskManagerWindow` 受权限保护，`Position failed ... err=5`，不在本轮强行适配。
- **异常退出调查**：09:03 前 CardDesk 进程不存在（EdgeGlide 孤儿保留）；日志止于 07:01:34 且无 `DispatcherUnhandledException/AppDomainUnhandledException/Main fatal/Controller: Exit`；Windows 应用事件 07:14:21 `Application Hang`（ID 1002，`Hang type: Cross-thread`，PID 4280，被系统关闭）。已先启动应用；R39 构建重启后运行正常，未复现；hang 具体 UI 线程阻塞点尚无 dump，继续观察。

### 4.9 R40 UWP 关闭宽限与陈旧命令修复

- **共享系统宿主关闭宽限**：`RecentDelete` 在 8s 超时后，如果剩余窗口句柄的进程全部属于共享系统宿主（`ApplicationFrameHost`/`explorer`/`TextInputHost` 等，`IsSharedSystemHostOnly`），不再立即失败或强制结束，而是再等 6s（`SharedHostCloseGraceMs`）轮询；仍不杀共享宿主。实测 Weather 首次在 8s 超时时窗口仍在，失败后约 1.8s 自行关闭；R40 复测 Weather 在约 7.5s 内完成关闭与探测页回收（未再次触发 8s 超时，6s 宽限分支未直接命中）。
- **陈旧命令不再影响下次启动**：`Program.WriteCommand` 先尝试打开 `Local\\CardDesk.Desktop.Singleton` 互斥量，无运行实例时不写 `command.txt`（`--command` 返回 1；`--exit` no-op）；新实例取得互斥量后删除启动前已存在的 `command.txt` 并记录 `Main: cleared stale command file`。背景：测试脚本里重复的 `--exit` 在无实例时留下 `command.txt`，导致新启动实例约 1s 后读到 `exit` 自动退出；修复后无实例时 `--exit`/`--command reset` 均不留下文件，新实例稳定运行。
- **审计 runner**：新增 `tests/carddesk-adopt-batch-full.ps1`，三张卡全满时自动新建第二页探测槽（slot 3），`adoptcheck` 后 `cardclose:3` 并校验基线；清理失败自动重试一次；仅对 `ADOPTED` 且非共享宿主的新进程做兜底 kill，避免误杀无关候选。batch2/3/4 共 33 个应用（8/4、9/2、10/0）；Git Bash 因用户正在使用而跳过。天气 UWP 的 Start Menu 名称已改为 `Weather`，用旧中文“天气”查询会 NOT_FOUND，补测 `Weather` 通过。

### 4.10 R41 NVIDIA Control Panel 别名适配与 batch5/6 审计

- **NVIDIA Control Panel**：该应用的 shell/UWP 入口启动后实际由 `nvcplui.exe` 提供 `#32770` 窗口；此前 `ApplicationWindowResolver` 用目标名称/token 匹配 `nvcplui` 得分为 0。`AppCatalog.AddInstalledTarget` 现按名称 `NVIDIA Control Panel` 或 AppId 含 `NVIDIACorp.NVIDIAControlPanel` 追加显式进程别名 `nvcplui`（与 Git Bash 的 `mintty` 别名同类）。复测：batch3 初次 NOT_ADOPTED（candidate new=True、score=0）→ R41 部署后 batch5b ADOPTED（`#32770`、`nvcplui`、score=900、elapsed=341ms、crop=False、fit=False），`cardclose:3` 后 0.39s 清理并恢复基线。
- **batch5/6 审计**：batch5 10 个应用 9 ADOPTED / 1 NOT_ADOPTED（仅“运行”候选为空）；batch6 5 个应用 4 ADOPTED / 1 NOT_ADOPTED（仅 Outlook UWP 候选为空）。Office 类应用 PowerPoint/Publisher/Outlook (classic)、Copilot/Excel/Word 等关闭窗口后本批新启动进程仍存活，由 runner 仅对本批新进程兜底结束；未碰用户已有进程。
- **入口/窗口边界**：Windows Media Player 与 Outlook (classic) 当前接管到首启/加载窗口（`setup_wm` 的 `#32770`、`MsoSplash`），不是最终主窗口；NVIDIA Control Panel 与远程桌面连接本身是 `#32770` 对话框；它们仅算“已接管到的窗口”验证，最终主窗口适配留待后续。

### 4.11 R42 任务管理器适配（RunAsInvoker + 提权窗口保护）

- **根因**：任务管理器进程自动提权为高完整性（实测 `elevated=1 integrity=0x3000`），CardDesk 为 `0x2000`；UIPI 使 `SetWindowLongPtr/SetWindowPos` 失败（旧日志 `Attach` 样式不变、`Position failed ... err=5`），因此不能以普通中等权限进程直接接管管理员任务管理器窗口。
- **适配实现**：`AppCatalog.AddInstalledTarget` 按名称“任务管理器”/`Task Manager` 或 AppId 含 `5E8FC15D-96C5-8C7D-B1AF-2757B67E4C6D` 识别，追加 `taskmgr` 进程别名并把启动路径改为 `%SystemRoot%\System32\Taskmgr.exe`；`DeskController.TryLaunch` 直接启动并注入 `__COMPAT_LAYER=RunAsInvoker`，让任务管理器以中等完整性运行后入卡。`Native.IsProcessElevated/IsWindowElevated` 查询令牌提权标志；`FindTargetCandidate`、`ApplyConfigurationAsync` 的 hidden/preferred-instance、`visibleOthers`、`AdoptPendingTargets` 全部过滤提权窗口，避免 Attach/Position 重试和错误隐藏管理员窗口。
- **已有管理员实例**：`TryLaunch` 启动前发现提权 `Taskmgr` 时记录 `Launch: taskmgr elevated-instance-running; cannot embed`，显示“任务管理器正在以管理员权限运行，无法嵌入卡片；请先关闭它，再由 CardDesk 重新打开”，不 Attach、不隐藏。实测日志只有 `skip-elevated-bound` 与 `completed`，无 `Attach`/`Position failed`；关闭该实例后从目录重开，CardDesk 以中等权限启动并成功接管。
- **验证结果**：从应用目录打开任务管理器日志 `Launch: taskmgr compat=RunAsInvoker` → `Attach: hwnd=0xE7D063A class=TaskManagerWindow custom=True style=0x14CF0000->0x96000000` → `ApplyConfig: completed`，窗口矩形 `28,108,555,965` 位于 C1 内，截图为卡片头部 Task Manager/任务管理器 + 进程列表；dsh↔Task Manager 往返复用同一窗口，最终 settings 哈希恢复 `51B4C07C2406691D`。详见 [任务管理器适配报告](../tests/task-manager-adaptation.md)。
- **限制**：卡片内任务管理器是中等权限实例，需要管理员权限的操作受限；已有管理员实例不接管、不隐藏，需要先关闭再由 CardDesk 重开。任务管理器单实例行为保持。

### 4.12 R43 配置“以管理员身份启动”

- **设置项**：`DeskSettings.RunAsAdministrator`（默认 `false`，`Clone` 保留）保存到 `settings.json`；设置窗口“启动方式”区新增复选框“以管理员身份启动”及说明：“保存后下次启动生效：开启会弹出 UAC 请求管理员权限，可直接接管管理员权限的任务管理器；关闭则普通启动。开机自启也会遵循此选项。”保存后底部状态提示下次启动将管理员/普通启动。
- **启动逻辑**：`Program.Main` 在普通启动、互斥量之前读取 `SettingsStore.LoadRunAsAdministratorFlag()`：已有实例则记录 `Main: another instance already running; exiting` 并退出（不弹 UAC）；开关开启且当前未提权时，用 `Process.Start` + `Verb=runas` 重新拉起自身，成功后记录 `Main: elevated instance launched pid=...; exiting current instance` 并退出当前进程；UAC 取消/失败记录 `Main: elevation cancelled/failed ...; continuing non-elevated` 并回退普通启动；已提权时记录 `Main: RunAsAdministrator=true; already elevated`。`--command`/`--exit` 等命令在提权逻辑之前处理。
- **权限自适应任务管理器**：`Native.IsCurrentProcessElevated/IsWindowAboveSelfPrivilege/IsProcessAboveSelfPrivilege`；所有候选/隐藏/preferred/visibleOthers/AdoptPendingTargets 过滤条件改为“窗口权限高于自身才跳过”。管理员模式下任务管理器 `TryLaunch` 不注入 `RunAsInvoker`（日志 `Launch: taskmgr admin-mode; no RunAsInvoker`），可直接接管管理员任务管理器；普通模式下保持 R42 的 `RunAsInvoker` 与已有管理员实例保护。
- **验证**：真实 UI 滚轮滚动截图核对“启动方式”区；真实勾选并保存 `RunAsAdministrator=True`（settings `1292E614AFEE7F36`，日志 `Settings: applied RunAsAdministrator=True`）；开启后第二次启动 `CardDesk.exe` 立即退出、进程数保持 1、日志 `Main: another instance already running; exiting` 且无 UAC；再次通过 UI 取消勾选保存 `RunAsAdministrator=False`（settings 恢复 `045F217D1F82D208`，日志 `Settings: applied RunAsAdministrator=False`）。普通模式任务管理器回归通过（`Attach` TaskManagerWindow、无 `Position failed`，切回 dsh 后 settings 不变）。详见 [管理员启动配置报告](../tests/admin-startup-option.md)。
- **未自动化验证**：开启开关且没有运行实例时，启动会弹出 UAC 安全桌面等待用户确认；本轮未点击 UAC，因此实际管理员进程接管及管理员任务管理器入卡需用户手动验证。默认关闭时保持普通启动与普通自启。

### 4.13 R44 第七批应用审计（VS Code、Logi Options+、Grok Build）

- 三款 Electron/Chromium 窗口均被接管：`Visual Studio Code`（`Chrome_WidgetWin_1`、进程 `Code`、score=960、1360ms）、`Logi Options+`（`logioptionsplus`、score=960、2385ms）、`Grok Build`（AppId `Anysphere.Cursor`、进程 `Cursor`、score=960、2594ms）；均 `customChrome=True`、`cropTitlebar=True`（42 DIP）、`fitClient=True`。
- VS Code 关闭窗口后本批新启动的 `Code` pid 29112 残留，由 runner 兜底结束；Logi Options+、Grok Build 无残留。每项探测页 slot 3 均回收，settings 恢复 `045F217D1F82D208`、`RunAsAdministrator=False`。
- 累计审计 71/124（62 ADOPTED / 9 NOT_ADOPTED）；剩余 53 行含 CardDesk 自身与用户正在用的 Git Bash，约 51 个可继续，多为系统管理/安全/远程/隐私/正在运行应用。详见 [batch7 报告](../tests/adopt-audit-batch7.md)。

### 4.14 R45 “立即以管理员身份重启”按钮

- 设置窗口“启动方式”区新增按钮“立即以管理员身份重启”（当前已提权时禁用并显示“当前已以管理员身份运行”）；点击后自动勾选 `RunAsAdministrator`、保存设置并关闭设置窗口，DeskController 在设置应用后调用 `RestartAsAdministrator()`。
- `RestartAsAdministrator()` 使用 `runas` 启动 `CardDesk.exe --elevated-takeover`：UAC 同意后记录 `AdminRestart: elevated pid=...; exiting current instance` 并 `RequestExit()`；新管理员实例最多等待 15 秒获取旧实例释放的单实例互斥量。取消 UAC（err=1223）记录 `AdminRestart: elevation failed/cancelled`，当前普通实例继续运行并提示下次启动仍会请求 UAC。设置保存本身不弹 UAC。
- 验证：构建/部署 hash `A669D668...`，0 警告 0 错误，45/45 测试；截图确认按钮及更新说明；真实触发普通启动 UAC（用户保存 true 后重启），用户取消后日志 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`、`Main: starting`、`ApplyConfig: completed`，普通实例正常启动（CardDesk pid `29604`、EdgeGlide `28324`、Taskmgr `28236`），settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。实际点击新按钮并同意 UAC 的完整管理员接管路径需用户手动验证。详见 [管理员重启按钮报告](../tests/admin-restart-button.md)。

### 4.15 R46 橙色复选框/单选框全局样式

- 新增 `UiTheme.cs`，`Program.Main` 在创建 `Application` 后调用 `UiTheme.Apply(app)` 注册 `CheckBox`/`RadioButton` 隐式样式；所有当前和后续控件自动生效。
- 选中状态填充橙色 `#FFFF8A3D`（白色对勾/圆点），未选中深色底 `#FF111B24`、边框 `#FF4A6072`，悬停/键盘聚焦橙色边框，禁用透明度 0.45；支持复选框不确定状态。当前项目所有 CheckBox 位于 SettingsWindow 且无本地 Style 覆盖；当前无 RadioButton 实例，样式已就绪。
- 验证：`XamlReader.Parse` 在 STA WPF 下解析 CheckBox/RadioButton 两份 ControlTemplate 成功；构建 0 警告 0 错误、45/45 测试；部署 hash `F4A58293...`；管理员 CardDesk pid `20620`、EdgeGlide pid `35348`、Taskmgr pid `28236`，settings `1292E614AFEE7F36`、`RunAsAdministrator=True`；设置窗口截图可见 4 个“显示”复选框均为橙色填充+白色对勾。管理员窗口无法被普通权限自动化滚轮/点击，下方同一样式复选框与当前不存在的 RadioButton 视觉未逐项实机验证。详见 [橙色控件样式报告](../tests/orange-toggle-style.md)。
- R45 按钮随后已由用户实机点击并在 UAC 确认，日志 `21:08:15 Controller: Exit` → `Main: RunAsAdministrator=true; already elevated` → `Main: elevated-takeover requested` → `Main: starting` → `ApplyConfig: completed`，R45 完整管理员接管路径已验证通过。

### 4.16 R47 消息接入可行性实测

- 实测本机：微信 `4.2.1.11` 主窗口 `0x300988`（`Qt51514QWindowIcon`、标题 `Weixin`）的 UI Automation 子元素为 0，标题无未读数字；企业微信 `5.0.2.6008` 测试启动为 `WeChatLogin` 登录窗口，UIA 仅 1 个空 `PerryShadowWnd` Pane（未登录无法测消息列表，测试后已关闭）；钉钉未安装。
- Windows `UserNotificationListener` 在本机非打包桌面进程可用，`GetAccessStatus()=Allowed`，可读取活动 Toast 来源（测试时 4 条：Defender、Explorer×2、截图工具，无微信/企微通知）。
- 结论：右下消息栏与工作台图标角标可做；真实未读会话数/聊天内容当前无法可靠读取（微信 Qt UIA 0 子元素、企微登录窗口仅空 Pane、钉钉未安装；不建议读本地数据库）。推荐以 Toast 通知监听为主，角标显示“通知计数”（非真实未读会话数），保留标题回退；需一次性通知访问权限。现有 `MonitorAppMessages` 仅覆盖微信/QQ 标题正则，工作台图标尚无角标字段。详见 [可行性实测报告](../tests/message-integration-feasibility.md)。

### 4.17 R48 Windows Toast 消息接入（消息栏 + 工作台角标）

- 新增 `NotificationMonitorService`：后台 Windows PowerShell 5.1 helper 每 2 秒通过 `UserNotificationListener` 读取活动 Toast，输出 JSON（status/appId/displayName/id/created/title/body）；父 PID 检查退出、CardDesk 15 秒重试、Dispose 结束子进程；`Unspecified` 时尝试一次 `RequestAccessAsync()`。
- `DeskController.MonitorNotifications()`：首快照建立基线并统计角标；后续新的微信/企业微信/钉钉通知调用 `AddMessage` 进入右下消息栏（标题+正文，日志不记录正文），按活动 Toast 数更新角标计数；`RecentAppItem.NotificationCount` + `DeskView.DrawRecentDock` 在图标右上角绘制橙色角标（>99 显示 99+，编辑态隐藏）；增加 `clearmessages` 诊断命令；保留原标题正则 `MonitorAppMessages()` 作为回退。
- 验证：构建/部署 hash `41F90605...`，0 警告 0 错误，45/45 测试；日志 `Notification: helper started pid=10136`、`Notification: status=Allowed active=4`；用微信 AUMID 生成本地测试 Toast 后活动通知 4→5，日志 `Notification: new kind=WeChat source=微信 ...`、`RecentApps: ...微信[...]x1:notify1`；底部截图确认微信图标橙色角标 `1`、消息栏显示 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`（中文测试脚本需 UTF-8 BOM，CardDesk 端显示正常）；删除测试 Toast 后计数回 4、角标消失，`clearmessages` 后恢复“暂无消息”。最终管理员 CardDesk pid `2580`、EdgeGlide pid `11592`、Taskmgr pid `28236`、helper pid `10136`；settings `1292E614AFEE7F36`。详见 [通知接入报告](../tests/notification-integration.md)。
- 限制：角标语义为活动 Toast 通知数而非软件真实未读会话数；仅用本地微信 AUMID Toast 验证，未收到真实微信/企微/钉钉消息（企微未登录/钉钉未安装）；需通知访问权限；helper 依赖 Windows PowerShell 5.1 WinRT。

### 4.18 R49 工作台角标改为纯红点

- 用户明确不做 OCR，采用 Toast 方案的简化展示：工作台对应应用图标右上角只显示纯红点（不显示数字/99+）；`DeskView` 使用 `#FFEF4444` 填充、5 DIP 半径、深色描边；内部仍以 `NotificationCount > 0` 判断通知存在，消息提示栏逻辑不变。
- 验证：部署 hash `E0F066E3...`、0 警告 0 错误、45/45 测试；本地微信 AUMID 测试 Toast 后 `Notification: new kind=WeChat source=微信`、`RecentApps ...微信...:notify1`，底部截图确认红点无数字 + 消息栏中文提示；移除 Toast 后活动通知回到 3、`RecentApps` 不带 notify、红点消失，`clearmessages` 后“暂无消息”。最终 CardDesk pid `34868`（管理员）、EdgeGlide `17720`、Taskmgr `28236`、helper `5828`；settings `1292E614AFEE7F36`。详见 [通知接入报告](../tests/notification-integration.md)。

### 4.19 仍存在的通用调度接缝

- `--command closeapp` 仍是旧语义：只向当前选中卡的活动 `_managed` 发一次 `WM_CLOSE`，不负责关闭该 app 其他实例。全部实例删除走最近 `×`；两条路径未来应统一到 `AppLifecycleService`。
- dock 点击已绑定但未运行（该条目正常情况下已不在 dock；只能经旧命令/竞态）仍是 `ActivateBoundApp(topChanged=false)` → `SelectCard` 不启动；卡片占位点击可启动。R20 不改变这个旧路径。
- `RemoveCardAt` 的立即 `Forget`/只关活动+后台等缺口仍保留；不要把最近应用删除的优雅确认误认为整卡关闭已升级。
- **R22 身份修复**：`AppCatalog.BuildPatterns` 不再把 `Microsoft.VisualStudioCode` 这类点分 shell 身份当文件名去扩展名（此前误生成通配模式 `microsoft`，把隐藏的 Microsoft Defender 窗口计为 VS Code 实例，导致真实 VS Code 关闭后最近项仍显示并反复 8 秒超时）。仅剥离已知快捷方式/文件扩展名，保留完整 shell 身份；`Microsoft.VisualStudioCode` 的目标匹配不再命中 Defender。`git-bash.exe` 启动器的目标模式追加真实窗口进程 `mintty`。
- **R22 等待卡片按钮**：绑定了应用但当前没有托管 HWND（启动中/失败/刚关闭）的卡片，也用 `Slot.AppKey` 非空判定显示并响应卡片头部切换、添加、关闭按钮；`OnWindowControl` 的关闭路径不再要求 `_managed` 非空，因此等待卡片可通过 `×` 移除。空槽（无任何绑定）仍只显示添加/选择入口。
- **R24 打开入口统一**：应用目录回调不再直接调用 `InstalledAppService.Launch(app)`，改为 `OpenFromAppCatalog(app)` → `AppCatalog.AddInstalledTarget(app)` → `PlaceNewApp(app.AppId, fromButton:false, sourceSlot:-1, highlightedForPlacement:_selectedCardIndex, origin:"catalog")`，因此应用目录与最近应用 dock 共用同一容量/归属/分页/满载拒绝规则；卡片头部添加/切换选择器仍用 `fromButton:true` 的按钮上下文。`Microsoft.Windows.Computer`（此电脑）没有快捷方式可执行路径，R24 为其补 `explorer.exe` 身份提示，解决英文窗口标题 `This PC` 与中文 App 名 `此电脑` 不匹配导致 15 秒匹配失败、窗口悬浮在卡片外的问题。实机验证 `catalogapp:Microsoft.Windows.Computer` 日志 `PlaceApp origin=catalog -> slot=2` 后 `Attach ... CabinetWClass custom=True`；`IDENT-05` 覆盖。
- **R25 启动器/欢迎窗替换主窗口**：`AdoptPendingTargets` 不再只处理空槽；当某槽的托管窗口已隐藏/最小化（且不是 `_viewHidden`/`_backgroundMinimized` 的视图/后台状态），且存在同一目标、另一进程名的可见候选时，`Detach` 旧窗口并从 `_managed` 移除，`Attach` 新主窗口并写 `AdoptReplacement: slot=... old=... new=...`。百度网盘先由 `BaiduNetdisk.exe` 显示 `DuiHostWnd`“欢迎使用百度网盘”启动窗，随后由 `BaiduNetdiskUnite.exe` 创建 `Chrome_WidgetWin_1` 真正主界面；旧逻辑因槽内已有隐藏欢迎窗而不接管主界面，导致主窗口悬浮成原生页面。实机日志 `Attach hwnd=0x560606 class=Chrome_WidgetWin_1 custom=True`、`AdoptReplacement: slot=2 ... old=0x6602AA(BaiduNetdisk) new=0x560606(BaiduNetdiskUnite)`；主窗口按 Chrome 自绘壳裁剪 42 DIP 并显示 CardDesk 头部。
- **R25 防误判 F11/选中回退**：`PositionManaged` 只在窗口实际覆盖显示器时才认定原生全屏并发送 F11；普通几何瞬态只触发重试定位。`UpdateSelectedCardFromForeground` 在 `_modeSwitching`/最近删除期间不抢占 `_selectedCardIndex`，避免慢启动应用（豆包约 2.2 秒出现窗口）刚接管就被旧前台 Edge 改回选中卡。实机豆包新启动日志 `ApplyConfig: activated slot=2 app=doubao.chatapp`，无 `Native fullscreen detected`。
- **R26 工作台显示与更名（R27 纯图标调整）**：用户可见的底部标签、删除确认窗、状态提示统一改为“工作台”（内部 `RecentApps`/`RecentAppItem` 与历史文档保留旧名）。`RecentAppItem.AppIcon` 取真实图标：`AppCatalog.GetAppIconSource` 优先 Start Menu 安装图标，否则从目标可执行路径用 `InstalledAppService.GetIconForPath`/`SHCreateItemFromParsingName` 提取关联图标，失败才回退原有矢量图标。R26 曾把工作项改为自适应宽度（52–76 DIP）的高 42 圆角卡片：上方 18×18 真实图标、下方 9.5px 应用名称；R27 按反馈改为 **42×42 纯图标 tile，真实图标放大到 30×30，不再绘制名称文本**（悬停 tooltip 仍显示名称），R27 时最多 10 项（R33 起扩为 20 项）；命中区/编辑态叉号/随机摆动仍按每个 tile 自己的矩形与中心计算。截图确认底部标题“工作台”，项目仅显示放大的 AI 对话与 Edge 真实图标，无名称标签。
- **R26 卡片头部“关闭”**：按钮提示从“关闭卡片”改为“关闭”，`OnWindowControl(Close)` 不再调用旧 `RemoveCardAt`，而是调用 `RemoveRecentAppCloseAllAsync(card.AppKey)`。卡片 `BoundCount()==1`：关闭应用全部实例→`RemoveDeletedAppFromCards` 移除绑定→空卡由可见卡计算隐藏（实机 Notepad `boundCount=1`、`activeSwitchNeeded=False`、C3 消失）；`BoundCount()>1`：只关闭当前顶部应用→移除该绑定→卡片保留并把剩余最后一个绑定应用设为顶部并 `ApplyConfigurationAsync`（实机 Calculator `boundCount=2`、`activeSwitchNeeded=True`、C3 切换到 Notepad）。`--command closecard`/`RemoveCardAt` 保留 legacy 语义，不属于 R26 头部按钮。

- **R28 应用目录点击加固**：`DeskView.HitKey` 在普通与详情模式中先判断 `GetAppCatalogRect`，再判断工作项/分页，避免任何命中重叠；`OnMouseLeftButtonDown` 的 `catalog` 分支记录 `DeskView: catalog click`。`OpenAppCatalog` 在 `_appCatalogWindow` 存在时先检查 `IsLoaded && IsVisible`，可见则置顶/激活/聚焦并记录 `AppCatalog: activate existing`；否则丢弃失效引用并重建，`Closing`/`Closed` 都仅在仍是当前窗口时清空引用，`Show` 后调用 `Activate` 并记录 `AppCatalog: open apps=N`。`HoverTooltipWindow.OnSourceInitialized` 追加 `WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`，确保提示窗不会拦截鼠标。实机日志 `DeskView: catalog click` → `AppCatalog: open apps=124`；悬停提示后点击、点 X 后重新点击均成功。

- **R32 空屏回收与卡片应用列表**：`RemoveDeletedAppFromCards`（工作台删除/卡片头部关闭）和旧 `RemoveCardAt` 在绑定变化后调用 `RemoveEmptyPages`：按 3 卡一页扫描，完全无 `BoundApps/AppKey` 的页整页移除（至少保留第 1 页），同步调整 `CurrentPage`、`_selectedCardIndex` 与后续页 `_managed.SlotIndex`，并写 `PagesTrim` 日志。实机日志 `CardClose: slot=3 app=explorer boundCount=1` → `PagesTrim: cards=3 page=0 selected=2`，第二屏消失。`DeskView` 卡片头部新增列表按钮（`cardapps:N`，位于切换/添加/关闭左侧），`OnCardAppsRequested` 用 `AppPickerWindow` 的 `restrictKeys` 模式只列出该卡 `BoundApps`，显示图标/名称/当前应用标记，点击其他绑定应用调用 `ActivateBoundApp` 切换并写 `CardAppsSwitch`。分页仍由 `CardPlacementPlanner.Plan` 判断当前屏三张卡是否都满 3 个应用；C3 单独满不会新建第二屏。

## 5. 分屏、聚焦、详情、分页状态

- `desktop`：三/两/单列由 `Layout`、有效非空卡和 span 决定；`ApplyViewVisibility` 只展示可见卡，其余视图隐藏。
- `focus`：进入 `EnterFocus(slot)`，只把该卡大窗显示，其余进视图隐藏；再点已选中最近同一顶部可放大；点击返回/再次卡头 title 返回桌面。`SetDetailChrome(false)`。
- `detail`：`EnterDetail`；活动窗口占满内容区（`backdropRect`）、`CropTitlebar=false`、`ClipToCard=false`；`DetailTopShieldWindow` 作顶部返回层；detail 若窗口消失，Tick `ExitToDesktop("three")`；原生最大化被 guard 退回桌面。
- `CurrentPage` 与每屏 3 槽、最多4屏。`GoToPage`：选择目标屏第一个非空顶部卡，退出 focus/detail 回 desktop；保存；激活其 managed（若有）。R33 起底部不再绘制“屏幕一/二…”文字页签；`PageCount>1` 时 `DeskView.DrawPageDots` 在底部工作条顶部居中绘制页点（当前页白色、其余灰色、悬停强调色，命中区 18×18，tooltip `page:N`）。点击 `page:N` → `PageSelectedRequested` → `GoToPage`；`PageRequested` 仍负责相对 page 命令。
- **R33 切屏快捷键**：`ManagedKeyboardGuard` 在前台为受管窗口或 CardDesk 自身进程时拦截 Win+1..9（`PageSelected`，0 基）和 Win+Left/Win+Right（`PageStepRequested(-1/+1)`）；控制器通过 Dispatcher 调用 `HandlePageShortcut`/`HandlePageStepShortcut`，有 overlay、模式切换或退出时忽略。F11、Win+Up/Down/Home/Z、Alt+Space 的原有拦截逻辑保留（F11 仅对受管窗口）。
- **R33 列间宽度提示条**：`DeskView.DrawSplitters` 在每两列卡片间隙中心绘制 5×64、圆角 2.5 的竖条；普通为 `rgb(92,105,118)`，悬停/拖动时为 `Accent`；detail 模式不画。间隙仍负责拖拽和吸附宽度。

四规则/调度测试记录：

- 纯规则工程 `tests/CardDeskRuleTests` 当时 **37/37** 通过：规则1 5项、规则2 7项、规则3 7项、规则4 8项、归属/迁移/克隆10项（详见 [R17 用例](../tests/CARD-DESK-TEST-CASES.md)）。
- 实机历史验证：微信+有道同卡往返、非高亮添加、满页翻屏、底部屏幕按钮截图；这些证据归档于测试文档，不能替代后续关闭/原生栏专项验收。

## 6. 调度层与关闭层的接缝（必须一起改）

1. `PlaceNewApp/ActivateBoundApp` 的“旧顶部后台化”调用 `Detach`，是关闭之外的状态；关闭逻辑不得把后台当已关闭，也要知道后台句柄不再是 `_managed`。
2. `_backgroundMinimized` 是关闭整卡唯一枚举源，但绑定是持久目标；建议 `AppInstance/Binding` 分离后用 `Binding → current instance` 找全窗口，不按集合凑。
3. `ApplyConfigurationAsync` finally 会 `RefreshManagedMetadata`、重算 UI、`ApplyViewVisibility`；关闭事务期间应加互斥/操作代号，避免把正在关闭的窗口重新 attach/激活。
4. 一切用“当前顶部 `AppKey` + `_managed`”推断正在运行的地方，都要在引入 `NotRunning/Closing` 后更新显示与点击行为。

## R50：微信声音提醒 + 数字角标

- 新增 AudioActivityMonitor（NAudio Core Audio）：每 100ms 轮询默认播放设备的进程音频会话，监听 Weixin.exe/WeChat.exe 的 AudioSessionState；仅在进程音频会话从 Inactive 变 Active 时算一次声音提醒（900ms 去抖），不读取、不录制、不改系统音量。
- 微信提示音触发时：工作台微信图标显示红色实心圆 + 淡灰外框/淡灰数字（AudioAlertCount）；右下角消息栏合并为一条“微信有新消息”；右上角 Toast 使用微信应用图标 + “您有一条新消息”，重复提醒刷新同一 Toast 而不堆叠。
- 微信窗口为当前前台窗口时不累计提醒次数（IsWeChatForeground）。
- 消息中心消息可点击：点击后清空该应用消息提示，关闭消息中心，并切换到对应应用。
- 实测：真实微信提示音 50ms 轮询日志从 0 累计到 7 次，右下角始终一条消息，工作台数字角标累计；微信前台期间不增加计数。
