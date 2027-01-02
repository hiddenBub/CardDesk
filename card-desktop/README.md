# 车机桌面 CardDesk

> **文档权威说明（2026-12-27）**：当前架构、关闭生命周期、窗口顶部栏、恢复与缺口以 [docs/README.md](./docs/README.md) 文档集为准。本文件保留下面的历史迭代记录；“最新调整”是相对更早版本的演进说明，其中“已验证/已完成”只代表当轮记录，不保证当前源码未验收改动已稳定，也不表示关闭/恢复已闭环。请先读 [02 窗口接管](./docs/02-window-takeover-and-chrome.md)、[03 关闭生命周期](./docs/03-close-lifecycle.md)、[05 可见性与恢复](./docs/05-visibility-restore-and-compatibility.md)。

## 最新调整（覆盖后文的旧说明）

- **1.4.7 补充（微信截图覆盖层与同卡重叠修复）**：Alt+A 等截图/取色覆盖层是临时 `WS_EX_TOPMOST` 且覆盖整台显示器的窗口，不再被当成微信实例接管进卡片；`GetCandidates` 与前台切换都跳过这类覆盖层，避免覆盖层被缩进 C1 后无法全屏截图。暖停放窗口复用时会按其自身外框平移活动窗口的裁剪 region，并在重新激活时强制重建自身 region，修复同一张卡里 DSH 与微信叠在一起、顶部露出微信条或卡片头部按钮被盖住的问题；后台停放窗口提升为受管窗口时补上 `PrepareManaged`，卡片顶部栏与几何不再丢失。已实测 Alt+A 覆盖层保持 `0x1A00768` 全屏 (0,0,1707,1067 @150% DPI) 且无接管日志，C1 头部完整；单击 C2 日志为 `SelectCard: index=1 mode=desktop layout=three`，不会直接进入 C2 聚焦。规则测试 132 项通过。
- **1.4.7（录屏复核：卡片内切应用闪屏真正根因）**：用户手机录屏逐帧对齐日志发现两处残留闪屏：① `微信 → DSH` 时 DSH 整窗白屏约 0.4s（旧应用被 `ParkOffscreen` 移出屏幕/切回时重新附加，Chromium/WebView2 重载；覆盖层 1.2s 超时正好撤到空白窗口）；② 每次覆盖层关闭的那一帧，CardDesk 背景/顶栏消失约 1 帧露出系统壁纸（覆盖层 `Closed` 里无条件 `RestoreBackdropOrder()` → `SetWindowPos(HWND_BOTTOM)` 触发 DWM 丢帧）。修复：卡片内切应用改为**暖停放**（旧窗口留在原位被新应用遮挡，切回复用 `reuse-parked` 已附加窗口，不重新 Attach 样式）；`SynchronizeWarmParkedWindows` 按布局卡片 DIP 区域判断暖停放有效性（不同外壳窗口外框含不同隐形内边距，不能比较外框）；`HasVisualContent` 只检查内容区变异性，空白目标最多再等 2200ms；覆盖层关闭改为只在守护发现背景压住应用时才重新置底（`EnsureBackdropBehindApps`，整页过渡同样处理），随后 150ms 淡出到真实窗口，弱化 DSH 浏览器顶栏不在 `PrintWindow` 抓图里造成的小跳变。OBS Studio 对最终安装版 1.4.7 录制 4 轮双向切换（8 次）：全部 `target surface ready snapshot=True`、暖停放/复用 8 次、无回退；逐帧检测无白屏/整窗黑屏/背景丢失帧。详见 [tests/flash-fix-1.4.7.md](tests/flash-fix-1.4.7.md)。
- **1.4.6（卡片内切应用去闪屏）**：翻转目标面改为截取真实目标窗口画面（`PrintWindow`/`PW_RENDERFULLCONTENT`，仅接受非纯色实际内容），动画结束后等待目标窗口绘制完成（有界 1200ms；截图接口不可用 300ms 后回退），并在撤下覆盖层前 50ms 用最新目标画面落位，避免从图标面/白底直接切换造成闪屏；若启动时与撤下前都取不到目标画面，则以约 160ms 的滑出揭开作为回退而非硬切；覆盖层关闭只等待“动画 + 切换”完成，不再因固定 260ms 上限在切换尚未完成时提前撤下；快速连续切换时跳过被旧覆盖层污染的截屏，不再叠加两个不透明覆盖层。
- **1.4.5（性能、动画与渲染修复）**：修复空闲常驻系统音频回环导致的高 CPU/内存抖动，改为微信会话门控启动、安静即释放；通知监听由常驻 PowerShell 改为编译版 WinRT 助手（约 54MB；旧约 95MB、2–7% CPU）；DSH 指标解析改为 `Utf8JsonReader` + 复用解压目标缓冲，避免 `ZstdSharp.Unwrap` 每次按约 164MB 声明上界分配；最近应用/托盘扫描去重、单次枚举并大幅降频。渲染侧：选中框移到独立 `DrawingVisual` 并用 `CompositionTarget.Rendering` 驱动；卡片翻转/整页滑出改用 vsync 帧驱动并设最大停留时长，快速切换不再长时间遮住真实窗口；整页覆盖层提高快照清晰度、降低启动延迟并补 z-order 恢复；设置窗口不再首帧后二次挂载整棵树；修复 4–5 张卡无法翻到第 2 页。Tick 以状态签名脏检查重绘，内存维护移出 UI 线程且启动后 5 分钟才首次运行。详见 [tests/perf-render-1.4.5.md](tests/perf-render-1.4.5.md)。
- **1.4.4（CPU 口径、选中框/卡片翻转/整页滑动与模块拆分）**：CPU 占用改用与任务管理器一致的 `% Processor Utility` 口径（PDH `\Processor Information(_Total)\% Processor Utility`）；选中卡片的橙色框在卡片间平滑移动；卡片内两应用做 180° 中心对称翻转、三应用做 ±120° 三棱柱翻转，覆盖层在独立 STA 线程绘制并保持到目标窗口完成绘制后 220ms；整页切换用半分辨率旧页快照覆盖内容区，目标页在覆盖层下预先布局/渲染 140ms 后以 420ms 整页滑出，单张快照内存有界。`DeskController` 已拆为 1 个主文件 + 按职责划分的 partial 文件，卡片翻转、整页过渡、选中框动画均有独立模块。
- **1.4.3（前台应用切回卡片与过渡动画）**：切到某张卡片中已绑定但当前未显示的应用（例如 C2 当前显示 Edge、切到同卡微信）时，会把该应用窗口拉回所属卡片并高亮；切到其它屏幕的绑定应用会自动翻到对应屏幕、把该卡设为当前卡并高亮，旧应用保留在后台绑定中。屏幕切换新增新页从移动方向滑入的轻量过渡，原生窗口与 WPF 卡片框架同步位移；设置窗口打开/关闭增加淡入、轻微缩放与位移动画。未绑定应用不会触发；启动时已在前台的应用不会改写保存的卡片顶层或页面。规则测试 126 项，详见 [tests/foreground-card-switch-1.4.3.md](tests/foreground-card-switch-1.4.3.md)。
- **1.4.2（语言与深浅色立即生效）**：设置窗口“外观与语言”切换深色/浅色或简体中文/English，点击“保存并应用”后立即刷新主壳、设置窗口、菜单、弹窗、Toast 和提示，无需重启 CardDesk 或重启已接管应用。主题与语言覆盖 CardDesk 自绘界面，托管应用自身内容不翻译。固定新消息提示音指纹、三分频/节奏融合识别继续保留；规则测试 121 项，详细验证见 [tests/instant-ui-1.4.2.md](tests/instant-ui-1.4.2.md)。
- 顶部 **切换应用 / 关闭应用 / 关闭卡片 / 添加卡片 / 布局 · 三屏** 按钮已移除。卡片标题栏提供 **切换应用、添加卡片、关闭卡片**；切换应用会把旧应用最小化到后台。历史文案称“关闭卡片会真正关闭应用”，但当前实现只是发送异步 `WM_CLOSE` 并立即移除卡片跟踪，不能保证应用已退出或有失败回滚，详见 [docs/03-close-lifecycle.md](./docs/03-close-lifecycle.md)。
- 分屏布局（三屏/两屏/单屏）移到 **设置 → 分屏布局**。
- 顶部和底部条已缩窄为 **58 / 84 DIP**，并保持透明悬浮；不再绘制整条不透明背景。
- **返回桌面** 已改为左下角 SVG 矢量 home 图标，**设置** 紧挨其右侧，两者与情景模式、快速设置等按钮位于同一行。
- 顶部状态模块改为 **图标 + 数值 / 纯图标**，不显示中文标题；鼠标悬浮显示 tooltip（例如电量、CPU、内存、Agent、Token、时间、网络、卡片、托盘、设置）。
- 底部状态胶囊改名 **消息**，点击打开消息中心。新消息从右侧滑入顶部栏下方，停留约 5 秒后渐淡并向屏幕中线滑出消失。
- 消息来源：本地命令 `CardDesk.exe --command "message:来源|内容"`；微信/QQ 窗口标题未读计数监测。Windows 所有系统 toast 的统一监听需要打包应用身份与额外权限，尚未全量接管。
- **设置** 现在包含系统控制：主音量滑块/静音、当前网络、已保存 Wi-Fi 配置列表与连接；托盘中的声音/网络项也改为打开车机桌面的设置。
- 壁纸在线源改为 **Lorem Picsum** 和 **Unsplash 精选**（无需 API Key）；Wallhaven 在线源因图片下载不稳定已从 UI 移除。
- 在应用详情中，点击顶部左侧品牌按钮可返回桌面；若应用自行触发 Windows 原生最大化，CardDesk 会拦截并回到三分屏桌面。
- 底部 **快速设置** 区域已移除（不再有 AI 对话/浏览器/重置网格按钮），只保留 **最近应用** dock：应用目录入口 + 固定入口 AI 对话/浏览器 + 其它打开应用；重置网格仍在托盘/设置中可用。
- 底部增加 **最近应用** 圆角图标区（最多 10 个）和 **应用目录** 按钮；应用目录打开 CardDesk 自绘的 grid 应用面板，不使用 Windows 默认应用列表。
- 触摸板边缘手势：引入 MIT 许可的 **EdgeGlide** framework-dependent helper，由 CardDesk 启动和退出时自动管理；左边缘上下滑调屏幕亮度，右边缘上下滑调音量。本机日志确认检测到 Precision Touchpad（VID 0x06CB / PID 0xCE78，Usage 0x0D/0x05），亮度 WMI 和音量端点就绪。实测 helper 工作集约 77MB、私有约 29MB。
- 鼠标悬浮 tooltip 改为独立的 topmost 浮窗（约 350ms 延迟），不再依赖无激活窗口下不显示的 WPF 内置 ToolTip；顶部状态/托盘/按钮、卡片标题栏、底部返回/设置/模式/快速设置/最近应用/应用目录/消息均有提示。已实测悬浮显示、移出隐藏。
- 原生全屏/最大化防护：低层键盘钩子拦截被管理窗口的 F11；窗口若仍进入原生全屏，在返回桌面时通过窗口矩形不匹配检测并发送 F11 退出（带节流避免重复切换）。已实测 Edge 原生全屏返回桌面后恢复卡片位置，真实 F11 被拦截。
- 原生最大化进一步加固：低层鼠标钩子拦截被管理应用（custom/native chrome 均覆盖）的右上角最大化按钮和标题栏双击；窗口守护定时器作为兜底立即还原。已实测点击 Edge 最大化按钮不再进入 zoom，Win+Up 也不会让窗口保持最大化。
- 修复 150% DPI 下的漏拦：最大化按钮区域此前按固定 46 物理像素计算，144 DPI 下按钮实际约 69px，点击左缘会漏过。现按 `GetDpiForWindow` 缩放按钮/标题栏区域，并给最大化按钮区左右各加 6 DIP 余量；顶部双击判定也按 DPI 缩放。实测 Edge 最大化按钮 x=1536/1568/1590、标题栏双击、Win+Up 均不再进入原生最大化（日志记录 blocked maximize button / blocked titlebar double-click）。
- 键盘钩子同时拦截被管理窗口的 Win+Up/Down/Left/Right/Home、Win+Z、Alt+Space；窗口守护定时器缩短到 50ms 作为其他路径兜底。
- 应用目录入口移到 **最近应用最左侧**；应用目录现在扫描 Windows 开始菜单，包含传统应用和 UWP（过滤网址快捷方式），本机共 **145 个应用**，以 5 列可滚动 grid 展示，可打开任意应用。
- 全屏详情（detail）顶部整条黑色栏现在是 CardDesk 的返回主页点击区：进入详情时显示独立的 topmost 黑色顶栏窗口（`CardDeskDetailTopShield`），覆盖应用原生标题栏/最大化按钮，点击顶栏任意位置（包括原先原生最大化按钮所在位置）都会返回三分屏主页。详情可通过单屏布局或命令进入；顶栏右侧原最大化按钮区域点击也返回主页。
- 聚焦（focus）状态下再次点击黑色卡片标题框，现在会**直接返回三屏卡片布局**，不再进入详情；底部提示与悬浮 tooltip 同步改为“返回三屏卡片布局”。详情仍可通过单屏布局或命令进入。
- 修复聚焦返回时的闪屏：`SetDetailChrome(false)` 以前在从未进入 detail 的情况下也会把主窗口重新 `SetWindowPos(HWND_BOTTOM) + SWP_FRAMECHANGED`，造成桌面/壁纸一帧闪现；现在仅在 detail chrome 实际激活时才执行关闭流程，聚焦返回不再走该路径。
- 修复“打开设置再关闭后卡片变黑”：模态设置窗口关闭时主窗口会被激活抬高，导致未被主窗口拥有的应用（如 Clash Verge/Tauri）被主窗口的卡片背景盖住；现在关闭设置后若不在 detail，会将主窗口无闪烁地重新置底（`HWND_BOTTOM`，不带 `SWP_FRAMECHANGED`），保证应用窗口始终在卡片背景之上。已实测关闭设置后 Clash 卡片恢复可见，WindowFromPoint 在 Clash 区域返回 Clash 窗口。
- 同一 z-order 收尾也应用到“切换应用/添加卡片”的 AppPicker 模态选择器关闭之后，避免同类黑卡问题。
- 关闭卡片后不再显示尾部空闲占位：页面按剩余非空卡片动态分栏——关闭中间卡剩 2 张时两卡各 6 列铺满，再关第 2 张只剩 1 张时单卡 12 列铺满；顶部卡片编号与可见卡片一致；拖拽分栏/重置网格按当前可见数量写入 `TwoSpans` 或 `ThreeSpans`，不会把 2 卡跨度写进三屏跨度。
- 顶部左侧 logo、`CAR DESK` 和卡片编号 1/2/3 已移除；顶部状态图标左移；卡片选中高亮仍由卡片橙色边框表示，多页时分页指示保留。
- 修复关闭中间卡后用第二张卡的“添加卡片”加入浏览器时可能覆盖 Clash 的问题：`AddCardToWorkspace` 选择空槽时会跳过仍有存活受管窗口的槽位，写入前再次确认槽位为空，并记录 `AddCard: app target=N cardsBefore=...`；`OnTick` 增加重复/孤儿受管窗口清理，残留的旧应用窗口会被隐藏，不再出现“两张不像两张、三张不像三张”的叠加。
- 持续置底守护：50ms 窗口守护定时器检查每个可见受管窗口中心点的顶层窗口；非 detail 模式下若 CardDesk 主窗口盖住应用，立即用 `HWND_BOTTOM`（不带 `SWP_FRAMECHANGED`）恢复。修复 **Win+Shift+S** 截图遮罩关闭后主窗口被激活抬高导致 Clash 卡片黑屏的问题；已实测 Win+Shift+S 后取消截图，主窗口自动降底、三张卡片恢复可见。
- 卡片标题统一为单行：超出宽度显示省略号；鼠标悬浮卡片标题区域（`card:N`）时启动 marquee 水平循环滚动，移出后恢复省略号。
- 内容区对齐：`WindowManager.Position` 对 custom-chrome 窗口测量客户区 inset 并扩大窗口，使实际 client area 填满卡片 body；DSH/Edge/Clash 内容底边已对齐（像素扫描均结束于 y=1446）。
- Chromium 卡片隐藏原生标题栏：非 detail 时 Edge/Chrome 窗口上移并按窗口 region 裁掉顶部 42 DIP 原生标签/标题栏，浏览器内容直接从地址栏/工具栏开始；detail 模式保留完整浏览器。切换应用后新窗口同样应用该处理。
- 卡片内容按卡片圆角裁剪：custom-chrome 窗口先用 `CreateRoundRectRgn` 做圆角 region 硬裁剪，底边夹到客户区底边；内容区四边内缩 8，因此内圆角采用 **14**（外框 22 − 内缩 8，与外框同心）。再由顶层、点击穿透的 `CardCornerMaskWindow` 用同一半径 14、128 段折线的抗锯齿遮罩盖住 GDI 硬边外侧；遮罩只填充内圆角外侧，不碰卡片外框线，也不缩小内容尺寸，内外圆角间距统一为 8。
- 选中高亮跟随前台应用：50ms 守护读取 `GetForegroundWindow` 的进程，若为可见受管应用则更新 `SelectedCardIndex` 并重绘；点击浏览器网页内部按钮或 Clash 内容后高亮会移到对应卡片，不再停留在 DSH。
- 应用目录数据：`InstalledAppService` 读取 `Get-StartApps` 全部条目，过滤 `.url`、http(s)、`.chm/.html/.txt`、卸载程序及帮助/主页/官网/手册等非启动项（当前 raw=125、filtered=125）；`AppCatalogWindow` 改为 `ListBox + WrapPanel(144×114)` 可完整滚动 125 个应用。每项通过 `IShellItemImageFactory` 取自身 Shell 图标（失败显示首字），悬停使用主题柔和高亮（`#182938` 底 + `#3A566C` 边，无左边框），右侧滚动条为自绘 8px 暗色轨道 + 6px 蓝色圆角滑块，滚轮每格 `delta/12` 慢速滚动；关闭按钮为 22px 圆形风格，用 1.8px 矢量叉号替代字符 `×`。
- 应用目录最终布局：窗口覆盖整个卡片中间区域并外扩 2px（遮住活动卡片高亮线），圆角半径与卡片一致为 22；应用按 5 列×144px 居中排列（每行 114px 高），支持慢速滚轮（每格约 10px）和点击轨道拖动；右侧为 5px 圆角滚动条（白色轨道/灰色滑块）；关闭按钮为 22px 圆形矢量叉号，与卡片关闭按钮的悬停色一致。

长期循环模式：设置中新增“长期循环模式”开关和间隔分钟（默认10，1–240分钟），自动在常规/编程/文案情景模式间依次轮转；支持命令 `cyclemode:on|off|N`，状态持久化到 settings.json。\n- 自动化测试用例清单与每轮结果：[tests/CARD-DESK-TEST-CASES.md](tests/CARD-DESK-TEST-CASES.md)、[tests/test-results.md](tests/test-results.md)。\n\n尚未接管的能力：文件对话框/Shell 文件选择器、完整 Windows toast 监听（当前用命令入口和微信/QQ 标题检测）、开始菜单与应用搜索、文件关联/默认程序、Jump List、任务视图/虚拟桌面、剪贴板历史、未保存 Wi-Fi 的密码连接、打印机/蓝牙/系统更新等 Windows 设置页面。应用目录已通过 Get-StartApps 扫描全部已安装应用并按 Shell 图标显示；卡片切换应用时使用动态 ModeTarget（目录 AppID 对应 launch/pattern），不是原来的 7 个硬编码应用。\n- 动态适配新增通用解析：开始菜单 AppID 为已知文件夹 GUID（如 `{1AC14E77-...}\notepad.exe`、`{7C5A40EF-...}\360\...exe`）时自动解析为真实系统/Program Files 路径，图标也走真实 exe；非路径非 AUMID AppID 走 `shell:AppsFolder`；UWP（含 `ApplicationFrameHost` 托管窗口）按包前缀、AUMID app 名、窗口标题以及不可变 AppID 的 package/app 身份回退通用匹配（无需标题硬编码，覆盖 Settings、Calculator、Windows Security 等本地化标题系统应用）；冷启动 UWP 等待窗口 15 秒、200ms 轮询；`#32770` 标准对话框类窗口不再被排除，360 压缩等 Win32 应用也能正常进入卡片；原生 framed 窗口（原始样式同时含 WS_CAPTION+WS_THICKFRAME，如 Notepad/系统工具）保留原生标题栏（custom=False），无边框 Chromium/Tauri/弹窗继续走 CardDesk custom chrome 裁切。

以下为更早的功能说明，如与本节冲突，以本节为准。

把 Windows 桌面工作区改成上 / 中 / 下三段式车机 HMI：

- **顶部悬浮操控栏**：电量、CPU、内存、Agent、Token、时钟、卡片选择、应用/卡片操作、分屏布局、页面切换、托盘下拉与设置。顶部和底部都是**透明的虚拟区域**，不再绘制整条不透明背景，只让按钮和状态胶囊悬浮在壁纸上。
- **中部 12 列网格卡片**：默认三张卡片 4 / 4 / 4 列。拖动分隔条按 12 列网格吸附。
- **底部悬浮快捷栏**：情景模式、快速设置、重置网格、返回桌面、壁纸。**分屏布局按钮不再放在底部**，移到顶部“布局 · 三屏”按钮，点击循环 三屏 → 两屏 → 单屏 → 三屏。
- **Windows 任务栏默认隐藏**，系统托盘收进右上角下拉按钮。

## 已完成的桌面状态

- 程序安装在 `%LOCALAPPDATA%\Programs\CardDesk\CardDesk.exe`，当前已经运行。
- 当前用户启动项 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\CardDesk` 指向该程序。
- 开始菜单中创建了 **车机桌面** 快捷方式。
- 当前为 **常规** 模式：DeepSeek Harness / Microsoft Edge / Clash Verge，三屏 4 / 4 / 4 列，第 1 屏。
- Windows 底部任务栏在 CardDesk 运行时隐藏；当前固定的系统托盘项为音量、Clash Verge、网络。

## 分屏、聚焦与详情

| 操作 | 效果 |
|---|---|
| 顶部 **布局 · 三屏** | 循环切换 三屏 → 两屏 → 单屏 → 三屏；布局按钮不在底部 |
| 三屏/两屏布局下点击卡片 | 卡片聚焦：该卡片占满中间全部卡片位置，其他卡片隐藏，仍保留卡片外框和顶部/底部悬浮栏 |
| 卡片聚焦时再次点击卡片 | 进入应用详情：应用占满整块屏幕，顶部/底部按钮以透明悬浮层覆盖在应用上 |
| 单屏布局下点击卡片 | 直接进入应用详情 |
| 底部 **返回桌面** | 退出聚焦/详情并恢复三分屏桌面；从两屏/单屏也会回到三分屏 |
| 顶部 **布局 · 三屏** | 当前布局的快捷循环切换；可在顶部看到当前是几屏 |

- 三屏、两屏、单屏是**桌面布局**；卡片聚焦和详情是**查看状态**，两者分开。
- 单屏布局仍然显示卡片外框；只有进入详情后应用才真正全屏。
- 详情模式使用窗口区域裁剪：主窗口只在顶部/底部按钮的位置显示，其他区域透明露出应用；不再用整条深色栏遮挡应用。
- 卡片聚焦时其他卡片应用会暂时最小化；返回桌面后恢复。

## 卡片增删改、空位与分页

- 每屏固定 3 个卡片槽位；空槽显示为“空闲卡片”。
- **关闭卡片**（顶部“关闭卡片”或卡片右上角关闭按钮）会真正关闭卡片和应用窗口；同屏后续卡片左移，最后空出一个槽位。例如关闭第 2 张后：第 3 张变成第 2 张，第 3 个位置变空。
- 顶部 **关闭应用** 只关闭应用窗口，卡片保留为占位，应用可以重新启动。
- **添加卡片** 优先填入当前屏的空槽；当前屏已满，或在卡片聚焦/详情状态下添加卡片，会创建**下一屏**（第 2 屏、第 3 屏…），最多 4 屏。
- 顶部出现 **第 1/2 屏** 页面按钮时，点击可切换到下一屏；鼠标滚轮在桌面上也可以上一屏/下一屏。聚焦/详情状态下页面按钮隐藏，返回桌面后可切换。
- 顶部数字 `1` `2` `3` 选择当前屏内的卡片；顶部 **切换应用** 打开应用选择器。
- 最多 12 个卡片槽位（4 屏）；同一应用不会同时占用两个卡片。

## 壁纸与系统托盘

- 底部 **壁纸** 直接打开图片选择器；设置窗口里也有“选择壁纸图片 / 清除壁纸”。
- 壁纸保存在 `%LOCALAPPDATA%\CardDesk\settings.json`；没有壁纸时使用默认深色渐变。
- 顶部右侧托盘下拉读取 Windows 通知区域的实际托盘项，包括隐藏溢出区域；可在下拉中点击 **固定**，最多固定 4 个到顶部。
- 正常退出或 `Ctrl+Alt+Q` 会恢复 Windows 任务栏、还原 CardDesk 接管的窗口样式和原始位置，并恢复被临时最小化的窗口。
- 顶部右侧 **设置** 可调整状态项显示/左右位置；设置窗口无论保存还是关闭后，主画布都会强制重绘，避免分层窗口遗留黑屏。

## 快捷键

| 快捷键 | 功能 |
|---|---|
| `Ctrl+Alt+1` | 常规模式 |
| `Ctrl+Alt+2` | 编程模式 |
| `Ctrl+Alt+3` | 文案模式 |
| `Ctrl+Alt+R` | 重置当前布局网格（均分当前屏） |
| `Ctrl+Alt+F` | 为选中的卡片切换应用 |
| `Ctrl+Alt+S` | 打开设置 |
| `Ctrl+Alt+Q` | 还原所有窗口和任务栏并退出 CardDesk |

## 顶部状态监控

顶部状态项来自本机，不联网、不收集数据：

- **电量 / 供电**：Windows 电源信息
- **CPU / 内存**：Windows 系统指标
- **Agent / Token**：只读解析 `%USERPROFILE%\.dsh\sessions` 下最新 DSH 会话日志，显示 Agent 状态和累计 Token 用量
- **时钟**：本机时间
- **网络**：Windows 网络是否在线

设置窗口里每一项都有 **显示** 复选框和 **左侧 / 右侧** 按钮；隐藏所有项也是允许的。

## 还原与卸载

- **还原桌面**：按 `Ctrl+Alt+Q`，或打开顶部右侧托盘下拉 → **还原桌面并退出**。
- **取消/启用自启动**：运行 `CardDesk.exe --remove-autostart` / `CardDesk.exe --install-autostart`。
- **安装/升级（1.4.3，按用户、无需管理员）**：解压 `CardDesk-1.4.3-win-x64.zip`，双击 `Install-CardDesk.cmd` 或运行 `Install-CardDesk.ps1`（`-Autostart` 启用开机自启，`-InstallDir` 可改目录）。安装器会先校验 SHA-256，并更新当前用户的开始菜单快捷方式、自启动项与“应用和功能”卸载登记。
- **卸载**：在“设置 → 应用 → 已安装的应用”中选择 CardDesk 卸载，或运行安装目录的 `Uninstall-CardDesk.cmd` / `Uninstall-CardDesk.ps1`。卸载会先让 CardDesk 正常退出并还原被接管的窗口与任务栏、清理自启动/快捷方式/程序文件，默认保留 `%LOCALAPPDATA%\CardDesk` 用户数据；`-RemoveUserData` 才会删除数据。
- 详细说明见 [docs/09-delivery-and-security.md](docs/09-delivery-and-security.md)，验证记录见 [tests/delivery-m5.md](tests/delivery-m5.md)。

## 全局快捷键（1.3.0，可在设置中修改）

设置窗口的“全局快捷键”区域可点击输入框录制新组合键；Esc/Delete 禁用，冲突与非法组合会被拒绝，保存后立即生效（无需重启），也可一键恢复默认。默认键位：

- `Ctrl+Alt+1 / 2 / 3`：常规 / 编程 / 文案模式
- `Ctrl+Alt+← / →`：上一张 / 下一张卡片（跨页循环，跳过空卡）
- `Ctrl+Alt+PageUp / PageDown`：上一页 / 下一页
- `Ctrl+Alt+F`：应用切换（当前卡片的“切换应用”弹窗）
- `Ctrl+Alt+R`：重置网格比例；`Ctrl+Alt+S`：打开设置；`Ctrl+Alt+Q`：还原桌面并退出

固定行为：`Win+←/→` 翻页、`Win+1…9` 跳页（仅 CardDesk 或被托管窗口在前台时）、`F11` 在托管窗口内屏蔽；系统 `Alt+Tab` 仍由 Windows 管理。配置保存在 `settings.json` 的 `Hotkeys` 中，也支持命令 `hotkeys` / `hotkey:<动作>=<组合键>`。详见 [tests/hotkeys-1.3.md](tests/hotkeys-1.3.md)。
应用目录滚轮（1.3.1 起）：每格标准滚轮精确滚动 1 行（约 1/7 屏；旧版会叠加多次处理导致一格跳页）。右侧自绘滚动条拖动保持不变。详见 [tests/catalog-scroll-1.3.1.md](tests/catalog-scroll-1.3.1.md)。
应用切换性能（1.3.2）：配置应用时只等待本次真正启动且尚未出现窗口的卡片（最长 15 秒），其他卡片缺少窗口（含无法嵌入的管理员窗口）不再拖满超时；实测切换已在运行的 Edge 由 15.16 秒降到 39 毫秒。启动时若中央卡已绑定桌宠且你已选其他应用置顶，会保留该置顶。详见 [tests/app-switch-latency-1.3.2.md](tests/app-switch-latency-1.3.2.md)。
应用移动（1.3.3）：在目标卡片右上角点 **+**，选择标有“从卡片 N 移入”的应用即可把该应用从原卡片移入本卡并设为当前应用；目标卡已满（3 个应用）时其他卡片应用不可移入，桌宠固定在中央卡。跨页时请先翻到目标页再操作；标题会显示真实卡片编号。详见 [tests/app-move-1.3.3.md](tests/app-move-1.3.3.md)。
拖拽移动（1.3.4）：按住卡片标题栏左侧的应用图标，拖到当前页另一张卡片松手即可移动该卡片的当前应用；目标已满时描边变红并在松手后拒绝。单击图标仍聚焦卡片，拖出卡片或拖回源卡取消。顶部按钮精简为：卡片应用列表（卡内已绑定应用切换）、+（添加/从其他卡片移入/完整搜索）、关闭；原“切换应用”按钮因与“添加应用”都打开同一个完整选择器而被移除，`Ctrl+Alt+F` 热键与空卡点击仍可打开完整选择器。详见 [tests/drag-move-1.3.4.md](tests/drag-move-1.3.4.md)。
桌宠聚焦偷看（1.3.5）：C1 或 C3 卡片聚焦/展开时，桌宠改为显示在展开卡片顶部居中，并使用与 C2 顶部偷看相同的 `top.png` 偷看图，不再停在旧三栏布局的侧边位置；C2 顶部为桌宠时仍居中陪伴；详情全屏模式隐藏偷看浮窗。三栏桌面下的左右侧偷看保持不变。详见 [tests/pet-focus-peek-1.3.5.md](tests/pet-focus-peek-1.3.5.md)。
微信语音与全界面主题/语言（1.4.2）：设置中可选深色/浅色和简体中文/English，保存并应用后立即生效；CardDesk 自绘界面、窗口、菜单、状态与提示均使用所选主题/语言（第三方应用名与托盘项文本沿用系统/应用原文）。微信不在前台且固定新消息提示音指纹命中时仍显示普通短消息 Toast；只有持续宽带/节奏或通话铃声候选达到门限才显示持久“微信语音提示”，安静或通话会话结束后关闭。详见 [tests/instant-ui-1.4.2.md](tests/instant-ui-1.4.2.md)。
前台应用切回与过渡动画（1.4.3）：只对已绑定到卡片的真实前台窗口生效，把该窗口拉到所属卡片；同卡非当前应用会切换顶层并高亮，其它屏幕的应用会跟随翻页，旧窗口只停放不关闭。切屏滑动 190ms（缓出）同时移动原生窗口和自绘卡片，设置窗口打开淡入/轻微放大、关闭淡出后真正关闭。详见 [tests/foreground-card-switch-1.4.3.md](tests/foreground-card-switch-1.4.3.md)。
## 说明与限制

- 主画布使用非分层 WPF 窗口；详情模式通过窗口区域裁剪，只显示顶部/底部按钮，其他区域露出应用。设置关闭后无论保存还是取消都会强制重绘。
- DSH 的 Agent / Token 状态依赖 DSH 会话日志；没有 DSH 会话时显示“未连接 / —”，其余功能不受影响。
- 切换模式会把非当前模式的应用还原并最小化到后台，不会关闭它们，也不会丢弃未保存内容。
- 使用原生标题栏的窗口（例如 PowerShell 控制台、UWP 窗口）保留自身标题栏；其余窗口由 CardDesk 绘制卡片标题栏和最小化/关闭按钮。
- 退出 CardDesk 后恢复原有桌面。若进程被强制结束，Windows 任务栏可能保持隐藏、窗口可能保留无边框状态；重新运行 CardDesk 并正常退出（`Ctrl+Alt+Q` 或托盘下拉的退出按钮）可再次还原。
- 系统托盘项点击后的动作由 CardDesk 按已知项映射到对应系统设置或应用；未知的新托盘项会出现在下拉列表中，但暂不提供动作。

## 自动化测试

源码目录提供 `tests/carddesk-layout-smoke.ps1`：本轮的分屏布局、卡片聚焦、全屏详情、返回桌面、顶部布局循环、关闭卡片左移与空位、聚焦后新建第二屏、页面切换、壁纸设置/清除、默认状态恢复。当前 **37 项断言全部通过**。

运行新测试：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\card-desktop\tests\carddesk-layout-smoke.ps1
```

脚本会自己清理测试启动的 VS Code、记事本、PowerShell，并恢复常规模式和默认布局。

## 开发

源码位于 `card-desktop/`，使用 .NET 8 WPF：

```powershell
dotnet publish .\card-desktop\CardDesk.csproj -c Release -o .\card-desktop\dist
```

`--preview <png>` 可生成界面预览图；`--diagnostics <txt>` 可输出 DSH 指标与窗口列表诊断。

发布包与 CI：

```powershell
powershell -ExecutionPolicy Bypass -File .\card-desktop\packaging\Build-Package.ps1
powershell -ExecutionPolicy Bypass -File .\card-desktop\packaging\Test-PackageInstall.ps1 -PackageDir .\artifacts\CardDesk-1.4.3-win-x64
```

`.github/workflows/ci.yml` 在 windows-latest 上执行 Release 构建（warnings as errors）、规则测试、manifest 提权检查、打包和安装器沙盒测试，并上传 ZIP 产物。









## 通用应用解析与卡片入卡（R12）

- **任意安装应用进入卡片**：切换/添加弹窗的数据源改为 `AppCatalog.GetCardPickerTargets()`（123 个可选目标；已去除 CardDesk 自身及同一应用的重复别名，如 DSH / MSEdge / Clash / Explorer）。列表仍以圆角深色主题 + 自绘 5px 滚动条显示；ListBox 自带虚拟化滚动器保持启用（滚动条 Hidden），滚轮 delta/12 慢速滚动，滑块镜像偏移；实际列表全部条目可滚动访问（首屏→底部 WPS Office…Yuanbao）。
- **稳定窗口身份**：`WindowIdentityReader` 通过 `SHGetPropertyStoreForWindow` 读取窗口的 `System.AppUserModelId`（UWP/打包应用）并通过 `QueryFullProcessImageNameW` 读取真实进程镜像路径；`WindowCandidate` 新增 `AppUserModelId`、`ImagePath`、`IsMinimized`。
- **启动快捷方式映射**：`ShortcutExecutableResolver` 读取开始菜单 `.lnk` 目标与 AppUserModelID；对 `Anysphere.Cursor` 这类壳 AppID 解析到真实可执行文件（Cursor.exe），兼容显示名与二进制名不一致的应用。
- **统一解析器**：`ApplicationWindowResolver` 按身份优先级评分：AUMID 精确匹配(1000) → 进程镜像完整路径(960) → 可执行名(930) → 进程别名(900/850) → 快捷方式/启动器子进程名首 token(700) → 标题前缀/包含(690/610)；packaged AUMID 不做跨应用标题回退，ApplicationFrameHost 无 AUMID 时不误匹配。接入 ApplyConfigurationAsync / FindTargetCandidate、AdoptPendingTargets、CleanupOrphanManagedWindows、RefreshRecentApps、FocusOrLaunchApp。
- **显示与裁剪**：`WindowManager` 采用原生标题栏判定 `WS_CAPTION`（对固定尺寸 Win32 对话框如 Character Map 不再误判为 custom chrome）；Chromium/Electron 的自绘标题栏按窗口类 `Chrome_WidgetWin_*`（不限进程名）统一 `CropTitlebar` 收边，Cursor 等目录外 Electron 也可正确显示 CardDesk 标题栏并圆角裁剪。卡片图标优先显示安装目录提供的真实应用图标（`DeskSlot.AppIcon` / `AppCatalog.GetInstalledIconSource`），动态应用标题栏分类回退到目录标签。
- **验证代表应用**：UWP Calculator（AUMID 精确匹配、非固定目录、实际启动）、原生对话框 Character Map（固定尺寸无 thickframe 的 native 裁剪、正确标题栏）、动态 Electron Anysphere.Cursor（快捷方式映射到 Cursor.exe、自绘标题栏裁剪与真实图标）、Win32/Packaged Paint（mspaint.exe）。布局/分页/详情回归 37/37 PASS。

### 边界
- 商店应用无主窗口的托盘/后台应用，以及由 explorer.exe 等共享宿主承载的 Shell 虚拟项，在没有唯一顶级窗口且无法从启动结果绑定窗口时仍可能显示“未找到”；这类比只能由顶层窗口身份强匹配的范围。可执行程序与常见 Win32/Electron/WinUI/UWP 模板走通用路径。

### R13 启动器子进程追踪与模态添加验证
- `TryLaunch` / `ApplyConfigurationAsync` 现追踪冷启动根 PID 与父 PID 链；启动器退出后仍在其后代会话期间识别新顶层窗口并归属对应卡片（不会抢占其他应用窗口）。统一 `FindTargetCandidate` 对已追踪窗口返回该句柄。
- 通过应用选择弹窗筛选+选中动态 Paint 完成真实模态添加流程（第二页，6 槽 cards）；`closeapp` 可关闭动态应用进程，恢复默认不影响。测试期间桌面锁屏，无 UI 输入模拟，验证依赖运行时日志、窗口/进程与 settings 状态。

### R14 经验：不要用“有 WS_CAPTION”判断所有桌面壳
1. **自绘壳可能声明原生标题栏样式**：Qt `QWindowIcon`、Chromium `Chrome_WidgetWin_*` 即使有 `WS_CAPTION|WS_THICKFRAME` 也由自身绘制标题栏；按窗口类族识别自绘壳、统一剥离原生 caption 并 crop 顶部 42 DIP，才能让 CardDesk 标题栏/按钮接管。禁止按微信标题/AppID 硬编码；用 toolkit/class/窗口行为作为通用规则。
2. **应用不服从 resize 不等于全屏/启动失败**：SetWindowPos 后回读真实窗口矩形，小于目标区域的固定尺寸小窗按自然尺寸在目标卡片区域内居中；记录 natural size，后续重定位保持，避免每帧重复 resize 抖动与 F11 误发。
3. **最小化窗口也可能在 DWM 留下 stale surface**：Chromium 被 detach/minimize 后在特殊组合下仍可见旧画面，覆住后面卡片标题。后台窗口必须真正隐藏，同时保留后台句柄集合让目标解析、重新选取、退出恢复仍可找回；检测不能只看 IsIconic/IsWindowVisible，要结合截图与命中测试。
4. **登录/切换阶段会产生新 HWND 与新样式**：微信入口小窗（固定尺寸）→登录门→主窗 `0x96C70000` 会有不同句柄/样式；不能缓存一次适配结论永不更新，AdoptPending/每次 Attach/RepositionAll 都要重新判定 class 与 crop。
5. **验收要用像素、Geometry、日志、进程四种证据**，不能只看 `IsIconic`/`SetWindowPos return true`；锁屏期间不注入输入，验证暂停或用通用 fixture 补测。

### R15 最近应用 dock 与后台窗口切换
- 最近应用项若已在卡片：点击只切换选中/激活该窗口（桌面三卡与 focus 均 BringWindowToTop+SetForegroundWindow，必要时 SW_RESTORE/SW_SHOW）；已选中再次点击仍放全屏 focus。
- 不在任何卡片但仍在运行/已跟踪后台的最近应用（例如固定浏览器图标在切走后）：点击会把它放入当前选中卡片并重新应用布局，不再作为未管理原生窗口浮在最上面遮挡微信；原应用隐藏为受跟踪后台，仍出现在 dock，可点回。
- 后台最小化统一 true hide+SW_HIDE，避免 Chromium DWM 残留表面；恢复时对隐藏状态一并处理。
- 日志新增 RecentApp 操作记录（key/selected/assign）；实际验证 Undo路径 WeChat→recent Edge→recent WeChat 正常，最终用户当前微信卡保留显示。

### R16 卡片归属固定边界
- **最近应用 dock 只调度，不改绑定**：每个应用的主卡片由 settings.Cards[i].AppKey 持久绑定；点击最近图标仅 SelectCard(homeSlot)，把该卡片置于前台（AttachThreadInput+BringWindowToTop+SetForegroundWindow）。绝不把任何应用写入选中卡片槽，不调整 Cards 顺序/ID/Key，不切模式。
- 未固定到卡片的固定快捷入口点击给出提示，不创建未管理浮窗、不改当前卡片。只有用户显式使用卡片标题栏“切换应用/添加卡片”才改变 AppKey 归属；要恢复被替换的应用仍用标题栏功能。

### R17 每卡三应用容量、调度与分页
- 每张卡片最多固定保存3个应用：`CardConfig.BoundApps` 是归属列表，`AppKey` 是当前顶部显示/前台的成员。`AppKey` 变化只调度同卡顶部，不移动应用归属；1.3.3 起可在目标卡片点 + 显式移动归属，1.3.4 起可按住标题栏应用图标拖到本页其他卡片（见 [tests/app-move-1.3.3.md](tests/app-move-1.3.3.md)、[tests/drag-move-1.3.4.md](tests/drag-move-1.3.4.md)）；`Normalize` 自动迁移旧单应用配置。
- 新应用放置规则（`CardPlacementPlanner`）：当前页不足3张卡→填最早的空卡槽；3卡时添加按钮所在卡有<3个应用优先放该卡，已满回退高亮卡，其次按C1→C3找第一可用；最近应用优先高亮卡有空位，否则按C1→C3第一可用；三卡均满自动切到下一屏（已有下一屏则复用，否则新建屏，最多4屏）。点击非高亮卡添加不会抢走高亮标记后再路由。
- 最近应用点击已绑定应用：只把该应用设为所属卡顶部（ApplyConfig重用后台窗口并拉到前台），同卡其他应用保留绑定，最近列表也保留并能切回；再次点已选中且已置顶的同应用仍进入卡片放大。
- 底部右部显示“屏幕一/屏幕二…”按钮，点击`PageSelectedRequested→GoToPage`；顶部页指示仍保留。页满自动追加时 `CurrentPage`直接到新屏。
- Explorer静态路径修正为 `%WINDIR%\explorer.exe`，避免翻屏首次打开时path missing及15秒等待。
- 测试：`tests/CardDeskRuleTests` 37项纯规则/迁移通过；`tests/carddesk-layout-smoke.ps1`按规则1更新后34/34通过；测试矩阵详列于`tests/CARD-DESK-TEST-CASES.md` R17。最终恢复三卡：C1 DSH，C2固定存微信+有道（顶部有道）、C3 Clash。
