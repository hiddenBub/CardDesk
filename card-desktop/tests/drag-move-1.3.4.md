# CardDesk 1.3.4：拖拽移动应用 + 卡片顶部按钮去重

日期：2026-12-30　版本：**1.3.4**　安装方式：通过 1.3.4 发布包升级安装到默认目录（非管理员）

> 历史记录说明：本文验证的是 **1.3.4**；随后 **1.3.5** 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置、**1.4.0** 增加微信语音提示/全界面明暗色与中英文，并重新打包安装；当前版本见 [wechat-voice-and-i18n-1.4.0.md](wechat-voice-and-i18n-1.4.0.md)。

## 需求

用户反馈：“要拖拽手势，另外检查一下看卡片顶部的按钮有没有功能重复的”。

1.3.3 已实现“目标卡片 + → 选择器 → 从卡片 N 移入”的显式移动，但还没有拖拽手势；同时卡片标题栏右侧有 4 个图标按钮，需要检查是否重复。

## 一、拖拽手势

### 使用方式

- **拖动当前应用**：按住卡片标题栏左侧的应用图标，拖动超过约 8 DIP 后进入拖拽状态；拖到**当前页另一张可见卡片**上松手，即把该应用从原卡片移到目标卡片，并成为目标卡的当前/顶部应用（窗口跟随）。
- 拖拽时显示跟随指针的浮层标签（“移动到卡片 N：应用名”），目标卡片用强调色描边；目标是已满载（3 个应用）的卡片时描边变红，松手后控制器拒绝并显示“无法移动应用：目标卡片已满（最多 3 个应用）”。
- 单击应用图标而不拖动仍按原行为聚焦卡片；拖回源卡片、拖到卡片外或鼠标捕获丢失时取消，不修改配置。
- 仅移动卡片**当前的顶部应用**；同一张卡片内其他已绑定应用可先通过卡片应用列表切为顶部，再拖拽（或继续使用 + 选择器）。桌宠固定在中央卡、不可拖动；原生标题栏应用不显示 CardDesk 标题栏时没有拖拽图标，使用 + 选择器。
- 拖拽只作用于当前页可见卡片；跨页移动需翻到目标页后拖拽，或继续使用 1.3.3 的目标卡片 + 选择器。

### 实现

- `DeskView`：
  - 新增 `CardDrag` 状态（源卡片、应用键、起点、当前点、目标卡片、是否已超过阈值）与 `CardAppMoveRequested(sourceSlot, targetSlot)` 事件。
  - 标题栏应用图标新增命中键 `carddrag:{index}`（仅当标题栏可见、当前应用非空且不是桌宠时）。
  - 鼠标按下后捕获鼠标并进入待拖拽状态；移动超过 8 DIP 才标记 `Started`，避免影响单击；`UpdateCardDrag` 实时计算目标卡片并重绘，`DrawCardDrag` 绘制目标卡片描边/红色满载提示和随指针的浮层标签。
  - 松手时：未开始拖动则触发 `CardActivateRequested`（保留原“点图标聚焦卡片”）；已拖动且有落点则触发 `CardAppMoveRequested`；`OnLostMouseCapture` 取消拖拽。
  - 悬停提示：“按住拖动到其他卡片可移动应用；单击可聚焦卡片”；拖拽时指针为移动形状。
  - 为满载高亮，`DeskSlot` 新增 `BoundCount`（`BuildSlots` 从 `CardConfig.BoundCount()` 填充）。
- `DeskController`：
  - 订阅 `_view.CardAppMoveRequested += OnCardAppMoveRequested`；处理器校验卡片索引，写 `CardDrag: request` 日志后调用 `MoveBoundApp(..., origin: "card-drag")`。
  - 拖拽与 + 选择器共用同一 `MoveBoundApp` / `CardAppMovePolicy`：容量 3、桌宠固定、原子移动、源顶部回退、空屏回收、窗口跟随都在同一路径，不存在第二套归属逻辑。
  - 日志：`CardDrag: begin key=... from=...`、`CardDrag: request key=... from=... to=... targetBound=...`、`MoveApp: key=... from=... to=... origin=card-drag ...`、`CardDrag: end ... dropped=...`。

## 二、卡片顶部按钮去重

### 审计结果

旧标题栏右侧共有 4 个按钮：

| 按钮 | 旧命中键 | 实际行为 |
|---|---|---|
| 卡片应用列表（≡） | `cardapps:{i}` | 打开仅含本卡已绑定应用的“卡片应用”选择器，点击切换顶部 |
| 切换应用（⇄） | `app:{i}` | 打开**完整 AppPickerWindow**（所有应用）；选择后走 `PlaceNewApp(..., allowMoveOwned:true)`，把应用放入/移入本卡并设为顶部 |
| 添加应用（+） | `add:{i}` | 打开**同一个完整 AppPickerWindow**；选择后走**同一个** `PlaceNewApp`，只是标题/副标题不同（`adding` 为 true） |
| 关闭（×） | `close:{i}` | 关闭当前置顶应用实例并清理对应绑定（多应用卡只关闭顶部，单应用卡随后回收空卡） |

**“切换应用”与“添加应用”功能重复**：两者都打开完整选择器、都允许从其他卡片移入、都作用于同一张目标卡片、都调用同一 `PlaceNewApp` 并设为顶部，仅 `adding` 标志影响标题与副标题。保留一个即可。

### 处理

- 移除标题栏的“切换应用”按钮及其命中区域、鼠标事件（`CardSwitchAppRequested`）和控制器 `OnCardSwitchApp`。
- 标题栏保留 **3 个按钮**：卡片应用列表（卡内已绑定应用快速切换）、+（添加/从其他卡片移入/完整搜索）、关闭（关闭当前应用）；并同步调整标题最大宽度和按钮命中坐标。
- “卡片应用列表”和“+”不是完全重复：前者只列本卡已绑定应用、用于最快切顶部；后者是全量目录，负责添加、移入与搜索（也可以选中本卡已有应用将其置顶，这是便捷重叠而非重复功能）。
- 全局切换应用热键 `Ctrl+Alt+F` 仍然保留，通过 `OpenSwitchAppPicker` 打开完整选择器；空卡片点击也仍打开完整选择器。移除的只是重复的标题栏按钮。

## 验证（1.3.4）

### 构建与规则测试

- Release 构建：0 警告、0 错误。
- 规则测试：**106/106 PASS**（拖拽复用既有 `MOVE-01..07` 策略，无新增纯策略；`HC-03` 再次通过）。
- ZIP 沙盒安装/卸载：`PKG-01..10 ALL PASS`。

### 真实鼠标拖拽（测试构建 pid 13656，配置先备份；使用鼠标输入序列 `DragAt`，非验证命令）

- **C2 → C3 移动微信**：从 C2 标题栏左侧图标（物理坐标约 910,134）拖到 C3 卡片中部（约 2122,780）。日志：
  - `19:11:39.132 CardDrag: begin key={…weixin…} from=1`
  - `19:11:39.561 CardDrag: request key={…weixin…} from=1 to=2 targetBound=1`
  - `19:11:39.633 MoveApp: key={…weixin…} from=1 to=2 origin=card-drag sourceTop=desktop-pet destinationTop={…weixin…}`
  - `19:11:39.670 ApplyConfig: handles=0x8A0572,missing,0x2B0ACA,0x6E0780,missing,missing`（微信窗口 0x2B0ACA 已在 C3 槽位）
  - `19:11:39.682 ApplyConfig: completed 应用已移动 elapsedMs=48 launched=[] waited=[]`
  - `19:11:39.697 ApplyConfig: activated slot=2 app={…weixin…} hwnd=0x2B0ACA`
  - 设置：C2 绑定变为 [msedge, desktop-pet]、top=desktop-pet；C3 绑定 [explorer, weixin]、top=weixin；窗口跟随到 C3。
- **C3 → C2 拖回**：从 C3 图标（约 1752,134）拖回 C2 中部（约 1280,780）：
  - `19:11:45.764 CardDrag: begin ... from=2`
  - `19:11:46.194 CardDrag: request ... from=2 to=1 targetBound=2`
  - `19:11:46.247 MoveApp: ... from=2 to=1 origin=card-drag sourceTop=microsoft.windows.explorer destinationTop={…weixin…}`
  - `19:11:46.285 ApplyConfig: completed 应用已移动 elapsedMs=37`
  - `19:11:46.304 ApplyConfig: activated slot=1 ... hwnd=0x2B0ACA`
  - 设置：C3 回到 [explorer]、top=explorer；C2 top=weixin。
- **拖到满载卡片被拒绝**：此时 C2 已有 3 个应用，拖动 C3 的 explorer 到 C2：
  - `19:11:52.863 CardDrag: begin key=microsoft.windows.explorer from=2`
  - `19:11:53.296 CardDrag: request key=microsoft.windows.explorer from=2 to=1 targetBound=3`
  - `19:11:53.296 MoveApp: rejected key=microsoft.windows.explorer from=2 to=1 origin=card-drag reason=目标卡片已满（最多 3 个应用）`
  - 操作前后设置完全相同（`unchanged=True`）。
- 测试完成后退出 CardDesk、恢复测试前备份配置；最终安装 1.3.4 后核对 C1=dsh（dsh、任务管理器），C2=weixin（msedge、weixin、desktop-pet；top=weixin），C3=explorer，C4=Doubao，C5/C6 空，CurrentPage=0、CurrentMode=custom、11 项默认热键、RunAsAdministrator=false。
- 标题栏截图确认仅剩 3 个按钮（列表、+、关闭）；最终版（pid 29520）截图同样确认。

> 说明：测试构建的 `CardDrag: end` 字段曾叫 `moved`，只表示命中落点，满载拒绝时也为 true，易误导；最终 1.3.4 已改为 `dropped`，实际成功与否以 `MoveApp` 日志和设置/窗口状态为准。

### 最终安装与发布链

- 发布包：`artifacts/CardDesk-1.3.4-win-x64.zip`，**14,614,829 字节**，SHA-256 `03E827E699025FDF41A0B012AEE7339CB8C3A0FC538CE1C3B5A8D77235F58B54`。
- 升级安装 1.3.4 成功：pid **29520**，普通权限，启动日志 `Main: CardDesk v1.3.4`；11 项热键注册成功。
- 负载 / 安装版 / `dist` 的 `CardDesk.dll` 哈希一致：`B8EDD3658DE5CEFBB79393487A8A21107213CD6EF7FE5A414F562714D350CF2C`。
- 健康检查：`tests\carddesk-health-check.ps1` **HC-01..12 ALL PASS**（含规则测试）。

## 说明与限制

- 拖拽仅支持当前页可见卡片之间的**当前顶部应用**；跨页或要移动非顶部绑定应用时，先用卡片应用列表切顶部/翻页，或使用目标卡片 + 选择器。
- 原生标题栏应用（无 CardDesk 自绘标题栏）没有可拖拽图标，使用 + 选择器移动。
- 没有实现拖拽悬停翻页；拖拽期间不切换页面。
- 移除“切换应用”标题栏按钮后，完整切换选择器仍由 `Ctrl+Alt+F` 全局热键、空卡片点击和卡片应用列表承担；功能没有丢失。
