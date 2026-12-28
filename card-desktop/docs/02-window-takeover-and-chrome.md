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
| 2 | `NativeChromeClasses`: `CASCADIA_HOSTING_WINDOW_CLASS` | true | false | **R24 后仅剩的原生例外**：Windows Terminal 保留系统标题栏；不再包含 UWP `ApplicationFrameWindow` |
| 3 | `Chrome_WidgetWin_1`（Chromium/Electron/WebView2 外壳） | false | true | `ApplyCustomChrome` 移 caption 系样式；`CropTitlebar=true` 裁掉自绘 42 DIP 顶条 |
| 4 | `IsSelfDrawnQtClassName`: `Qt5*`/`Qt6*` 且类名含 `QWindow` | false | true | 微信等 Qt 自绘壳按自定义接管并裁剪 42 DIP |
| 5 | `mintty`（Git Bash 的真实终端窗口） | false | true | 自绘客户端；CardDesk 自绘卡头并提供切换/添加/关闭；`git-bash.exe` 启动器本身无窗口，身份映射另加 `mintty` 进程模式 |
| 6 | `ApplicationFrameWindow`（UWP/打包应用，如 Calculator、Settings） | false | true | **R24**：不再按原生宿主豁免；`ApplyCustomChrome` 去真实 caption，按 `ApplicationFrameInputSinkWindow` 实测的 `CropTitlebarDip`（本机 Calculator 32.67 DIP @150% DPI）裁掉应用自绘标题行，CardDesk 卡头在图上方；原生 `ApplicationFrameTitleBarWindow` 子窗被窗口 region 覆盖，不再显示最小化/最大化/关闭 |
| 7 | 其他所有普通顶层窗口（含经典 Win32 `WS_CAPTION`、Notepad、`CabinetWClass` 资源管理器/控制面板、WPF、WinForms、固定尺寸对话框） | false | true | **R23**：`ApplyCustomChrome` 去掉真实非客户区 caption，CardDesk 卡头提供唯一顶部控制栏；经典窗口不做 42 DIP 裁剪，`FitClientToTarget=false` 保留其菜单栏/状态栏位于 CardDesk 头部下方 |

> `Attach` 中 `CustomChrome = !IsNativeFramedWindow(...)`。R24 起 `IsNativeFramedWindow` 仅在 `CASCADIA_HOSTING_WINDOW_CLASS` 返回 true；普通窗口、经典 Win32 与 UWP `ApplicationFrameWindow` 全部由 CardDesk 接管。经典控制台分支返回 false 仍只是“不按原生框架处理”的判定，**不是**控制台已经可靠的证据。

### R23/R24：为什么之前应用露出原生顶部栏，现在如何处理

- **R22 及之前**：`IsNativeFramedWindow` 最后用 `hasCaption = (style & WS_CAPTION)==WS_CAPTION` 把典型 WPF/WinForms/经典 Win32/固定对话框都归为原生；`DeskView.DrawCards` 对 `NativeChrome=true` 不画 CardDesk 卡头，所以只剩原生 caption。这是设计上的白名单选择，不是个别漏判。
- **R23 已修复普通经典窗口**：带 `WS_CAPTION` 的经典 Win32/WPF/WinForms/固定对话框全部走 `CustomChrome=true`，清除 caption/边框样式并加 `WS_POPUP`，由 CardDesk 绘制标题/切换/添加/关闭。实机验证了 `CabinetWClass`（控制面板/此电脑）与 `Notepad`。
- **R24 已修复 UWP 宿主**：`ApplicationFrameWindow` 不再列为原生例外，也走 `CustomChrome=true` 并去掉 caption。UWP Calculator/Settings 在 `CoreWindow` 内自己绘制标题行（`ApplicationFrameTitleBarWindow` 只是输入子窗，隐藏它或剥样式不会去掉画面按钮）。`MeasureApplicationFrameTitlebarDip` 以 `ApplicationFrameInputSinkWindow.Top - frame.Top` 实测标题行高度（Calculator 32.67 DIP @150% DPI），`CropTitlebarDip` 取代固定 42 用于该窗口的 `target.Top` 位移和窗口 region 顶部裁剪；截图确认 CardDesk 头部下方直接是 Scientific 工具条，原生最小化/最大化/关闭不再出现。
- **R25 启动器/欢迎窗替换主窗口**：百度网盘先由 `BaiduNetdisk.exe` 创建 `DuiHostWnd`“欢迎使用百度网盘”启动窗，随后由 `BaiduNetdiskUnite.exe` 创建 `Chrome_WidgetWin_1` 主界面。`AdoptPendingTargets` 在槽内托管窗隐藏/最小化且出现另一进程可见候选时，`AdoptReplacement` 用主窗口替换旧窗口；主界面按 Chrome 自绘壳 `CropTitlebar=true` 裁掉 42 DIP 顶条并由 CardDesk 头部承载。实机日志 `Attach ... Chrome_WidgetWin_1 custom=True`、`AdoptReplacement ... old=... (BaiduNetdisk) new=... (BaiduNetdiskUnite)`，截图确认不再悬浮原生主窗口。
- **经典外框与自绘窗口的几何区别**：Chromium/Qt/Console/mintty 等原本就是自绘顶条，`FitClientToTarget=true` 继续用 `CompensateClientInsets`；Chromium/Qt/Console 还按 42 DIP 顶条裁剪。UWP 也使用 `FitClientToTarget=true`（去 caption 后 client origin 对齐窗口顶）并按实测 `CropTitlebarDip` 裁剪自绘标题行。经典 Win32/WPF/WinForms 的 caption 是真实非客户区，去掉后不需要裁剪；`FitClientToTarget=false` 不把客户区顶到 body 顶端，避免 Notepad 的 Win32 菜单栏/状态栏被拉到 CardDesk 头部下面遮住按钮。对应位置/区域检查与圆角遮罩对经典外框改用外层 `GetWindowRect`。
- **鼠标守护已收紧**：`ShouldBlockManagedMouse` 对 `CustomChrome=true` 直接返回 false；只有仍保留原生 caption 的 `NativeChromeClasses`（现仅 Windows Terminal）才按旧坐标拦最大化按钮/双击。否则经典/自绘/UWP 窗口顶部内容的点击会被误拦。
- **仍然露原生栏的显式例外**：仅 `CASCADIA_HOSTING_WINDOW_CLASS`（Windows Terminal）继续保留原生栏；UWP `ApplicationFrameWindow` 已在 R24 统一。Windows Terminal 的标签/标题由其客户端绘制，本轮不强行剥框，需未来做宿主内嵌或明确不支持策略。
- **详情模式**：`RepositionAll` 在 `_viewMode=="detail"` 时仍将 `CropTitlebar=false` 并清 mask；对自绘/UWP 窗口只是不裁顶部条，对原生例外仍显示原生栏。

## 3. 自定义与原生两种接管的差异

| 项目 | `CustomChrome=true` | `CustomChrome=false` |
|---|---|---|
| 捕获样式 | `ApplyCustomChrome` 清除 `WS_CAPTION/WS_THICKFRAME/WS_MINIMIZEBOX/WS_MAXIMIZEBOX/WS_SYSMENU/WS_MAXIMIZE/WS_MINIMIZE`，加 `WS_POPUP/VISIBLE/CLIPCHILDREN/CLIPSIBLINGS`；保留原状态供恢复 | 只尝试 `EnableDarkTitlebar`，不改 caption 基本结构 |
| 位置补偿 | 自绘壳/UWP（`FitClientToTarget=true`）：按 client insets 补偿；`CropTitlebar=true` 时 target.Top -= `CropTitlebarDip`×DPI（默认 42 DIP；UWP 为实测值）。经典外框（`FitClientToTarget=false`）：不补偿，窗口外边界从 CardDesk 头部下方开始，菜单/状态栏保留在卡片内 | 仅原生例外：窗口外边矩形置于 `DeskGeometry.BodyRect(card, nativeChrome:true)` 全卡区域，caption 算在卡内；`ClipRect` 取卡片 body 做圆角 region |
| 顶部栏可见 | 系统 caption 已去掉；桌面由 CardDesk 画图标、标题、类别、切换、添加、关闭；`CropTitlebar=true` 的自绘壳/UWP 从 region 裁掉顶部 `CropTitlebarDip` DIP | 系统标题栏显示在卡内；CardDesk 不画卡头（仅 Windows Terminal 例外） |
| 关闭入口 | CardDesk 自绘叉号 → `WindowControlRequested(Close)` → `OnWindowControl` → `RemoveCardAt`（经典/自绘普通窗口都可用） | 应用原生关闭按钮或应用自身菜单/快捷键；CardDesk 没有显式关闭事件订阅 |
| 恢复 | `Restore` 还原样式/ExStyle、framechanged、原始 placement；R23 实测退出 CardDesk 后 Notepad 恢复 `0x14CF0000`、Edge 恢复 `0x36CF0000`；R24 UWP Calculator 退出后恢复原始 caption 样式/位置 | `Restore` 清 region、还原深色标题栏偏好、原始 placement；不逆向改自定义 caption |

**源码文档自我修正**：早期 `WindowManager.cs` 的自绘 chrome 注释仍写“do not have both WS_CAPTION and WS_THICKFRAME”；R23 后普通经典窗口也走自定义 chrome，其菜单/状态栏由 `FitClientToTarget=false` 保留；R24 起 UWP 也走自定义 chrome 并按实测标题行裁剪。文档以当前实现为准。

## 4. 几何真相与“露栏”的次级风险

- Chromium/Qt/Console 的裁剪高度仍是固定值 `42 * GetDpiForWindow/96`；UWP `ApplicationFrameWindow` 使用 `MeasureApplicationFrameTitlebarDip` 实测值（Calculator 32.67 DIP @150% DPI，经 `CropTitlebarDip`）；经典外框不做此裁剪。实测不到 UWP 标题行时回退 33 DIP。
- `PositionManaged` 的圆角 region 用 `target` 局部坐标算；`Native.GetWindowRect`、`TryGetClientScreenRect`、DPI 缩放三者混用。不同 per-monitor DPI/多显示器时易出现偏移，尤其非 DPI-aware 应用。
- `ShouldBlockManagedMouse` 现在只对仍使用原生框的 Windows Terminal 例外按 `GetWindowRect` 右上 `(rect.Right-98..-40)*scale`、顶部44*scale 拦截最大化按钮带和双击；`CustomChrome=true` 窗口（经典/自绘/UWP）直接返回 false，避免吞掉菜单/工具栏/终端/UWP 标题行的点击。它不调用应用的 `WM_NCHITTEST`；原生例外仍有坐标近似风险。
- 若自定义应用自己重设样式/再次绘制 caption，当前守护只检查 `IsZoomed` 并还原，不重新断言 `ApplyCustomChrome` 的风格，因此存在反弹风险。提权窗口/UIPI 也无法从普通权限进程改样式。

## 5. 特殊类别的现状与建议

| 类别 | 现状 | 风险/结论 |
|---|---|---|
| Electron/Chromium（Edge、VS Code 等） | 自绘头，裁剪 42 DIP；有历史截图 pass | 成熟路径，但仍依赖固定 strip；原生菜单可能另开 |
| Qt QWindow（微信等） | 自绘头；历史实测裁剪 | 登录窗/主窗切换 HWND、self-drawn 控件、固定 natural size 需继续适配 |
| Git Bash（`git-bash.exe` → `mintty.exe`） | R22 起身份映射加入 `mintty`，`mintty` 类按自定义接管 | 实机确认进入中间卡、显示终端文本与 CardDesk 切换/添加/关闭按钮；历史上多个隐藏 mintty 仍会被最近应用实例统计计入 |
| 经典控制台 PowerShell/`cmd.exe` | 当前源码改为 custom 并剥 caption | `[未验收]`：控制台是 conhost 子系统，自改样式/缩放可能光标错位、重排异常；仓库已有 R19 试验记录但不能当完成；**不建议继续在 `ConsoleWindowClass` 上暴力剥框作为通用方案** |
| Windows Terminal (`CASCADIA_HOSTING_WINDOW_CLASS`) | **仍是原生栏例外（唯一一个）** | 若目标统一 CardDesk 顶部栏，必须单独做宿主内嵌/终端控件或声明例外；未在 R24 强行改 |
| UWP `ApplicationFrameWindow`（Calculator/Settings 等） | **R24 已统一为 CardDesk 自定义头部**：去除原生 caption；按实测 `CropTitlebarDip` 裁掉应用自绘标题行（Calculator 32.67 DIP @150% DPI）；走 `CustomChrome=true` 后 `NativeChrome=false` 正常画卡头 | 实机截图验证 Calculator；其他 UWP 应用（Settings 等）标题行高度应由同一实测逻辑适配，仍建议补各应用截图矩阵；已实测 CardDesk 退出后恢复原样式/位置 |
| 普通 WPF/WinForms/经典 Win32（Notepad、CabinetWClass 等） | **R23 已统一为 CardDesk 自定义头部**：真实 caption 被剥掉，不裁剪 42 DIP；`FitClientToTarget=false` 保留菜单/状态栏；鼠标守护不拦自定义窗口 | 实机截图验证 Control Panel（CabinetWClass）与 Notepad（Notepad 类）；WPF/WinForms 由 `CHROME-01` 分类测试覆盖，更多应用类型仍建议补截图回归 |
| 百度网盘（`BaiduNetdisk.exe` → `BaiduNetdiskUnite.exe`） | **R25 已实机验证**：启动窗 `DuiHostWnd` 被隐藏后由主进程 `Chrome_WidgetWin_1` 替换接管，主界面裁剪 42 DIP 并显示 CardDesk 头部 | 启动/欢迎窗本身也是自绘 `DuiHostWnd`；接管替换前有短暂启动画面，主界面显示后由 AdoptReplacement 替换；删除时目标启动器进程也纳入强制收尾 |
| 无边框 Tauri/自定义壳 | 仍归 custom；`CropTitlebar=false` | 需实际截图验证顶部内容/圆角；不要假定都有 42 DIP 顶条 |

### 建议 `[建议]`

1. 明确产品规范：CardDesk 卡片内**只允许一种顶部控制栏**，要么全定制，要么明确兼容例外并隐藏重复交互。不能一边保留原生 caption，一边仍把不可见的 CardDesk 卡头 hit 区域当作可用操作。
2. 把布尔值 `IsNativeFramedWindow` 升级为可观测的 **ChromePolicy**：按进程身份/类/窗口特性产生 `CustomManaged`、`NativeEmbedded`、`UnsupportedNeedsDialogHost` 等 profile，并写日志 `matchedRule`；不要在多个位置重复独立判断。
3. R23/R24 已统一普通经典 Win32/WPF/WinForms 与 UWP `ApplicationFrameWindow` 的 caption 处理；剩余 Windows Terminal 和提权/特殊窗口应给出显式 fallback UI（例如卡片内显示“不接管系统标题栏”而不是假装已接管），不要强行剥框。
4. 几何用实际 `GetClientRect + ClientToScreen/DwmGetWindowAttribute(EXTENDED_FRAME_BOUNDS)` 拟合；UWP 标题行已实测，但 Chromium/Qt 等仍用固定 42 DIP，后续应同样实测；把裁剪规则做成截图/区域测试。
5. 停止用超时外发送随机 F11/Win 键作为唯一兜底；应为每类窗口加真实退出全屏/恢复卡片的确认机制。

验收覆盖详见 [07-roadmap-and-acceptance.md](./07-roadmap-and-acceptance.md)。
