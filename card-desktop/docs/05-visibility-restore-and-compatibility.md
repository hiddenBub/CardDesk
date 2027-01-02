# 05 可见性、恢复、合成窗口与兼容性

## 1. 三种“暂时不显示”在源码中的不同处理

### A. ApplyConfig 切换掉的活动窗口 → `Detach(minimize:true)`

`ApplyConfigurationAsync` 对不在本次 `handles` 的旧 `_managed`：

1. `_windows.Detach(managed, minimize:true)`：`Restore(original style/exstyle/framechanged/placement)` → `ShowWindow(SW_MINIMIZE)` → `ShowWindow(SW_HIDE)`。
2. `_backgroundMinimized.Add(handle)`；`_managed.Remove(managed)`。
3. 后续该应用仍可从最近 dock 经 resolver 在 `GetCandidates(true)` 中作为 hidden background 被找到，再由 ApplyConfig attach/restore。

它保留进程但失去 `_managed` 的逐 Tick metadata；绑定归属可能仍存在（新模型）或已不在任何卡（旧测试命令/模式替换残留）。**没有关闭确认**。

> **R39（1.4.7）切应用改为暖停放**：普通卡片内切应用时，旧应用不再立即 `ParkOffscreen`，而是留在当前卡片原位、被新应用遮挡（`_warmParked` + `_warmParkBodies` + `_backgroundParked`）；切回时直接 `reuse-parked` 复用已附加窗口，避免 Chromium/WebView2 离屏或重新 Attach 样式后恢复白屏重载。`SynchronizeWarmParkedWindows` 按卡片在布局中的 DIP 区域判断暖停放是否仍对应当前槽位（窗口外框含各外壳不同的隐形内边距，不能用外框比较），focus/detail/翻页/分栏等使卡片区域变化时仍冷停放。详见 [tests/flash-fix-1.4.7.md](../tests/flash-fix-1.4.7.md)。

### B. 视图不可见（focus/detail/单屏/两屏只看部分卡）→ `_viewHidden`

`ApplyViewVisibility` 是每 Tick 都执行的状态协调器：

- 依据当前 `viewMode` 和 `_state.VisibleCardIndices` 计算 `visibleHandles`。
- 对在管窗口可见集合命中：若原在 `_viewHidden`，移除并 `_windows.Unpark(managed)`。
- 否则 `!Native.IsIconic` 时执行 `_windows.ParkOffscreen(managed)`，加入 `_viewHidden`，`managed.IsMinimized=true`。
- 当前源码（R19 实验）`ParkOffscreen` 将窗口移到 `(-32000 - slot*64, -32000)`，保持 restored/visible 状态但位于桌面之外，用 `SWP_NOSIZE|NOZORDER|NOACTIVATE|SWP_NOSENDCHANGING`。`Unpark` 必要时 restore/show，把真实位置交给紧随的 `RepositionAll`。
- **R33 停靠窗口与关闭事务**：上述停靠窗口的 `IsWindowVisible` 仍为 true。工作台删除事务的 `anyVisible` 现在额外排除 `_viewHidden`，因此位于屏幕外的停靠窗不会被误判为“用户可见的保存/确认窗口”而阻止 8 秒宽限后的强制结束；真实 Clash Verge 的删除尚未重新实机验证（见测试记录），记事本停放后从工作台删除已实测成功。
- **R34 已有隐藏实例复用**：默认单实例守卫的 `ApplyConfigurationAsync` 会用 `includeUntrackedHidden:true` 查找已有隐藏实例并回退到 `ApplyConfig: existing hidden ... -> reveal`，随后对 Attach 的隐藏窗口执行 `Unpark`；`FocusOrLaunchApp` 也把未跟踪隐藏窗口纳入候选。这样隐藏/托盘中的已有实例不会被再次启动；实际记事本左键/右键与 C6 重复别名启动跳过已验证，普通窗口隐藏回退的完整应用矩阵仍未逐类验收。
- **R35 未处理窗口与主窗优先级**：`ApplyConfigurationAsync` 的未处理窗口隐藏循环改用 `GetCandidates(includeMinimized:true)`，对可见但已最小化的窗口也执行 `MinimizeWindow`/隐藏并写 `ApplyConfig: hide-unhandled`，避免旧微信窗口在卡片顶部残留；Resolver `FindBest` 同分时先比较 `TieRank`（标题匹配目标标签/进程名）再比较非最小化，微信 `Weixin` 主窗优先于 `Photos and Videos` 辅助窗；`GetAppDisplayInstanceHandles` 对高置信主窗只保留主窗用于工作台计数/左键循环，删除仍用完整 `GetAppInstanceHandles` 集合。
- **R36 外部关闭与启动范围**：`ApplyConfigurationAsync(..., launchSlot)` 的 `LaunchAllSlots=-2` 仅用于启动/模式切换，`LaunchNoSlots=-1` 用于删除后的自动切换，具体槽位用于新增应用/切换顶部/点击等待卡片/实例接管；普通切换不再对其它缺失目标调用 `TryLaunch`，因此应用自行退出后绑定保留但不会因切换其他卡片被自动重启。R35/R36 实测 Notepad 外部 Alt+F4 关闭后点击 Clash 切换，Notepad 保持 0 个；点击等待中的 C1 卡片才按明确意图重新启动。
- **R38 应用切换后台窗口改为停靠**：普通应用切换不再对旧托管窗口 `Detach`（Restore 原样式/位置 + 最小化 + 隐藏），改为 `ParkOffscreen` 保留合成表面；`TrackAndPark` 对已绑定但非当前顶部的 visible/iconic/hidden 窗口记录原始位置后把 `rcNormalPosition` 移出屏幕并用 `SW_SHOWNOACTIVATE` 在屏幕外恢复渲染，避免 Chromium/Tauri 切回时黑屏重建与首次恢复原位置闪窗。`ApplyConfig` 先定位新窗口再停靠旧窗口；退出 `RestoreEverything` 恢复 `_backgroundParked` 的原位置/样式，`anyVisible` 排除停靠窗口。实测 Clash↔Edge 双向切换帧无黑屏/空卡片/原位置闪窗，细节见 [测试记录](../tests/test-results.md) R38。

这是 `[实现]` 但 **`[未验收]`**：R19 的临时实机记录显示旧的隐藏方案会让合成窗口恢复为空白/浅蓝伪影，新离屏方案尚未完成全量验证；页面卡隐藏时普通 Win32 窗口也满足“可见但离屏”，候选枚举、Alt+Tab、任务栏缩略图、截图采集和 smoke helper 都可能把它们当可见窗口。

### C. 用户点 CardDesk 卡头最小化 / 后台最小化

- `OnWindowControl(...Minimize)` → `WindowManager.MinimizeWindow(handle)`：非 iconic 先 SW_MINIMIZE，再若 visible SW_HIDE；不把记录迁去 `_viewHidden` 或 `_backgroundMinimized`（它仍是 `_managed`，`RefreshManagedMetadata` 后 `IsMinimized` 可能更新导致 UI 显示“已最小化/点击恢复”占位）。
- `UpdateVisibleLayout/ApplyViewVisibility` 后续看到一个 `_managed` 但 IsIconic：else 分支 `else if (!Native.IsIconic)` 不重复 park；窗口保持隐藏/最小化。
- 从最近应用重新激活：`Activate` 对 IsIconic || !IsVisible || cloaked 做 SW_RESTORE+SW_SHOW；但还要先有 SelectCard/bound 调度。

## 2. 合成窗口恢复问题与已做/未做

实机历史观察（测试日志/本次会话）：

- 对 Chromium/Tauri/控制台做 `SW_HIDE` 后再恢复，可能只恢复外框或空白浅蓝/浅色表面，内容不重绘或错位；在 0ms guard 再次 Reposition/Redraw、单独 `RedrawWindow`、`DwmFlush`、Hide/Show 等临时手段不当时不能根治。
- ConsoleWindowClass 强制风格改成 borderless 后与 ConPTY/PSReadLine 混用小窗/聚焦会光标位置错乱、文字溢出/纵向错位；不能靠反复调整 crop strip 解决。
- 本地未跟踪 `terminal-host/` 尝试自建 ConPTY+终端控件，未完成已暂停，**没有进入仓库/安装包**。

现有源码的缓解：

- `WindowManager.MinimizeWindow` 统一最小化后 SW_HIDE，防 DWM 最小化缩略伪影。
- R19 代码将视图隐藏改 `ParkOffscreen/Unpark`；并在 `RestoreEverything` 对曾隐藏的 `_managed` 先 Restore 再 SW_SHOW，对后台集合 SW_RESTORE。
- `Restore` 对 `HasCropRegion` 清 region；CustomChrome 恢复 OriginalStyle/OriginalExStyle + framechanged；DarkTitlebar 恢复；SetWindowPlacement 原始 placement；原 SW_MAXIMIZE 则先 SW_RESTORE 再 SW_MAXIMIZE。
- `Activate` 增加 AttachThreadInput 合作（Native.ActivateWindow）、BringWindowToTop、必要时 restore/show；用于最近应用真正置前。

未完成：

- 对每类合成器（Edge/Electron、Clash/Tauri WebView2、Qt、Console、经典 WinForms）的系统截图回归；空白/错位都是可见回归，不能以 IsWindowVisible=true 当恢复成功。
- 离屏停放不参与 DWM 可见性，无法从 `IsWindowVisible` 判断用户是否看得到；需统一状态字段 + 按屏幕坐标/矩形验证。还要确保切到另一页/聚焦返回后位置恢复，不遗留 window guard 误操作。
- 恢复后焦点、z-order、原最大化/最小化/位置、多显示器 DPI、虚拟桌面归属没有全量验收。

## 3. 句柄匹配、枚举和身份边界

`WindowManager.GetCandidates` 限定的可见窗口：

- 必须有非空标题、非自身进程、非 owner 窗、无 `WS_EX_TOOLWINDOW/NOACTIVATE/TRANSPARENT`、非 cloaked、类/进程不在排除表；非最小化下 >=280×180。
- 仅 `_backgroundMinimized` 允许隐藏候选；`_viewHidden` 中若采用旧 Hide 方式则一般不在候选（用 ParkOffscreen 后 visible 但离屏仍可能入选）。
- Resolver 评分确定但仅对候选；同一应用多窗时只选最佳一个，`AdoptPendingTargets`/`LaunchCandidates` 仅补启动后的新窗，无法表达“一实例多窗”。不支持的二级窗、对话框、拖盘所有者不在卡片内。
- PID 复用：`IsAlive` 检查句柄有效且当前 PID 等于 attach 时 PID，但仅 PID 不足以防同 PID 多窗口/后续复用（long-running handle reuse少）；新架构应加进程创建时间/句柄窗口代号。

特殊兼容性：

- UWP `ApplicationFrameWindow`：共享宿主、AUMID 通过 `SHGetPropertyStoreForWindow` 读取；无 AUMID 直接拒配避免误配其他 UWP。Capability不可能用普通样式改写；需原生宿主内嵌/显式兼容。
- 高权限/不同位数应用受 UIPI/架构限制，`SetWindowLongPtr`/hook 可能失败；FancyZones 官方也明确 elevated apps 需提升权限才可管理，可作为风险旁证。
- 自定义 chrome 高度不是所有应用一致；不可假定统一42 DIP。

## 4. 恢复与崩溃安全

当前 `_originalStates` 只在内存，`Forget` 立即删；`Exit` 正常能恢复它仍持有的；EmergencyRestore 只在能处理异常时 best-effort。以下情况无完整闭环：

- CardDesk 崩溃/被结束/系统重启：原 caption/位置/隐藏/任务栏状态可能残留；没有 journal 可重放。
- 应用拒绝退出但仍被 `Forget`：无原样式/位置可恢复；如果还被 Hide，会成为“卡外幽灵”。
- 后台最小化集合只有句柄；应用自行退出后残留句柄靠无效检查淘汰，可能留下错误绑定/最近项。
- 聚焦恢复合成窗口的空白/内容丢失不是单纯位置问题，需要内容级重绘或隔离宿主；文档不把旧 R18临时修复当验收。

## 5. 源码、安装版与测试证据漂移

审计时：

- Git 干净：`main == origin/main == cff1c6c`，源码目录 102 文件已上传。
- **初始审计时**，`dist/CardDesk.dll` 与安装 DLL hash相同，时间 `2026-12-27 03:39:08`；`WindowManager.cs` 修改 `04:26:47`、`DeskController.cs` 修改 `04:27:04`，因此当时安装版落后于源码。**R27 最终重新发布后**，安装版与 `dist` SHA256 均为 `552DEB3DC5990236D6A7AA6EDE620CB5DE697747BB564B80527A53CC00698F38`，已包含工作台纯图标（42×42 tile、30×30 真实图标、无名称文本）、更名与卡片头部关闭语义，以及此前全部修复。
- 然而“已部署同一构建”不等于“全部行为已验收”：R20–R27 验证了最近应用/工作台删除、关闭确认/自动摘除、长按2秒编辑态、随机独立相位、VS Code 身份修复、Git Bash/mintty 接管、经典 Win32/Notepad/CabinetWClass 自定义卡片头部及恢复、UWP Calculator 裁剪头部及恢复、应用目录落卡、百度网盘主窗口替换、豆包删除后卡片收起、工作台纯大图标显示、卡片关闭单/多应用语义，规则测试 45 项通过；Windows Terminal 原生例外、全类应用的隐藏恢复像素级矩阵、崩溃恢复矩阵仍未完成。离屏停放/Console等仍应按 `[未验收]` 风险跟踪。
- **R28 应用目录点击加固后**，安装版与 `dist` SHA256 均为 `3DAF9495C6C65A66D57D3341265F403EFB9881340D28A06ACBAF7C2B8C3F31DA`；R20–R28 实测包括目录按钮悬停提示后点击、点 X 关闭后重新点击、目录内记事本条目点击并落卡；规则测试 45 项通过。
- **R29 应用接管检查后**，安装版与 `dist` SHA256 均为 `C96A1E420E069B2DC75F5D8F48F5ED3E3804F5CD06C10D3278BFBE38A51F82C5`；新增 `adoptcheck` 命令与 `tests/carddesk-adopt-check.ps1`，实测 Notepad 静态 key、已安装 AppId、已绑定应用复检和 `NOT_FOUND`，规则测试 45 项通过。
- **R30 全量静态审计后**，安装版与 `dist` SHA256 均为 `E1199BC16499FA3EDC37F72665398560F5E56348C2E3D19FC9B29A0CB7FAAD12`；新增 `adoptaudit:static`，本机 124 个安装应用静态清单为 75 EXE / 35 UWP / 14 Shell，报告 `%LOCALAPPDATA%\CardDesk\adopt-audit-static.tsv`；动态逐应用启动审计尚未执行，规则测试 45 项通过。
- **R31 第一批 20 应用动态审计后**，安装版与 `dist` SHA256 均为 `D5419795DC36585678E3E3780B6343DE155292CB19E00EBC80FA6C1AF7C38BCF`；17/20 ADOPTED，3 NOT_ADOPTED（截图工具/步骤记录器/任务管理器）；固定归属/每卡 3 应用/跨页/关闭规则通过；`adoptcheck` 旧窗口误判已修复；详见 [adopt-audit-batch1.md](../tests/adopt-audit-batch1.md)，规则测试 45 项通过。
- **R32 空屏回收与卡片应用列表后**，安装版与 `dist` SHA256 均为 `7CB02D67946E4BDCE0C688D30BDCEF5BD18801701E92A5309B551B1BF328B914`；实机日志 `PagesTrim: cards=3 page=0 selected=2` 与 `CardAppsOpen` / `CardAppsSwitch` 验证空页回收和卡片绑定应用列表；规则测试 45 项通过。
- **R33 交互与删除修复后**，安装版与 `dist` SHA256 均为 `CF32A8AC392AF7B277E933E121798A07786E073873F74B22D5A493279A14F498`；实机验证应用目录/设置/卡片列表点击弹窗外关闭且不崩溃，页点点击与 Win+1/2/Left/Right 切屏，工作台扩容/自适应间距，记事本静态/动态别名同身份复用，以及第二屏停放后从工作台删除 Notepad；规则测试 45 项通过。真实 Clash Verge 的强制删除未执行（避免关闭用户代理进程），其修复逻辑与待复测状态见 [测试记录](../tests/test-results.md)。
- **R34 默认单实例与右键新建实例后**，安装版与 `dist` SHA256 均为 `A21C07522C3E9FFCE7DFCC86B8C53886A396074785305A3B1353B126DC839E54`；实机验证 C6 重复 Clash 别名启动被 `Launch: skip existing-instance` 跳过，记事本左键不新增实例（1→1、2→2），工作台右键创建第二个实例（1→2，`RecentNewInstance: created`），清理后 Notepad 0 个并恢复用户设置哈希 `CFA32FFC168EE42B`；规则测试 45 项通过。详见 [测试记录](../tests/test-results.md)。
- **R35 全量闭环验收与修复后**，安装版与 `dist` SHA256 均为 `A9B8B73FB144DB1CE56DA0754AC5370861B0FA19F3F01CDFE7142A8AA564AC66`；实机验证应用目录点击不崩溃、工作台身份聚合为 6 图标、Explorer 三实例左键循环、Notepad 右键新实例直接接入 C1、左键在双实例间循环、长按删除关闭双实例、微信主窗 `Weixin`（0x300988）正确接管而非图片辅助窗；启动归一化移除 C4/C5 的 explorer 重复别名与 C6 的 Clash 重复别名（6→3 卡、第二屏回收）；规则测试 45 项通过。详见 [测试记录](../tests/test-results.md)。
- **R36 关闭闭环与启动范围控制后**，安装版与 `dist` SHA256 均为 `E8061DBD6A03D42896900919527AB7192BA898A2EA0FA7F593BB9010F9A2EA28`；实机验证卡片头部关闭多应用卡、Alt+F4 外部关闭后切换 Clash 不自动重启 Notepad、点击等待中的 C1 卡片才启动 Notepad；最终恢复 3 卡、C1=dsh、C2=clash、C3=微信，settings 哈希 `F6DD5D6BC8334021`，规则测试 45 项通过。详见 [测试记录](../tests/test-results.md)。
- **R37 UI 边界复验后**（同一构建 `E8061DBD...`）：真实点击设置窗外部关闭（`Settings: dialog closed accepted=False`），真实拖动列间分隔条 `ThreeSpans 4/4/4→3/5/4→4/4/4` 且 settings 哈希恢复 `F6DD5D6BC8334021`；详情模式未重跑，多页页码/Win 快捷键沿用 R33 历史验证。
- **R38 应用切换闪屏修复后**，安装版与 `dist` SHA256 均为 `7D94383B812632814B6824551764156A6FC209E1CF5B30E274221A2FE89AD54C`；Clash↔Edge 双向切换高频截图对比无黑屏内容/空卡片/原位置闪窗；退出/重启后停靠窗口恢复位置，C2 回到 Clash，settings 哈希 `070ECA683E6A9CE6`。规则测试 45 项通过。
- **R39 CardDesk 自过滤/单实例/EdgeGlide 接管后**，安装版与 `dist` CardDesk.dll SHA256 为 `77D254C304DC81710CFACCE259C0A6433BACC9C47470A455200CE3C8DD8EF1BB`（EdgeGlide.exe/EdgeGlide.dll/System.Management.dll 与 dist 一致）；`AppCatalog: raw=124 filtered=123`，工作台无 CardDesk 自项；重复启动进程数保持 1；退出后 CardDesk/EdgeGlide 均结束，重启后 helper 新建 pid 6372；规则测试 45 项通过。
- **R40 UWP 关闭宽限与陈旧命令修复后**，安装版与 `dist` CardDesk.dll SHA256 为 `3CA88932373E2A6EF548A86A40D239758176AC2A9BADE66B3A2D1CD4AE71B497`；构建 0 警告 0 错误、规则测试 45 项通过。Weather 复测 `ADOPTED` 且约 7.5s 内清理成功；无实例时 `--exit/--command` 不留下 `command.txt`，新实例启动后稳定运行（pid 35860、EdgeGlide 35976）；settings 哈希 `D9CFC047BDC6EB46` 保持。
- **R41 NVIDIA 别名适配后**，安装版与 `dist` CardDesk.dll SHA256 为 `F2B6E569CC08ED7493A41DBD4AD4821B82E5ACAED208D67A22FC13290FF23417`；构建 0 警告 0 错误、规则测试 45 项通过；最终 CardDesk pid `35388`、EdgeGlide pid `37732`；settings 哈希保持 `D9CFC047BDC6EB46`、cards=3、page=0。NVIDIA Control Panel 复测 `ADOPTED`，CardDesk 与 EdgeGlide 存活；累计审计 68 个应用（58 ADOPTED / 10 NOT_ADOPTED）。
- **R42 任务管理器适配后**，安装版与 `dist` CardDesk.dll SHA256 为 `8AEE20AB98E50B6F9AF8ED21364EF3A1BB79DF309D51402F7189041E1F1DA222`；构建 0 警告 0 错误、规则测试 45 项通过。Taskmgr 以 `__COMPAT_LAYER=RunAsInvoker` 中等权限启动并被 C1 接管（`TaskManagerWindow`、custom chrome、无 `Position failed`），dsh↔Task Manager 往返复用同一窗口；已有管理员权限 Taskmgr 时只提示、不 Attach/不隐藏、无 `Position failed`。最终 CardDesk pid `12880`、EdgeGlide pid `31056`、Taskmgr pid `28236`；settings 哈希 `51B4C07C2406691D`（C1 active=dsh）。累计审计 68 个应用：59 ADOPTED / 9 NOT_ADOPTED。
- **R43 管理员启动配置后**，安装版与 `dist` CardDesk.dll SHA256 为 `7B2602CB81AEC67840FFFC662DC524C1EB4A1BA9B0DD2CA6B14F0DFBE690B0B3`；构建 0 警告 0 错误、规则测试 45 项通过。设置窗口新增“启动方式 → 以管理员身份启动”并真实勾选/保存/取消验证；开启时重复启动不弹 UAC 且进程数保持 1；普通模式任务管理器回归通过。最终 CardDesk pid `39292`、EdgeGlide pid `37492`、Taskmgr pid `28236`；settings 哈希 `045F217D1F82D208`（`RunAsAdministrator=False`，C1 active=dsh）。实际 UAC 确认后的管理员模式路径需用户手动验证。
- **R44 第七批应用审计后**，仍使用 R43 构建（hash `7B2602CB...`）；Visual Studio Code、Logi Options+、Grok Build 3/3 ADOPTED，探测页清理与 settings `045F217D1F82D208` 基线恢复；VS Code 本批新启动的 `Code` pid 29112 由 runner 兜底结束，无 Batch7 残留。累计审计 71/124（62 ADOPTED / 9 NOT_ADOPTED）；最终进程 CardDesk pid `39292`、EdgeGlide `37492`、Taskmgr `28236`。
- **R45 “立即以管理员身份重启”按钮后**，安装版与 `dist` CardDesk.dll SHA256 为 `A669D668C3DFCD19DC543D21ADC04B4BB749D92F303C520FAEC7B234075A0F6A`；构建 0 警告 0 错误、规则测试 45 项通过。截图确认按钮与说明；真实普通启动触发 UAC（用户 20:59 保存 `RunAsAdministrator=True`），取消后日志 `Main: elevation cancelled/failed err=1223 ... continuing non-elevated`、正常启动完成；最终 CardDesk pid `29604`、EdgeGlide pid `28324`、Taskmgr pid `28236`；settings 哈希 `1292E614AFEE7F36`、`RunAsAdministrator=True`（C1 active=dsh）。点击新按钮并同意 UAC 的管理员接管路径待用户手动验证。
- **R46 橙色复选框/单选框全局样式后**，安装版与 `dist` CardDesk.dll SHA256 为 `F4A582935DD841D7777594F571D91FA31519716D8EF646573A76E30B360A3560`；构建 0 警告 0 错误、规则测试 45 项通过；设置窗口截图确认可见复选框为橙色填充+白色对勾；CardDesk pid `20620`（管理员）、EdgeGlide pid `35348`、Taskmgr pid `28236`；settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。另外用户已实际点击“立即以管理员身份重启”并同意 UAC，R45 全链路验证通过。
- **R47/R48 消息接入与通知集成后**：微信/企微 UIA 不可读（R47 实测）；改用 Windows Toast 通知监听 helper，R48 构建 hash `41F90605...`，45/45 测试。本地微信 AUMID Toast 验证活动通知 4→5、微信角标 `1`、消息栏中文正常；删除后 count 回 4、角标消失、清空消息后“暂无消息”。最终 CardDesk pid `2580`（管理员）、EdgeGlide `11592`、Taskmgr `28236`、helper pid `10136`，settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。详见 [通知接入报告](../tests/notification-integration.md) 与 [可行性报告](../tests/message-integration-feasibility.md)。
- 历史测试 `tests/test-results.md`、`tests/CARD-DESK-TEST-CASES.md` 为准；R32 实测记录见 [test-results.md](../tests/test-results.md) 顶部。测试过的普通经典/UWP 窗口/规则专项不等同 Windows Terminal 或恢复全矩阵已闭环。

后续验收要求：所有发布产物与源码 commit hash一致；文档标清版本、构建、实测结果。详见 [07-roadmap-and-acceptance.md](./07-roadmap-and-acceptance.md)。
