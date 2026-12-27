# 08 其他处理逻辑与外围集成

> 本文补全除关闭/接管以外的主要运行逻辑。外围能力并非本次缺陷主线，未做深度渗透测试；状态仍按统一标签说明。

## 1. WPF 外壳与布局绘制

- `DeskWindow`：全屏无边框、非透明层（源码显式 `AllowsTransparency=false`）；设为工具窗 + `WS_EX_NOACTIVATE`、去 AppWindow/Layered；挂到 Progman 下并周期性置底，作为卡片背景。
- `DeskGeometry`（位于 `Models.cs`）：以 12 列网格计算 TopBar 58、BottomBar 84、卡片圆角 22、间隔与 `BodyRect` 等；`ColumnRects` 按 spans 分列。
- `DeskView.RenderPreview/Draw*`：自绘 top 状态、card headers、底部模式/最近 dock/屏幕 tabs/状态；命中 `HitKey` 返回 mode、page、selectcard、app、add、close、recent 等 key，再由事件送到 controller。`DrawCards` 的 header 显示条件见 [02](./02-window-takeover-and-chrome.md)。
- 分裂条拖动 `SplitterDrag` 汇总 spans 经 LayoutChanged/Settled 写回 settings；`ResetGrid` 恢复均分。下拉/分页/焦点/详情行为见 [04](./04-card-and-recent-dispatch.md)。
- 自定义 WPF 子窗口：`AppPickerWindow` 应用选择、`AppCatalogWindow` 全安装 app 目录（Shell 图标+慢滚轮+自绘 5px 白/灰轨道滚动条）、`SettingsWindow` 设置、`TrayFlyoutWindow` 托盘飞出；模态显示后 `RestoreBackdropOrder` 防主窗盖住外部应用。
- 消息：`MessageToastWindow` 从顶部滑入，`MessageCenterWindow` 列表；来源状态项/命令，应用消息主要从标题未读模式推断，不能代表全部 Windows toast。
- Hover tooltip：独立 topmost `HoverTooltipWindow`，避免无激活 WPF 自带 ToolTip 不显示；焦点/详情用 `DetailTopShieldWindow` 顶层遮罩接管返回点击；`CardCornerMaskWindow` 为圆角遮罩。
- 输入键盘/鼠标 guard 是全局低层钩子（`ManagedKeyboardGuard`、`ManagedMouseGuard`），由 `DeskController.ShouldBlockManagedMouse` / keyboard guard 条件决定拦截；它们可能误伤需要逐类矩阵，见02/05。

## 2. 设置、托盘和系统集成

- `AppCatalog` + `InstalledAppService`：静态目标（DSH、Edge、Clash、Terminal/Notepad/Explorer 等）+ Shell `Get-StartApps`/StartMenu 动态目标。静态 TerminalTarget 启动路径为 `System32\WindowsPowerShell\v1.0\powershell.exe -NoLogo`；Explorer 启动路径已修正为 `%WINDIR%\explorer.exe`（历史 R17）。Resolver 和候选边界见01/02。
- `TrayService`：扫描 Shell_TrayWnd 顶替原生任务栏，托盘工作集/图标枚举与 pinned 项；CardDesk 启动隐藏原生任务栏，退出恢复。任务栏失败/Explorer 重启恢复不是本次主线，但属退出可靠性。
- `SettingsWindow`：模式、显示项、托盘 pinned、壁纸、分屏、循环，以及 `CoreAudioService` 音量/静音、`NetworkService` 网络摘要/SavedProfiles/连接；网络命令输出可能本地化且随系统变化。
- `CoreAudioService`：NAudio CoreAudio 默认 render endpoint 读取主音量/静音/设置/翻转；无设备/异常时 best-effort 忽略。EdgeGlide 另有独立 Core Audio 实现，两处音量状态可能不同步。
- `SystemMetrics`：电池、CPU 采样、内存、在线状态，`DshMetricsService` 抓 Agent/Token 等 DSH 信息（`ZstdSharp.Port` 用于读取会话 `session.v4.jsonl.zstd` 统计，不是壁纸）；`UpdateMetrics` 按 settings 生成顶栏条目。异常/缺服务时显示占位而非保证值。
- `WallpaperProviderService`：在线随机壁纸下载（公开 README 指出 Lorem Picsum、Unsplash；无 API Key）；网络失败回退/本地路径由调用处处理。壁纸文件写入 `%LOCALAPPDATA%\CardDesk\wallpapers` 属用户数据，不入库。

## 3. 触摸板 EdgeGlide

- **独立进程**：CardDesk `StartEdgeGlideHelper/StopEdgeGlideHelper` 从安装目录启动 `EdgeGlide.exe`；CardDesk 退出时 Kill(entireProcessTree:true)。它不通过主控制器管理窗口。
- EdgeGlide 原始输入 Precision Touchpad（HID Usage 0x0D/0x05），左/右边缘上下滑分别亮度/音量；设备可交换；有灵敏度、边缘宽度、启动项、托盘、HUD、诊断设置。数据存 `%AppData%\EdgeGlide`，日志 `%LocalAppData%\EdgeGlide\logs`（用户本机）。
- 亮度通过 WMI（`BrightnessService`），音量为 CoreAudio；`SystemControlDispatcher` 合并/节流/失败 sync，不保证所有屏支持亮度（WMI 不支持时提示）。与本项目卡片/应用归属无状态共享，仅随 CardDesk 启停。
- **HUD 现状**：仓库 `edge-glide/` 是独立恢复的 MIT 源；`HudOverlayWindow` 仍为原横向胶囊（宽220/高48，含图标、水平进度条、百分比），默认 `EdgeAligned`，可配置底部/顶部，1.2s 自动隐藏，鼠标透明不抢焦。此前提出的“类似 CardDesk 通用滚动条的左右纵向半内容高度 HUD”**尚未实现/未验证**，本审计也不宣称已完成。
- 已知限制：仅 Windows Precision Touchpad；不同厂商/设备、高 DPI、休眠恢复、后台权限等需实机兼容；WMI 亮度非所有显示设备支持。

## 4. Windows 终端与未完成后台试验（状态警示）

- 仓库主路径 `terminal` 仍是启动传统 PowerShell 的静态目标。当前源码对 `ConsoleWindowClass` 有实验性自定义 chrome 分支，并带有离屏停放的未验收更改。
- 本地 `terminal-host/` 是尚未完成的 ConPTY+WPF 终端宿主试验，未被 Git 跟踪、未发布，不属于 GitHub 仓库和当前产品逻辑；不得在 README/设计/验收中写为已有能力。
- 实机历史失败现象：经典 PowerShell 缩小/进焦点返回后内容空白或 PSReadLine 光标错位；Tauri/Chromium 隐藏恢复偶发浅色/空白残影。根因分别涉及控制台宿主样式/尺寸与合成器重绘；不是简单换一个标题栏颜色可解决。目标方案及验收见 [02](./02-window-takeover-and-chrome.md)、[05](./05-visibility-restore-and-compatibility.md)、[07](./07-roadmap-and-acceptance.md)。

## 5. 构建、部署与产物

- 主工程 `card-desktop/CardDesk.csproj`：net8.0-windows WPF；包 NAudio、ZstdSharp.Port（壁纸流）；`dotnet build` Release；`dist/` 复制到 `%LOCALAPPDATA%\Programs\CardDesk`，`bin/Release/net8.0-windows` 以 junction 回安装目录以便调试（模型构建环境）。
- `edge-glide/` 是独立项目（其 README/LICENSE 保留，MIT）；CardDesk 发布目录还须包含配套 `EdgeGlide.exe/dll/runtimeconfig/deps/NAudio/System.Management` 才能启动手势 helper；主项目发布不会自动替代 EdgeGlide 版本管理。
- 规则测试工程 `card-desktop/tests/CardDeskRuleTests` 引用主工程、`<Compile Remove="tests\**\*.cs">` 防主工程误编译测试；它包含纯规则/归属/迁移测试37项（历史记录通过）。
- 典型布局冒烟 `tests/carddesk-layout-smoke.ps1` 依赖真实 CardDesk、配置文件、窗口枚举；会修改运行态/设置，运行前应保存用户状态。测试结果文件是历史证据，不是当前 commit fresh pass。
- 仓库 `.gitignore` 排除 bin/obj/dist/publish/artifacts、exe/dll/pdb/log、settings 等；只保留源、资源与文档。根 README 说明目录布局与构建。

## 6. 外围逻辑与主闭环的接口

| 外围模块 | 与关闭/生命周期关系 |
|---|---|
| 托盘任务栏隐藏 | `Exit/RestoreEverything` 必须恢复；崩溃后可能残留任务栏隐藏 |
| EdgeGlide 子进程 | CardDesk 正常 Exit/Dispose 时 Kill helper；若强杀 CardDesk，则主程序清理不执行，helper 是否留存取决于其自身，本审计未验证该异常场景 |
| 音量和亮度 | 两套音频状态可能不一致；HUD 仅反馈，不参与关闭事务 |
| 设置对话框 | 打开期间主窗 z-order 变更后需还原；关闭窗体不应误杀应用 |
| Wallpaper/online | 仅用户配置和磁盘文件；不是应用绑定，不随关闭 app 清理 |
| DSH metrics | 外部指标读取，失败只影响顶栏显示，不应阻塞应用生命周期 |

外围模块的单独缺陷可在后续各自建文档；关闭与窗口接管的 P0 见 [03](./03-close-lifecycle.md)、[07](./07-roadmap-and-acceptance.md)。
