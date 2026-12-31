# 09 交付、安装卸载与权限最小化

## 1. 发布包

`card-desktop\packaging\Build-Package.ps1` 读取 `CardDesk.csproj` 的 `<Version>`（当前 1.4.3），执行 `dotnet publish` 并组装出按用户分发的目录与 ZIP：

```
artifacts\CardDesk-1.4.3-win-x64\
  Install-CardDesk.ps1 / .cmd
  Uninstall-CardDesk.ps1 / .cmd
  INSTALL.txt
  app\
    CardDesk.exe / CardDesk.dll / CardDesk.deps.json / CardDesk.runtimeconfig.json
    NAudio*.dll、ZstdSharp.dll、System.Management.dll、runtimes\...
    pet-assets\clean\left|right|top|bottom.png
    VERSION.txt、SHA256SUMS.txt（19 个负载文件的 SHA-256）
artifacts\CardDesk-1.4.3-win-x64.zip
```

- 发布为 **框架依赖** 版本：目标机器需要 .NET 8 Desktop Runtime（当前开发机已安装，CI 使用 `actions/setup-dotnet` 提供）。本机只有引用包而没有离线运行时包，因此未在本轮生成自包含安装包。
- 打包只包含运行必需的负载，之前手工遗留的 EdgeGlide、deploy-test.txt 等旧文件会被清理掉（安装时 `robocopy /MIR` 镜像到安装目录）。
- 安装脚本在复制前逐个校验 `SHA256SUMS.txt`，缺少校验清单或任一文件不匹配都会拒绝安装。
- 打包脚本强制校验所有 `.ps1` 必须带 UTF-8 BOM（否则 Windows PowerShell 5.1 解析中文脚本会失败）；`CardDesk.csproj` 关闭了 `IncludeSourceRevisionInInformationalVersion`，因此仅文档/脚本提交后的重新打包不会改变二进制哈希，`HC-04` 可稳定比对安装版与 `dist`。

用法：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File card-desktop\packaging\Build-Package.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File card-desktop\packaging\Test-PackageInstall.ps1 -PackageDir artifacts\CardDesk-1.4.3-win-x64
powershell.exe -NoProfile -ExecutionPolicy Bypass -File card-desktop\packaging\Test-PackageInstall.ps1 -ZipPath artifacts\CardDesk-1.4.3-win-x64.zip
```

## 2. 安装器（Install-CardDesk.ps1 / .cmd）

- 默认安装到 `%LOCALAPPDATA%\Programs\CardDesk`；只写当前用户目录、HKCU 注册表与当前用户开始菜单，**不需要管理员权限**。
- 流程：
  1. 校验安装包负载（`SHA256SUMS.txt` 全量比对 + 必需文件与 `pet-assets\clean` 检查）。
  2. 规范化安装目录；如果目录已有文件但不像 CardDesk 安装目录（没有 CardDesk.exe/dll），拒绝覆盖。
  3. 若检测到**该安装目录下**正在运行的 CardDesk，通过命令文件发送 `exit` 并最多等待 25 秒正常退出（还原窗口/任务栏）；超时默认报错提示，可用 `-ForceStop` 强制结束。
  4. `robocopy /MIR` 把干净的 `app\` 镜像到安装目录（同时清掉旧版本残留文件），再复制卸载脚本并写入 `install-info.json`（版本、安装目录、时间、自启动状态）。
  5. 注册：开始菜单 `CardDesk.lnk`（如存在旧版 `车机桌面.lnk` 且指向本安装目录/可执行文件则合并删除）；`HKCU\...\Run\CardDesk`（已存在则更新为新路径，或显式 `-Autostart` 启用，`-NoAutostart` 移除）；`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\CardDesk`（DisplayName、DisplayVersion、Publisher、InstallLocation、DisplayIcon、UninstallString、QuietUninstallString、InstallDate、EstimatedSize、NoModify/NoRepair），因此出现在“设置 → 应用 → 已安装的应用”中。
  6. 默认启动 CardDesk（`-NoStart` 可跳过）。
- 参数：`-InstallDir`、`-NoStart`、`-Autostart`、`-NoAutostart`、`-ForceStop`、`-NoRegistry`（测试模式：跳过注册表与快捷方式）。
- 升级/重装不会修改 `%LOCALAPPDATA%\CardDesk` 内的设置、备份、消息历史与日志。

## 3. 卸载器（Uninstall-CardDesk.ps1 / .cmd）

- 由“应用和功能”的 UninstallString（`powershell.exe -NoProfile -ExecutionPolicy Bypass -File <安装目录>\Uninstall-CardDesk.ps1`）或安装目录里的 `Uninstall-CardDesk.cmd` 调用；未传 `-InstallDir` 时从脚本所在目录推断，再退回默认安装目录。
- 卸载步骤：
  1. 只筛选位于本安装目录下的 CardDesk 进程（`-NoRegistry` 测试模式严格按路径，不触碰其他实例）；已注册安装遇到 elevated/路径不可读实例时会回退到正在运行的 CardDesk 实例。
  2. 写入 `exit` 命令并等待最多 25 秒：正常路径会走统一退出事务，恢复所有被接管窗口与任务栏、删除 `recovery.json`。超时后强制结束进程。随后只要 `recovery.json` 与安装的 `CardDesk.exe` 同时存在（包括 CardDesk 已崩溃/强杀而根本不在运行、用户直接卸载的情况），在删除程序前运行 `CardDesk.exe --restore-recovery` 还原窗口与任务栏；若快照仍存在会明确警告。
  3. 仅当 `HKCU\...\Run\CardDesk` 指向本安装目录时才移除；仅当开始菜单 `CardDesk.lnk` 或旧 `车机桌面.lnk` 指向本安装目录时才移除；删除 HKCU 卸载登记。
  4. 默认保留 `%LOCALAPPDATA%\CardDesk`（设置、备份、消息历史、日志、自检报告），`-RemoveUserData` 才删除。
  5. 删除安装目录中的全部文件；若运行中的脚本/包装器短暂占用文件，会由分离的隐藏 PowerShell 进程在约 1.2 秒后完成目录清理。
- 限制：如果 CardDesk 是以管理员身份启动且当前卸载进程无权结束它，脚本会报错并提示先手动退出后再卸载；不会强行删除正在占用的文件。

## 4. 权限最小化

- `app.manifest` 的 `requestedExecutionLevel` 为 `asInvoker`；CI 中显式校验，禁止改成 `requireAdministrator`/`highestAvailable`。
- 安装、升级、卸载、自启动、开始菜单与卸载登记全部是**按用户**操作（LOCALAPPDATA/HKCU），实测在不提权的普通用户 shell 中完整通过。
- 需要管理员权限的唯一场景是用户显式开启“以管理员身份启动”（设置窗口内有明确说明，会弹 UAC），用于接管管理员权限窗口（如管理员任务管理器）；默认关闭，自检报告会显示 `管理员=否/是`。
- 后续若要让管理员模式只覆盖“接管高权限窗口”这一能力，可再拆分高权限 helper；当前模型已确保默认权限最小、提权仅按需且可撤销。

## 5. 数据、恢复与版本

- 版本号来自 `CardDesk.csproj` 的 `<Version>`（升级到 **1.4.3**（1.2.0 为首个带安装包的版本，1.3.0 增加可配置热键，1.3.1 调整应用目录滚轮速度，1.3.2 修复应用切换等待策略并在启动时保留用户置顶，1.3.3 支持在卡片之间移动应用，1.3.4 增加拖拽移动并精简重复的卡片顶部按钮，1.3.5 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置，1.4.0 增加微信语音提示/全界面明暗色/中英文，1.4.1 增加音频频谱融合识别，1.4.2 让语言与深浅色保存后立即生效，1.4.3 修复前台切到卡片内未显示应用并加入切屏/设置过渡动画）），启动日志输出 `Main: CardDesk v1.4.3`，自检报告显示 `版本: 1.4.3`，卸载登记的 `DisplayVersion` 为 1.4.3。
- 卸载/升级时正在运行的 CardDesk 会先正常退出；实测日志依次出现 `Controller: Exit` → `Taskbar restored` → `DeskWindow: Closed` → `Main: disposed`，`recovery.json` 被删除，任务栏恢复可见。窗口样式与位置由既有的 `WindowManager.RestoreEverything` 还原。
- 用户配置（`settings.json` 及备份、消息历史、日志）不受安装/升级/卸载影响（除非显式 `-RemoveUserData`）。
- 应用切换等待（1.3.2）：`ApplyConfigurationAsync` 只等待本次真正发起启动且尚未出现窗口的卡片（`LaunchWaitPolicy`，最长 15 秒），未启动/启动失败/桌宠/其他卡片的缺失窗口不再阻塞；同时修复启动时中央桌宠卡强制覆盖用户已选置顶应用（`PetCardMigrationPolicy`）。实测同一临时场景下切换已运行 Edge 从 15.16 秒降到约 39 毫秒，规则测试见 `APPLY-01..04`、`PET-12`，详细记录见 `tests/app-switch-latency-1.3.2.md`。

## 6. 持续集成

`.github/workflows/ci.yml`（windows-latest，push 到 main / PR / 手动触发）：

1. `actions/checkout@v4` + `actions/setup-dotnet@v4`（8.0.x）。
2. 校验 `app.manifest` 必须为 `asInvoker`，不得请求提权。
3. `dotnet build -c Release -warnaserror`（本机已验证 0 警告）。
4. 规则测试 `dotnet run --project tests/CardDeskRuleTests/... -c Release --no-restore`（121 项）。
5. `packaging/Build-Package.ps1` 生成发布目录与 ZIP，并把版本写入 `GITHUB_ENV`。
6. `packaging/Test-PackageInstall.ps1 -PackageDir ...` 安装器沙盒冒烟（不启动进程、不写注册表/快捷方式，不触碰真实用户数据）。
7. `actions/upload-artifact@v4` 上传 `CardDesk-<version>-win-x64.zip`。

说明：工作流尚未在 GitHub 托管 runner 上实际运行；本机已逐条执行了等价命令（含 `-warnaserror` 构建、规则测试、打包与 ZIP 沙盒测试）。首次推送后需在 GitHub Actions 页面确认一次实际执行结果。

## 7. 已知限制与后续

- 发布包为框架依赖（需要 .NET 8 Desktop Runtime）；未生成 MSI/Inno Setup 或自包含安装包。
- CI 不运行 UI/桌面自动化（CardDesk 会隐藏任务栏并接管窗口，不适合在无交互 runner 上启动）；运行时健康回归仍由本机的 `tests\carddesk-health-check.ps1` 完成。
- 管理员权限的 CardDesk 实例卸载需先手动退出（或在该权限级别运行卸载脚本）。
- 非主屏容器、混合 DPI 跨屏仍待第二台显示器实机验收（M3 遗留）。

## 8. 应用目录与选择器不会出现 CardDesk 自身

安装器注册开始菜单快捷方式后，`Get-StartApps` 会返回 `CardDesk`（AppID 为 `%LOCALAPPDATA%\Programs\CardDesk\CardDesk.exe`）。应用通过三层过滤确保自己不作为应用出现：

- `InstalledAppService.GetAll()`（应用目录与工作台的数据源）过滤 `AppCatalog.IsSelfApp`：名称等于 `CardDesk` / `车机桌面`，或 AppId / 快捷方式路径包含 `carddesk`。
- `AppCatalog.GetAllTargets()` 过滤 `IsSelfTarget`；应用选择器 `GetCardPickerTargets()` 还按可执行文件名与自身进程比对去重；`AppCatalog.Get("carddesk")` 等查询返回 null。
- `WindowManager.GetCandidates()` 排除 CardDesk 自身进程，因此最近应用/窗口接管不会把 CardDesk 自己当作候选。

实测（1.2.0/1.3.0/1.3.1/1.3.2/1.3.3/1.3.4/1.3.5/1.4.2）：启动日志 `AppCatalog: raw=124 filtered=123`；测试程序诊断 `--list-apps` 输出 123 项中 CardDesk/车机桌面匹配数为 0；`--list-targets` 输出 121 项中匹配数为 0；应用目录截图显示“共 123 个”，可见列表无 CardDesk。规则测试 SELF-01（InstalledAppInfo 过滤）与 SELF-02（ModeTarget 过滤及 `AppCatalog.Get` 拒绝 CardDesk 别名）覆盖该行为。

## 9. 应用在卡片之间移动（1.3.3–1.3.4）

- 入口：目标卡片右上角 **+** → “添加应用 · 卡片 N”；原本属于其他卡片的应用行现在可点击，并显示“从卡片 K 移入”。点击即把该应用从原卡片移动到目标卡片，并设为目标卡片的当前/顶部应用；如果其窗口正在运行，窗口跟随到目标卡片。
- 约束：目标卡已有 3 个应用时不允许再移入其他卡片应用（已在目标卡内的应用仍可切换为顶部）；桌宠（`desktop-pet`）固定在中央卡，不能移入其他卡片；一次移动是原子的，失败时原配置完全不变。
- 归属规则：移动完成后源卡片不再包含该应用；若移走的是源卡顶部，则源卡回退到剩余绑定列表的最后一个，若源卡已空则变回空闲卡（整页空时 `RemoveEmptyPages` 会回收空屏）。目标卡追加该绑定并设为顶部。
- 测试：规则测试 `MOVE-01..07` 覆盖源/目标顶部行为、满载拒绝、无效移动、桌宠固定、移空再移回与重复绑定修复。实机 1.3.3 测试构建把 Edge 从 C2 移到 C5（`ApplyConfig` 40ms，窗口 0x2C0EF8 跟到 C5），再移回 C2（38ms）；满载卡片与桌宠尝试均被拒绝。详细记录见 `tests/app-move-1.3.3.md`。
- 拖拽（1.3.4）：按住卡片标题栏左侧的当前应用图标，拖动超过约 8 DIP 进入拖拽（浮层标签跟随、目标卡片描边；目标满载时红色），松手在当前页另一张可见卡片上即调用同一 `MoveBoundApp(origin="card-drag")`。单击图标仍聚焦卡片，拖回源卡/拖出卡片/捕获丢失会取消；满载卡片会拒绝且配置不变。仅移动当前顶部应用，其他绑定应用先用卡片应用列表切顶部；桌宠不可拖；原生标题栏应用没有 CardDesk 标题栏，继续用 + 选择器；拖拽不支持跨页（先翻页或使用 + 选择器）。
- 卡片顶部按钮去重（1.3.4）：原“切换应用”和“添加应用”都打开同一个完整 `AppPickerWindow` 并走同一个 `PlaceNewApp`、都设置为顶部，仅标题/副标题不同，因此移除“切换应用”按钮及其事件/处理。保留 **卡片应用列表（≡，切换本卡已绑定应用）**、**+（添加/从其他卡片移入/完整搜索）**、**关闭（关闭当前应用并清理绑定）**；`Ctrl+Alt+F` 全局热键和空卡片点击仍打开完整选择器。
- 验证（1.3.4）：真实鼠标拖拽（`DragAt`，非验证命令）C2 微信→C3：`CardDrag begin/request` 后 `MoveApp origin=card-drag from=1 to=2`，窗口 0x2B0ACA 跟到 C3，`ApplyConfig completed elapsedMs=48`；拖回 C3→C2 `elapsedMs=37`；拖 C3 explorer 到已满的 C2 被拒绝（`reason=目标卡片已满（最多 3 个应用）`）且设置不变。标题栏截图确认仅剩 3 个按钮。最终安装 1.3.4（pid 29520，普通权限）通过 HC-01..12、PKG-01..10、规则测试 106/106。详见 `tests/drag-move-1.3.4.md`。

## 10. 桌宠在聚焦/展开视图的偷看位置（1.3.5）

- 现象与根因：卡片聚焦（展开）时 `RefreshPetVisualCore` 对所有非桌面视图直接早退，只把主窗口的 `PetPlacement.Visible` 设为 false，没有更新或隐藏独立的 `DesktopPetPeekWindow`，于是 C1/C3 聚焦后仍残留三栏时代的侧边偷看浮窗（旧位置、旧侧向图）。详情模式同样存在残留风险。
- 修复：`RefreshPetVisualCore` 现在只在 `detail` 模式隐藏桌宠并显式调用 `_petPeekWindow.HidePeek()`；`focus` 模式继续按单列全宽卡片计算布局。C1/C3 聚焦时 `SideForCard(0,1,false)` 返回 `Top`，偷看图显示在展开卡片顶部居中，使用与 C2 顶部偷看相同的 `top.png`；C2 顶部为桌宠时仍保留 Inside 居中陪伴。聚焦时清除 `_petWalkInProgress`，避免旧侧边离开动画位置。
- 测试：消除重复编号（启动迁移测试重命名为 `PET-12`），新增 `PET-13`（展开非桌宠卡→Top 顶部居中）、`PET-14`（展开桌宠卡→Inside 居中）；规则测试 108/108。
- 验证（1.3.5）：测试构建聚焦 C1 与 C3 后 `petstate` 均记录 `card=1 col=0 side=Top anim=False ... peek=Top`，截图确认桌宠显示在展开卡片顶部居中并使用顶部偷看图；最终安装 1.3.5（pid 17028，普通权限）通过 HC-01..12、PKG-01..10。详细记录见 `tests/pet-focus-peek-1.3.5.md`。

## 11. 微信音频频谱融合与全界面主题/本地化（1.4.1–1.4.2）

- 语音提醒（1.4.1 频谱融合）：`WeChatAudioSpectrum` 对微信音频帧计算低/中/高频带能量、谱质心/带宽、节奏和 33 维频谱指纹；`WeChatAudioDetector` 优先匹配固定新消息提示音指纹（命中即普通短消息），其余必须有持续宽带/节奏或通话提示音候选才升级为语音提示，纯中频人声不再按时长误判。`WeChatAudioCaptureService` 默认设备回环采集仅在微信会话 Active 时送入分析（Windows 10 20348+ 计划使用进程树回采），音频只在内存分析不落盘。语音开始显示持久 Toast，会话结束或微信回到前台关闭；短音仍走原短暂“微信有新消息”Toast。该识别仍是音频启发式，不连接微信私有接口，未实际拨打/接听微信通话校准；详细记录见 `tests/wechat-audio-spectrum-1.4.1.md`。
- 主题/语言：`SettingsWindow` 的“外观与语言”保存 `Theme=dark|light` 与 `Language=zh-CN|en-US`，`Program.Main` 在窗口创建前加载，重启 CardDesk 生效。`UiTheme` 统一映射自绘界面、对话框、Toast、托盘、遮罩、HUD 和托管窗口标题栏颜色；`Localization` 覆盖 CardDesk 自有文案、动态计数、状态提示与错误文本。开始菜单应用名、系统托盘项文本等 Windows/第三方应用提供的名称保留原文。
- 验证：Release 0 警告、规则测试 121/121、HC-01..12 ALL PASS、ZIP 沙盒 PKG-01..10 ALL PASS；浅色/English 和深色/中文均已截图检查；1.4.2 额外验证同一 CardDesk 进程内“保存并应用”立即切换（包括设置窗口保持打开时），Edge/微信进程数量未变化、未重启用户应用。最终 1.4.2 发布包与哈希见 `tests/instant-ui-1.4.2.md`，安装后通过 PKG-01..10 与 HC-01..12。

## 12. 语言与深浅色立即切换（1.4.2）

- 保存“外观与语言”后，`UiTheme.ChangeMode`、`Loc.SetLanguage`、已打开窗口的语言刷新和已托管原生标题栏刷新在同一进程内完成；主界面整体重绘，不重启或关闭任何用户应用。
- 验证：在同一测试进程内通过设置 UI 真实点击深色中文→浅色 English→深色中文，`uiinfo` 颜色值随之变化，Edge 进程数与微信进程数在切换前后一致；设置窗口保持打开时热切换也能立即恢复正确文字和背景。详细记录见 `tests/instant-ui-1.4.2.md`。

## 13. 前台应用切回卡片与过渡动画（1.4.3）

- 根因：`UpdateSelectedCardFromForeground` 只按进程匹配当前 `_managed` 窗口，且要求该卡片已在 `VisibleCardIndices` 中；它只改高亮，不会把同卡绑定但未显示的应用窗口拉回卡片，也不会跨页跟随。`WindowManager.ApplyCustomChrome` 还会把窗口改成 `WS_POPUP`，后台停放的绑定窗口留在屏幕外，因此切换时用户看不到它。
- 修复：新增 `ForegroundCardSwitchPolicy.FindHomeSlot`，仅按卡片的 `BoundApps` 和 `ApplicationWindowResolver.Score` 把真实前台 HWND 归属到卡片；`TryActivateBoundAppForForeground` 在顶层应用不同或窗口实例不同时设置 `_preferredInstanceHandle`，把目标实例交给 `ApplyConfigurationAsync` 拉回所属卡片、停放旧窗口、切页并高亮。当前卡片的已显示窗口走原高亮路径；已在当前卡片的其它屏幕/布局隐藏时走 `SelectCard` 翻页。启动时已在前台的应用先忽略，直到前台真正变化，避免改写保存的顶层应用/页面。
- 动画：切屏在 `DeskController` 用 190ms 三次缓出、30 DIP 水平位移同时移动新页原生窗口和 `DeskView` 自绘卡片/圆角遮罩；前进从右、后退从左。`SettingsWindow` 打开在首帧渲染后淡入+0.985→1 缩放+12→0 DIP 位移，关闭淡出+缩小后真正 `Close`，失焦自动关闭也走同一关闭动画；保存/取消/命令关闭的 `Closed` 语义不变。
- 验证：Release 0 警告、规则测试 126/126（新增 `FG-01..05`）；真实测试中 C3 选中后把屏幕外微信窗口（0x790B0C，原 -21376）切到前台，日志 `ForegroundApp ... topChanged=True ... pull-to-card`，窗口进入 C1 区域 21,66,563,972，C1 顶层变微信且自检高亮 C1；跨屏配置下切到 C4 的微信，`ForegroundApp ... managed-slot=4 page-switch`、`Page: 屏幕二 ... selected=3`，自检高亮 C4、页面 CurrentPage=1，窗口进入 C4 全宽卡片。切屏日志在前进/后退均出现 `PageSlide: start` 与 `PageSlide: complete`；设置打开/失焦关闭日志出现 `open/close animation start/complete` 且窗口正确关闭。测试后已恢复用户原始三卡配置和设置哈希 `CEB9AED46B4536462E5D4F8B405862393E8D31D56ECBF169D6B7449C875FFC78`。详细记录见 `tests/foreground-card-switch-1.4.3.md`。
