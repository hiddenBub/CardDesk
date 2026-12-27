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

持久化边界：关闭应用不会自动改 `BoundApps`（这一点需后续明确实现，见 [03](./03-close-lifecycle.md)）。当前没有独立的 `RuntimeState`。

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
| 最近应用 dock 未绑定应用（如固定快捷浏览器不再在任何卡） | `OpenRecentApp` → `PlaceNewApp(fromButton:false)` | 最近应用上下文，高亮卡；无 `buttonSlot` |
| 卡片头部 `+` 添加 | `OnCardAddRequested(index)` → 选图窗，保存 `_pickerSourceSlot/index`、`_pickerHighlightedSlot` 为打开时高亮 | `fromButton:true`, source=按钮卡, highlighted=打开前高亮；**不再先把按钮卡设为高亮** |
| 卡片头部切换/当前 `switch-picker` | `OnCardSwitchApp(index)` 设定选中该卡 → picker → `PlaceNewApp` | 同一放置策略；已绑定其他卡的项在 picker 中禁用；同一卡其他绑定可选但仍只调度，不重复绑定 |
| `--command addcard:key` | `AddCardToWorkspace` 兼容包装 | 仍走 `PlaceNewApp`，source=当前选中卡 |
| `--command recentapp:key` | 直接 `OpenRecentApp`（不要求 key 当前出现在 dock） | 便于集成测试 |

`OnCardAddRequested` 不抢高亮是正确的边界：非高亮按钮和当前高亮是两个不同上下文。

### 3.2 `PlaceNewApp`

1. `_modeSwitching` / `_exiting` 时拒绝。
2. `CanonicalAppKey` 规范化；若已属于任一卡，绝不重复/移动，转 `ActivateBoundApp(home)`。
3. 调用纯规划器；null → 底部提示已满并返回。
4. `NeedsNewPage` 时追加 3 个空 `CardConfig`；补足目标索引。
5. `Card.TryAddBoundApp(key,3)`：新键追加到 `BoundApps` 尾部并把 `AppKey=新键`；不覆盖旧成员。
6. 选中目标卡/目标页、桌面模式、`SetDetailChrome(false)`、`MarkCustom`、`EnsureLayoutSpans`、`TouchRecentApp`、`UpdateVisibleLayout(false)`、`Save`、刷新 UI。
7. 异步 `ApplyConfigurationAsync(...,activateSelected:true)`，旧活动同卡窗口由 ApplyConfig 后台化，新/恢复的目标由 Resolver 找句柄或 `TryLaunch`，完成后拉前台。
8. 结构日志 `PlaceApp: key origin highlighted button -> slot page count reason needsNewPage pages cards=[...]`。

### 3.3 `ActivateBoundApp`（绑定应用置顶）

- 断言 key 在 `card.BoundApps`；若已是 `AppKey`：同一页同卡再次点最近项进入 focus（已聚焦则保持），别的选中卡/其他页只 `SelectCard` 置顶并切页。
- 若 key 是绑定但非顶部：`card.ActivateBoundApp` 只改 `AppKey`；选中 homeSlot、页=homeSlot/3；清 detail 回到桌面/focus 原模式；`UpdateVisibleLayout(false)`、保存、刷新；写 `BoundActivate ... topChanged=true ... cards=[...]`；异步 ApplyConfig（`activateSelected:true`）把旧顶部 detach 进后台并恢复/置顶新顶部。
- **不改变** `BoundApps`、其他卡、卡片顺序、页内槽位（除必要切页）。
- 绑定在另一页时，`SelectCard`/`GoToPage` 会切 `CurrentPage`；页切换是视图状态，不改归属。

## 4. 最近应用 dock 的实际规则

`RefreshRecentApps`（约1174）：

1. `GetCandidates(true)` 枚举可见及受跟踪后台窗；所有 `AppCatalog.GetAllTargets()` 用 resolver 命中即加入 `openKeys`；在管的活动应用也加入；最后**把所有 `Cards[].BoundApps` 都加入**。
2. 固定键顺序 `dsh, edge` 永远在最前（即使未绑定也会显示，语义是快捷入口）；应用目录由最左独立按钮绘制。
3. 其他键按 `SemanticBucket` 去重、按 `SemanticRank` 再 key 排序，**不按点击时间重排**；最多 10 项。
4. `IsActive`：equality 比较 `item.Key` 与当前 `_selectedCardIndex` 卡的 `AppKey`。

与关闭相关的缺口：

- 因第1步“所有绑定都加入”，已关闭的应用仍可能显示在最近 dock；只是点击行为不一致（顶部未运行时可能不重试）。应在运行态感知后仅把“实际运行/可恢复的后台”列为最近可切换，已关闭绑定在卡片占位显示“未运行，点击打开”。
- dock 点击已绑定但未运行：`ActivateBoundApp(topChanged=false)` → `SelectCard`，无 managed 时 `SelectCard` 不会自行 `ApplyConfigurationAsync`；而点击卡片占位 `OnCardActivate` 有重试逻辑。应统一为 `EnsureRunning + Activate`。

## 5. 分屏、聚焦、详情、分页状态

- `desktop`：三/两/单列由 `Layout`、有效非空卡和 span 决定；`ApplyViewVisibility` 只展示可见卡，其余视图隐藏。
- `focus`：进入 `EnterFocus(slot)`，只把该卡大窗显示，其余进视图隐藏；再点已选中最近同一顶部可放大；点击返回/再次卡头 title 返回桌面。`SetDetailChrome(false)`。
- `detail`：`EnterDetail`；活动窗口占满内容区（`backdropRect`）、`CropTitlebar=false`、`ClipToCard=false`；`DetailTopShieldWindow` 作顶部返回层；detail 若窗口消失，Tick `ExitToDesktop("three")`；原生最大化被 guard 退回桌面。
- `CurrentPage` 与每屏 3 槽、最多4屏。`GoToPage`：选择目标屏第一个非空顶部卡，退出 focus/detail 回 desktop；保存；激活其 managed（若有）。底部 `GetPageTabButtons` 绘“屏幕一/二…”胶囊；点击 `page:N` → `PageSelectedRequested` → `GoToPage`；`PageRequested` 仍负责相对 page 命令。

四规则/调度测试记录：

- 纯规则工程 `tests/CardDeskRuleTests` 当时 **37/37** 通过：规则1 5项、规则2 7项、规则3 7项、规则4 8项、归属/迁移/克隆10项（详见 [R17 用例](../tests/CARD-DESK-TEST-CASES.md)）。
- 实机历史验证：微信+有道同卡往返、非高亮添加、满页翻屏、底部屏幕按钮截图；这些证据归档于测试文档，不能替代后续关闭/原生栏专项验收。

## 6. 调度层与关闭层的接缝（必须一起改）

1. `PlaceNewApp/ActivateBoundApp` 的“旧顶部后台化”调用 `Detach`，是关闭之外的状态；关闭逻辑不得把后台当已关闭，也要知道后台句柄不再是 `_managed`。
2. `_backgroundMinimized` 是关闭整卡唯一枚举源，但绑定是持久目标；建议 `AppInstance/Binding` 分离后用 `Binding → current instance` 找全窗口，不按集合凑。
3. `ApplyConfigurationAsync` finally 会 `RefreshManagedMetadata`、重算 UI、`ApplyViewVisibility`；关闭事务期间应加互斥/操作代号，避免把正在关闭的窗口重新 attach/激活。
4. 一切用“当前顶部 `AppKey` + `_managed`”推断正在运行的地方，都要在引入 `NotRunning/Closing` 后更新显示与点击行为。
