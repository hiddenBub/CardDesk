# 里程碑 4（第一批）：消息中心完善 — 历史持久化与按来源静音

## 消息历史持久化
- 新增 `MessageStore`：消息中心历史保存为 `%LOCALAPPDATA%\CardDesk\messages.json`（UTF-8 JSON，写入先落 `.tmp` 再原子替换）。
- 历史统一规范化：按时间倒序、去除空文本、修剪来源与正文、最多保留 200 条（`MessageStore.MaxMessages`）；损坏或无法解析的文件只写 WARN 日志并回退为空历史，不影响主程序启动。
- 触发保存的路径：新消息到达、微信声音提醒的合并消息、清空消息、按应用清除消息、消息中心点击消息后清除对应来源、进程启动加载。
- 启动时（`DeskController` 构造阶段）加载历史并回填消息计数与顶栏最新消息（取最近一条非静音消息）；历史加载不会恢复旧的“未读”角标。
- 清空消息后仍会写入空数组，保证磁盘与界面一致。

## 按来源静音（免打扰）
- `DeskSettings.MutedMessageSources`：消息来源名列表，大小写不敏感、去除两端空白、去重、最多 64 项，支持末尾 `*` 前缀通配（例如 `qq*`）；随设置一起原子保存与备份。
- 静音只影响提醒，不丢历史：`AddMessage` 命中静音来源时，消息仍写入消息中心并标记 `Muted=true`，但不弹出提示、不增加未读数、不替换顶栏“最新消息”；日志追加 `(muted)` 便于核对。
- 微信声音提醒路径（`RegisterWeChatAudioAlert`）在来源静音时不再弹出右下角提示；提示队列在出队时会再次检查静音，避免静音切换后仍弹出排队中的提示。
- 设置窗口新增“消息与免打扰”区域：逗号/空格/分号分隔的来源输入框与说明，支持“恢复默认”清空，保存后立即生效。
- 消息中心每条消息标题行新增“静音 / 取消静音”按钮（悬停提示会说明静音语义），点击后立即持久化到设置并刷新界面；通配规则命中时取消静音会移除对应通配项。
- 控制命令：`mute:微信, qq*` 即时更新并持久化，`mute:` 清空静音来源。

## 消息中心界面
- 顶部计数补充静音统计，例如“共 4 条消息（其中 1 条为静音到达）”。
- 静音到达的消息在来源与时间后显示“· 静音到达”标记；历史记录保留到达时的静音状态，即使之后取消静音也不会改写历史。
- 原有“清空消息”“打开对应应用并清除该来源消息”的行为保持不变，并在清除后同步写盘。

## 自检与自动化回归
- 自检报告新增一行：`消息中心: 共 N 条 未读=K 静音消息=M 静音来源=...`，便于排障时核对提示与静音状态。
- `tests/carddesk-health-check.ps1` 新增 `HC-12` 校验自检报告包含消息中心字段。
- 规则测试新增 `MSG-01..06`：历史规范化与截断、磁盘往返（含 `Muted` 标记）、损坏文件回退、静音匹配（大小写/空白/前缀通配）、设置规范化与深拷贝；`OPS-01` 扩展校验消息中心自检字段与未读数。
- 规则测试中的持久化往返使用测试程序输出目录下的临时文件并在用例内清理，不依赖共享临时目录权限。

## 验证
- 构建 0 警告 0 错误；规则测试 69/69 通过。
- 实机发送 `message:测试应用|第一条测试消息`、`message:微信|微信新消息`：`messages.json` 生成两条记录（`Muted=false`），自检显示 `共 2 条 未读=2`。
- 实机 `mute:微信` 后发送微信与 QQ 各一条：微信消息记录 `Muted=true`、日志带 `(muted)`，未读仅由 QQ 消息从 2 增至 3；自检 `共 4 条 未读=3 静音消息=1 静音来源=微信`。
- 消息中心截图确认：计数带静音统计、静音到达标记、每行“静音/取消静音”按钮；鼠标点击“取消静音”后设置为空，点击 QQ 行“静音”后设置为 `[qq]`，底部状态提示与按钮文案同步刷新。
- 退出并重新启动 CardDesk：日志 `MessageStore: loaded 4 messages`，自检显示 `共 4 条 未读=0 静音消息=1 静音来源=qq`，历史跨进程保留。
- 设置窗口滚动截图确认“消息与免打扰”输入区及说明可见。
- 测试后已执行 `clearmessages` 与 `mute:` 并删除测试生成的空历史文件，用户设置恢复为静音来源为空、排除进程为空、非管理员启动、卡片绑定不变。
- 完整健康回归脚本 `HC-01..12` 全部 PASS；部署哈希 `2A5701AB6BF57F108231210183C9C9BF61936635E98BF06F25169008363A7102`。

## 说明与限制
- 微信声音提醒的静音分支复用同一 `AddMessage`/静音匹配逻辑；本机测试时微信未运行且没有新的声音事件，该分支未做现场触发验证。
- 消息历史只保存在本机，不含窗口内容采集与远端上传。

## 第二批：桌宠 provider 化（自定义素材与偷看图目录）

### 数据与解析
- `DeskSettings.PetAssetDirectory`（状态图素材目录）与 `DeskSettings.PetPeekDirectory`（偷看图目录）：可空字符串，Normalize 去除两端空白，Clone 深拷贝，随 settings.json 原子保存/备份。
- 新增 `PetProviders`：
  - `BuildAssetRoots`：配置目录优先，其后依次为本机 whale-girl 素材、内置 pet-assets；路径规范化去重。
  - `BuildPeekRoots`：配置了目录时只使用该目录；未配置时使用内置 clean 与用户 Downloads\desktoppet。
  - `IsUsableAssetRoot` 要求目录存在且含 idle.png；`IsUsablePeekRoot` 要求目录存在且至少有一张 left/right/top/bottom.png。

### 桌宠服务
- `DesktopPetService.Reload(customAssets, customPeeks)` 先清空偷看图缓存再重新加载状态图与偷看图；移除了原先只在首次加载生效的 `LoadCustomPeeks` 累积路径，素材切换可以即时生效。
- 状态图先加载到临时字典，确认包含 idle 后再整体替换，避免读取失败留下半套素材；自定义素材目录无效时写 WARN 并回退到默认链。
- `SourceLabel` 反映实际来源：`自定义素材` / `本机 whale-girl` / `内置素材` / `内置回退`，加载到偷看图时追加 ` + 自定义偷看图`。
- `DeskController.InitializeDesktopPet` 按设置中的两个目录加载；设置窗口保存后调用 `ApplyPetProviderSettings` 立即重载并刷新偷看浮窗/卡片视觉。
- 新增命令 `petassets:<目录>` 与 `petpeeks:<目录>`（空值恢复自动），与设置保存共用同一重载逻辑，便于自动化与排障；日志输出 `PetProvider: assets=... peeks=... source=... available=...`。
- 自检报告“桌宠”行在配置了自定义目录时附带 `素材目录=...`、`偷看图目录=...`。

### 设置窗口
- 新增“桌面宠物”区域：桌宠素材目录、偷看图片目录两个输入框，各带“选择…”（WPF OpenFolderDialog）与“清除”按钮及说明；“恢复默认”会清空两个目录；保存后立即生效。

### 验证
- 构建 0 警告 0 错误；规则测试 74/74 通过（新增 PETPROV-01..05：目录优先级、可用性判定、偷看图目录替换默认链、设置规范化与深拷贝）。
- 实机启动日志：`DesktopPet: initialized source=本机 whale-girl + 自定义偷看图 available=True assets=(auto) peeks=(auto)`。
- 实机将临时复制的 15 张 whale-girl 状态图与 4 张 clean 偷看图分别通过 `petassets:` / `petpeeks:` 指定：日志 `PetProvider: ... source=自定义素材 + 自定义偷看图 available=True`，自检显示两个自定义目录，settings.json 记录两目录路径，随后清除均恢复为空。
- 无效目录测试（不存在的 `C:\carddesk-nonexistent-dir`）：分别输出 WARN `自定义素材目录不可用，回退默认` / `自定义偷看图目录不可用，回退默认`，宠物仍 `available=True`；清空命令后 `source` 回到 `本机 whale-girl + 自定义偷看图`。
- 可视化验证：把临时偷看图整体叠加半透明品红色后设为 `petpeeks`，截图显示 C2 卡片左上角的偷看图变为品红色，证明自定义图片确实被渲染；随后清除并删除临时目录。
- 设置窗口滚动截图确认“桌面宠物”区域的两个目录输入框、“选择…/清除”按钮与说明可见。
- 完整健康回归 `HC-01..12` 全部 PASS；部署哈希 `414E339FC96E862EEBFEA5A93DE2EE04AAF6E9CAD10A05F1AAA8C4610A15563F`。

### 说明与限制
- 状态图沿用内置 whale-girl 素材约定（PNG 状态表按宽度/256 计算帧数，至少需要 idle.png），自定义素材需提供同规格文件。
- 文件夹选择对话框未做自动化点击，但其保存路径与命令入口共用同一 `ApplyPetProviderSettings` 重载逻辑并已实机验证。

## 第三批：可自定义情景模式（并修复桌宠多帧绘制）

### 数据与校验
- 新增 `CustomScenarioMode { Id, Label, AppKeys }`，`DeskSettings.CustomModes` 随设置保存/备份；Clone 深拷贝。
- `CustomScenarioModes.Normalize`：最多 2 个；名称 trim 后 1–6 个字（超出截断）；应用 key 去空白、小写、去重且需 3 个不同可解析应用；`default/programming/copywriting/custom` 为保留 id，非法或重复 id 重新生成 `custom-xxxxxxxx`。
- `DeskSettings.Normalize` 的当前情景校验同时覆盖内置情景与自定义情景：要求三张卡各自只绑定一个应用且顺序/应用与情景一致，否则回退为 `custom`；删除正在使用的自定义情景后同样回退 `custom`。
- `ScenarioModes` 保留内置 `BuiltIn`；`All` 变为“内置 + 已注册自定义”，提供 `SetCustomModes` 与 `GetBuiltIn`；`CustomScenarioModes.Resolve` 通过 `AppCatalog` 解析出真实 `ModeTarget`（网格图标、应用标签说明）。

### 控制器与命令
- 控制器构造加载设置后、设置保存后都会 `SyncScenarioModes`，把自定义情景注册到底栏与长期循环。
- `ApplyMode`、长期循环、`GetModeLabel` 统一从 `ScenarioModes.All` 读取，因此自定义情景可像内置情景一样点击切换和参与循环。
- 自动化命令：`addmode:<名称>`（捕获当前前三张卡片的活动应用创建情景）、`delmode:<id|名称>`、`modes`（日志列出全部情景与 active）；日志记录 `ScenarioModes: added/removed/custom`。

### 设置界面与底栏
- 设置窗口新增“自定义情景模式”区：名称输入框、“添加当前桌面”按钮（校验三张卡片都已绑定不同应用、重名、最多 2 个）、已保存情景列表（名称 + 应用标签 + 删除按钮）和状态提示；“恢复默认”会清空草稿里的自定义情景；保存后立即生效。
- 底栏情景按钮宽度自适应：`max(94, 40 + 标签宽度 + 14)`，快捷启动/最近应用 dock 的起点与按钮列表使用同一套宽度计算，5 个按钮时仍能正常排版；标签被截断时使用省略号。

### 桌宠多帧绘制修复（测试中发现）
- `DesktopPetService.DrawSprite` 原先计算了当前帧的 `source` 矩形却调用 `DrawImage(sheet.Bitmap, target)` 绘制整张精灵表，导致多帧状态（如 idle/walk）在桌宠卡内显示为并排多个小人。
- 现在加载时为每个状态预裁剪并冻结 `CroppedBitmap[] FrameImages`，`DrawSprite` 与 `FrameImage` 都绘制/返回当前帧，动画按既有帧循环切换；素材重载时一并重建。

### 验证
- 构建 0 警告 0 错误；规则测试 82/82 通过（新增 CUSTMODE-01..08：归一化、当前模式匹配/回退、深拷贝、保留 id 重生成、标签截断与数量上限、解析目标与注册表复位）。
- 实机新增 6 字情景 `addmode:我的六字情景`：日志 `ScenarioModes: added id=custom-24c9936e ... apps=dsh,desktop-pet,microsoft.windows.explorer`；底栏出现加宽的“我的六字情景”按钮（截图确认）。
- 鼠标点击该按钮：日志 `ApplyConfig: begin cards=3 mode=custom-24c9936e` → `completed 已切换到我的六字情景模式`，按钮橙色高亮、底部状态提示正确，settings.json `CurrentMode=custom-24c9936e`。
- 设置窗口界面实测：截图确认“自定义情景模式”区域与已保存条目；在名称框键入 `studio` 并点击“添加当前桌面”，列表新增条目及状态提示；点击“保存并应用”后 `Settings: dialog closed accepted=True`，settings.json 含两个自定义情景，底栏显示 5 个情景按钮且快捷 dock 排版正常。
- 通过设置界面删除当前激活的自定义情景并保存：`accepted=True`，settings.json 只保留另一个情景且 `CurrentMode` 回退为 `custom`。
- 上限测试：已有 2 个自定义情景时执行 `addmode:第三个`，数量仍为 2、无新增日志。
- 重启 CardDesk：启动日志出现 `ScenarioModes: custom=...`（两个情景恢复），底栏保留自定义按钮；重启后自定义情景仍处于激活高亮状态。
- 桌宠帧修复：执行 `selectcard:1` 选中桌宠卡后截图为单个鲸鱼娘当前帧（修复前同状态为 3 个并排小人）；偷看浮窗仍正常。
- 测试全程先备份 settings.json，结束后退出 CardDesk、恢复备份并重启：底栏回到 3 个内置情景、卡片绑定堆栈（C1=dsh+C2/C3 原始多应用）恢复、`CurrentMode=custom`、`CustomModes` 为空、非管理员与其它自定义项均为原值。
- 完整健康回归 `HC-01..12` 全部 PASS；部署哈希 `7CE53E6DCE4825FFABE0297A84E316818D2A5B2B88108BE24D7D7E7E7EED36DF`。

### 说明与限制
- 与内置情景一致，切换情景会把三张卡片各自设为单一应用（不保留原卡片应用堆栈）；自定义情景保存的是当前前三张卡片的活动应用，不保存应用堆栈与分页信息。
- 长期循环通过 `ScenarioModes.All` 已包含自定义情景，但本轮未实际等待一个轮换周期触发；建议后续在自动化回归中覆盖。
