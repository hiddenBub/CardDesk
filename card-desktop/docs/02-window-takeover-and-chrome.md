# 02 窗口接管、顶部控制栏与裁剪

## 1. 接管流程

1. `WindowManager.GetCandidates(includeMinimized)` 用 `EnumWindows` 枚举：跳过无标题、有 owner、工具窗、`WS_EX_NOACTIVATE`、`WS_EX_TRANSPARENT`、cloak、自身进程、排除类/进程、小于 280×180 的非最小化窗口。只有已登记的 `_backgroundMinimized` 才允许以隐藏态进入候选。
2. `ApplicationWindowResolver.Score`：AUMID 精确 1000 > exe 完整路径 960 > exe 名/进程名 930 > 静态别名 900/850 > 标题/进程 token 700/690/610；阈值 300；`ApplicationFrameHost` 无 AUMID 直接 0，避免把共享宿主误配。
3. `WindowManager.Attach` 首次见到 HWND 时记录 `OriginalStyle/ExStyle/Placement` 与 `CustomChrome = !IsNativeFramedWindow(className, style)`；再保存每卡 `ManagedWindow`。`RefreshManagedMetadata` 仅检查 `IsWindow` 且 PID 仍相同。
4. `RepositionAll → PositionManaged` 改尺寸/位置/区域，`_windowGuardTimer` 做最小兜底。

边界：只接管有限的主窗口；应用新建的二级窗口、owned 保存/登录对话框、托盘窗、tool window、无标题窗口通常不进入卡片，也不会随“关闭卡片握手”一起管理。

## 2. 顶部栏判定：当前源码的完整优先级

`WindowManager.IsNativeFramedWindow`（约 112–152 行）：

| 顺序 | 条件 | `IsNativeFramedWindow` | 最终 `CustomChrome` | 后果 |
|---|---|---|---|---|
| 1 | `ConsoleWindowClass`（经典 PowerShell/控制台） | false | true | 当前源码尝试去掉系统标题栏、按卡片自绘头裁剪。**实验性，性能/输入/重绘未通过验收** |
| 2 | `NativeChromeClasses`: `ApplicationFrameWindow`、`CASCADIA_HOSTING_WINDOW_CLASS` | true | false | 保留系统标题栏/边框 |
| 3 | `Chrome_WidgetWin_1`（Chromium/Electron/WebView2 外壳） | false | true | `ApplyCustomChrome` 移 caption 系样式；桌面/focus 可裁剪顶部条 |
| 4 | `IsSelfDrawnQtClassName`: `Qt5*`/`Qt6*` 且类名含 `QWindow` | false | true | 微信等 Qt 自绘壳按自定义接管 |
| 5 | `mintty`（Git Bash 的真实终端窗口） | false | true | 自绘客户端；CardDesk 自绘卡头并提供切换/添加/关闭；`git-bash.exe` 启动器本身无窗口，身份映射另加 `mintty` 进程模式 |
| 6 | 其他：`(style & WS_CAPTION)==WS_CAPTION` | true | false | 保留原生标题栏 |
| 7 | 其他无 caption（常见 borderless Tauri、无边框 WPF 等） | false | true | 自绘/无边框，按自定义接管 |

> `Attach` 中 `CustomChrome = !IsNativeFramedWindow(...)`。因此上表“原生框架为 true、自定义为 false”是统一后的正确对应；经典控制台分支返回 false 只是“不按原生框架处理”的判定，**不是**控制台已经可靠的证据。

### 为什么很多应用仍显示原生顶部控制栏

不是某一个应用漏判，而是**两条策略同时存在**：

1. **按类/样式白名单决定是否剥框**：典型 WPF 单窗口、WinForms 深色框架、固定尺寸 Win32 对话框/工具、带 `WS_CAPTION` 的经典桌面应用都会命中第 6 行，被有意视作 `CustomChrome=false`。
2. **原生窗口明确不画 CardDesk 卡头**：`DeskView.DrawCards` 的 `showHeader = !slot.HasWindow || slot.Minimized || !slot.NativeChrome`。当原生应用正常显示时，`slot.HasWindow=true, Minimized=false, NativeChrome=true`，所以 CardDesk 自己的图标/标题/切换/添加/叉号被隐藏，只留应用原生标题栏。
3. **UWP/打包应用与部分终端宿主被列为原生类**：`ApplicationFrameHost` 共享宿主不能用普通 `SetWindowLongPtr` 强行剥 caption；`CASCADIA_HOSTING_WINDOW_CLASS`（Windows Terminal 新宿主）同样保留原生栏。
4. **Qt/Chromium/mintty 识别依赖类名/进程特征**：不是所有提权/特殊外壳都能改写成功；控件自绘高度不一定等于统一假设的 42 DIP。R22 之前 Git Bash 的 `git-bash.exe` 启动器没有可见窗口，真实窗口是 `mintty.exe`；曾因只按启动器身份匹配不到而长期显示“等待应用”，无法进入卡片。R22 的身份映射和 `mintty` 自绘规则修复了这一点。
5. **裁剪只是 region，不会自己变成 CardDesk 控件**：`SetWindowRgn` 只截可见/可点区域；对于 `CustomChrome=false` 的窗口，原生标题栏仍在，CardDesk 也不会绘制自己的标题栏。因此不是“隐藏了原生栏”而是“允许原生栏存在”。
6. **详情模式强制取消裁剪**：`RepositionAll` 在 `_viewMode=="detail"` 时将 `CropTitlebar=false` 且 `PositionManaged` 的 detail 分支清除可见性 mask；对本来保留 caption 的原生窗口，detail 时原生栏仍可见。

## 3. 自定义与原生两种接管的差异

| 项目 | `CustomChrome=true` | `CustomChrome=false` |
|---|---|---|
| 捕获样式 | `ApplyCustomChrome` 清除 `WS_CAPTION/WS_THICKFRAME/WS_MINIMIZEBOX/WS_MAXIMIZEBOX/WS_SYSMENU/WS_MAXIMIZE/WS_MINIMIZE`，加 `WS_POPUP/VISIBLE/CLIPCHILDREN/CLIPSIBLINGS`；保留原状态供恢复 | 只尝试 `EnableDarkTitlebar`，不改 caption 基本结构 |
| 位置补偿 | 自定义头部占位：focus/desktop 的 target 会按 client insets、42*DPI 顶条补偿；`CropTitlebar` 时 target.Top -= strip | 原生窗口外边矩形直接置于 `DeskGeometry.BodyRect(card, treatAsCustom:true)` 对应区域，caption 算在卡内；`ClipRect` 取卡片 body，做圆角 region |
| 顶部栏可见 | 系统 caption 已去掉；桌面由 CardDesk 画图标、标题、类别、切换、添加、关闭；`CropTitlebar=true` 时 region 从 `strip` 起裁掉前 42*DPI | 系统标题栏显示在卡内；CardDesk 不画卡头 |
| 关闭入口 | CardDesk 自绘叉号 → `WindowControlRequested(Close)` → `OnWindowControl` → `RemoveCardAt` | 应用原生关闭按钮或应用自身菜单/快捷键；CardDesk 没有显式关闭事件订阅 |
| 恢复 | `Restore` 还原样式/ExStyle、framechanged、原始 placement | `Restore` 清 region、还原深色标题栏偏好、原始 placement；不逆向改自定义 caption |

**源码文档自我修正**：`WindowManager.cs` 的自绘 chrome 注释仍写“do not have both WS_CAPTION and WS_THICKFRAME”，但实际最后判断只看 `WS_CAPTION`，并在上方承认固定尺寸对话框也保留原生栏。以实现为准，不沿用旧注释。

## 4. 几何真相与“露栏”的次级风险

- 头部裁剪高度是固定值 `42 * GetDpiForWindow/96`；如果应用原生标题栏/工具栏更高或自己保留额外控制行，固定 strip 会露边或裁错。
- `PositionManaged` 的圆角 region 用 `target` 局部坐标算；`Native.GetWindowRect`、`TryGetClientScreenRect`、DPI 缩放三者混用。不同 per-monitor DPI/多显示器时易出现偏移，尤其非 DPI-aware 应用。
- `ShouldBlockManagedMouse` 对所有 `_managed` 统一按 `GetWindowRect` 右上 `(rect.Right-98..-40)*scale`、顶部44*scale 拦截最大化按钮带和双击。它并不调用应用的 `WM_NCHITTEST`，也不理解自绘按钮布局；可能误伤原生标题栏附近正常点击，也可能挡不到别的自绘标题栏。
- 若自定义应用自己重设样式/再次绘制 caption，当前守护只检查 `IsZoomed` 并还原，不重新断言 `ApplyCustomChrome` 的风格，因此存在反弹风险。提权窗口/UIPI 也无法从普通权限进程改样式。

## 5. 特殊类别的现状与建议

| 类别 | 现状 | 风险/结论 |
|---|---|---|
| Electron/Chromium（Edge、VS Code 等） | 自绘头，裁剪 42 DIP；有历史截图 pass | 成熟路径，但仍依赖固定 strip；原生菜单可能另开 |
| Qt QWindow（微信等） | 自绘头；历史实测裁剪 | 登录窗/主窗切换 HWND、self-drawn 控件、固定 natural size 需继续适配 |
| Git Bash（`git-bash.exe` → `mintty.exe`） | R22 起身份映射加入 `mintty`，`mintty` 类按自定义接管 | 实机确认进入中间卡、显示终端文本与 CardDesk 切换/添加/关闭按钮；历史上多个隐藏 mintty 仍会被最近应用实例统计计入 |
| 经典控制台 PowerShell/`cmd.exe` | 当前源码改为 custom 并剥 caption | `[未验收]`：控制台是 conhost 子系统，自改样式/缩放可能光标错位、重排异常；仓库已有 R19 试验记录但不能当完成；**不建议继续在 `ConsoleWindowClass` 上暴力剥框作为通用方案** |
| Windows Terminal (`CASCADIA_HOSTING_WINDOW_CLASS`) | 原生栏 | 若目标统一 CardDesk 顶部栏，必须单独做宿主内嵌/终端控件或声明例外 |
| UWP `ApplicationFrameWindow` | 原生栏；无 AUMID 拒绝匹配 | 不应强行按普通 HWND 改；应做宿主级适配或显式例外 |
| 普通 WPF/WinForms/经典 Win32 | `WS_CAPTION` → 原生栏 | **这是现在大量露原生栏的主要来源**；需决定“全部接管”还是“明确例外并一致呈现” |
| 无边框 Tauri/自定义壳 | 可能由第6行归 custom | 需实际截图验证 42 DIP 与圆角 |

### 建议 `[建议]`

1. 明确产品规范：CardDesk 卡片内**只允许一种顶部控制栏**，要么全定制，要么明确兼容例外并隐藏重复交互。不能一边保留原生 caption，一边仍把不可见的 CardDesk 卡头 hit 区域当作可用操作。
2. 把布尔值 `IsNativeFramedWindow` 升级为可观测的 **ChromePolicy**：按进程身份/类/窗口特性产生 `CustomManaged`、`NativeEmbedded`、`UnsupportedNeedsDialogHost` 等 profile，并写日志 `matchedRule`；不要在多个位置重复独立判断。
3. 经典 Win32 若要统一，至少先验证 `SetWindowLongPtr` 成功、目标/客户区大小、任务栏 presence、键盘/鼠标焦点；对 UWP、控制台、提权类给出显式 fallback UI（例如卡片内显示“不接管系统标题栏”而不是假装已接管）。
4. 几何用实际 `GetClientRect + ClientToScreen/DwmGetWindowAttribute(EXTENDED_FRAME_BOUNDS)` 拟合，不硬编码标题栏 42；把裁剪规则做成截图/区域测试。
5. 停止用超时外发送随机 F11/Win 键作为唯一兜底；应为每类窗口加真实退出全屏/恢复卡片的确认机制。

验收覆盖详见 [07-roadmap-and-acceptance.md](./07-roadmap-and-acceptance.md)。
