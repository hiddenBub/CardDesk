# CardDesk 1.4.7 录屏复核：卡片内切应用闪屏真正根因

## 背景

1.4.6 之后用户反馈闪屏仍存在，并提供了手机录屏（1280x720，30fps，65.73s）。本次以手机录屏 30fps 逐帧取帧并和 `%LOCALAPPDATA%\CardDesk\carddesk.log` 对齐，不再只依赖单张截图。视频时间约等于日志时间减 14.6s，录屏内 4 次切换与日志一一对应：

| 视频时间 | 日志时间 | 切换 | 结果 |
| --- | --- | --- | --- |
| 13.7–14.0s | 01:16:28.19–29.03 | DSH → 微信 | 棱柱翻转正常 |
| 23.17–23.4s | 01:16:37.70–39.67 | 微信 → DSH | 翻转后出现 DSH 整窗白屏（约 0.4s）；同时背景/顶栏丢 1 帧 |
| 41.8–41.9s | 01:16:56.24–57.09 | DSH → 微信 | 正常 |
| 52.5–52.7s | 01:17:07.02–09.42 | 微信 → DSH | 这次撤层时 DSH 已重绘完成，白屏不明显；背景/顶栏仍丢 1 帧 |

## 逐帧证据

手机录屏的 `微信 → DSH`（视频约 25.0s，对应日志 01:16:39.6）：

- `artifacts/carddesk-perf/evt2-cut.jpg` / `evt2-38s`：`f0066/f0067` 仍是真实 DSH 内容；`f0068`（25.033s）左卡变为整块空白白屏，同时 **CardDesk 背景、顶栏、卡片圆角边框全部消失，露出 Windows 桌面壁纸和桌面图标**；`f0070`（25.1s）出现 DSH 顶栏但内容仍白；`f0076`（25.3s）仍白；`evt2-reload.jpg` 显示约 25.57s 前内容恢复，白屏总计约 0.4s。
- 对手机录屏顶栏区域逐帧统计，4 次切换的覆盖层关闭时刻（视频约 14.40、25.03、42.43、54.73–54.77s）都出现 1 帧亮度尖峰，说明背景丢失不是 OBS 特有现象，而是真实闪屏的一部分。
- `evt4-07s`：第二次 `微信 → DSH`（视频约 52.5s）在翻转期间显示真实 DSH 目标面，覆盖层关闭较晚（1.2s 超时后又延迟 0.56s 才关闭），真实 DSH 已经重绘，所以这次白屏不明显，但顶栏仍有 1 帧尖峰。

## 根因

1. **DSH 白屏**：卡片内切应用时，旧应用被 `ParkOffscreen` 移到屏幕外，切回时 `ApplyConfigurationAsync` 重新 `Attach` 并改变窗口样式/重新定位。DSH（Chromium/WebView2）离开屏幕或重新附加后需要重载，实测激活后约 1.5–1.7s 内容区仍为空白白屏；1.4.6 的 `target surface` 轮询在 1.2s 超时后撤下覆盖层，恰好露出空白窗口（若真实窗口在超时前后刚好重绘完成，就不明显，因此表现为时有时无）。
2. **背景/顶栏丢 1 帧**：`CardPrismOverlayHost.Closed` 里无条件调用 `RestoreBackdropOrder()`，内部 `SetWindowPos(_backdropHandle, HWND_BOTTOM, …, SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE)`。在最顶层覆盖层销毁的同一时刻重新置底背景窗口，DWM 会有约 1 帧没有合成不透明背景，露出桌面壁纸/桌面图标。整页过渡 `PageTransitions` 的覆盖层关闭也有同样调用。
3. **DSH 抓图不含浏览器顶栏**：`PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT)` 抓到的 DSH 内容没有 Chromium 浏览器顶栏（实测 `printwin-dsh-top.png` 与 `screen-dsh-top.png` 对比；窗口是单个 `Chrome_WidgetWin_1`，子窗口 `Chrome_RenderWidgetHostHWND` 的 `PrintWindow` 也抓不到顶栏，flag 0 只会得到全白）。撤层瞬间顶栏补入会产生约 40px 的纵向小跳变。

## 1.4.7 修复

1. **暖停放（解决白屏）**
   - `DeskController.ModeConfig.cs`：切应用时，旧应用不再立即 `ParkOffscreen`，而是在桌面三卡/聚焦视图保持原位、被新应用遮挡；记入 `_warmParked`/`_warmParkBodies`/`_backgroundParked`，不移动、不改变样式。切回时从 `_backgroundParked` 找到并 `reuse-parked` 复用已附加的 `ManagedWindow`，不再重新 `Attach` 样式，Chromium/WebView2 保持已渲染表面。
   - `DeskController.WindowLayout.cs`：`SynchronizeWarmParkedWindows` 改为比较“暖停放时记录的卡片 DIP 区域”与“当前布局中该槽位卡片 DIP 区域”（`TryGetWarmParkBody`），而不是比较两个窗口的外框矩形——WeChat 的 Qt 外壳与 DSH 的 Chromium 外壳在相同卡片内有不同的隐形内边距，旧比较会导致暖停放后立即被冷停放。focus/detail/翻页/分栏导致卡片区域变化或槽位消失时才冷停放。
   - `DeskController.cs` / `DeskController.Lifecycle.cs`：新增暖停放集合与区域记录，恢复/退出时清理。
2. **目标画面判定与等待（解决“撤到空白窗口”）**
   - `WindowSurfaceSnapshot.cs`：`HasVisualContent` 只采样内容区（去掉外框和顶部标题条），要求颜色数≥3 且亮度方差≥12；标题栏 + 白底的空白窗口不再被误判为有内容。
   - `CardPrismOverlayHost.cs`：目标被判定为空白时不再在 1.2s 直接放弃，而是从首次观察到空白起最多再等 `MaxBlankWaitMs=2200ms`；`PrintWindow` 本身失败仍按 300ms 回退。日志补充 `lastCapture=content|blank|printwindow-failed`。
3. **背景丢帧（解决整桌 1 帧闪屏）**
   - `DeskController.CardTransitions.cs`、`DeskController.PageTransitions.cs`：覆盖层 `Closed` 里由无条件 `RestoreBackdropOrder()` 改为 `EnsureBackdropBehindApps()`，只有守护真实发现背景窗口压住受管应用时才重新置底。背景可见性检查保留。
4. **收尾淡出（弱化 DSH 顶栏小跳变）**
   - `CardPrismOverlayWindow.cs`：改为 `AllowsTransparency=true` 的分层窗口（窗口背景透明、由 `PrismFaceView` 绘制圆角深色底）；目标画面落位并保持 50ms 后，用约 150ms 将 `Opacity` 从 1 降到 0 再关闭（`FadeOutAndClose`）。动画阶段不变。目标没有启动快照时的滑出回退保留。

涉及文件：`CardPrismOverlayHost.cs`、`CardPrismOverlayWindow.cs`、`WindowSurfaceSnapshot.cs`、`DeskController.CardTransitions.cs`、`DeskController.PageTransitions.cs`、`DeskController.ModeConfig.cs`、`DeskController.WindowLayout.cs`、`DeskController.cs`、`DeskController.Lifecycle.cs`、`CardDesk.csproj`（版本 1.4.7）、`README.md`、`docs/05-visibility-restore-and-compatibility.md`。

## 验证

### 构建与规则测试

- `dotnet build card-desktop\CardDesk.csproj -c Release`：0 warning / 0 error。
- `dotnet run --project card-desktop\tests\CardDeskRuleTests\CardDeskRuleTests.csproj -c Release`：`RULE TESTS: 132 passed, 0 failed`。

### 日志（最终安装版 1.4.7，03:36:20–03:37:04 验证录制）

4 轮（8 次）`DSH ↔ 微信`：

- `CardPrism: start` = 8；`target surface ready ... snapshot=True` = 8（waitMs 96–115ms）；`fallback` / `slide-away` = 0。
- `ApplyConfig: reuse-parked` = 8；`warm-park` = 8；`WarmPark: cold-park` / `park-old` = 0。
- `CardPrismOverlay: fade-away reveal` = 8，全部在目标画面 ready 后（`waitMs` 96–115ms）才进入淡出；关闭后无 WARN/ERROR。

### OBS Studio 录制与逐帧结果

- OBS Studio 33.1.0。默认显示器捕获输出全黑（OBS 默认用 NVIDIA GTX 1650，显示器在 AMD Radeon 核显上）；按 `user.ini [Video] AdapterIdx=1` 切到 AMD Radeon 后显示器捕获正常（源尺寸 2560x1600）。录制分辨率 1280x800、30fps、x264 CRF14，输出到 `artifacts/carddesk-perf/obs/`。
- 通过 OBS WebSocket 添加 `Display Capture`（Scene）并控制 StartRecord/StopRecord；控制过程日志见 `artifacts/carddesk-perf/obs-recording-session-fade2.txt`。
- **最终验证录制**：`artifacts/carddesk-perf/obs/2027-01-01 03-36-20.mkv`（另转 `artifacts/carddesk-perf/CardDesk-1.4.7-OBS-verification.mp4`，1280x800，约 41.83s，1255 帧）。4 轮共 8 次双向切换。
  - 卡片内容区（每帧 390x640 像素区域）统计：整窗纯白/均匀空白（mean>230 且 std<18）帧数 = **0**；`white%>94` 的 95 帧全部是录制开头 0–3.13s 的 DSH 正常白色页面，std≥34，有文字/图标内容，不是空白帧。
  - CardDesk 背景/顶栏区域（每帧 400x30 顶栏）统计：背景/顶栏消失事件 = **0**（修复前旧代码在同一录制方式下 6 次切换抓到 3 次背景消失；手机录屏 4 次切换全部有顶栏亮度尖峰）。
- 逐帧图：
  - `artifacts/carddesk-perf/CardDesk-1.4.7-obs-wechat-to-dsh.jpg`：8.40s 微信 → 8.63s 翻转中 → 8.80s 真实 DSH 目标面 → 9.90–10.03s 淡出收尾 → 10.30s 真实 DSH（顶栏平滑出现，无白屏）。
  - `artifacts/carddesk-perf/CardDesk-1.4.7-obs-dsh-to-wechat.jpg`：DSH → 微信的棱柱翻转与落位。
  - `artifacts/carddesk-perf/CardDesk-1.4.7-obs-close-full.jpg`：9.83–10.20s 全屏连续帧，CardDesk 顶栏/背景/卡片圆角边框全程在，不再露出壁纸。
  - `artifacts/carddesk-perf/CardDesk-1.4.7-OBS-verification.mp4`：最终安装版 1.4.7 的完整 OBS 录屏。

### 安装包

- `artifacts/CardDesk-1.4.7-win-x64.zip`：21,063,697 bytes，SHA-256 `6D4039004D45C1845D2898C18AB9CFBDDE318F6D2A00E1757F9B2585394C2990`。
- 安装后 `%LOCALAPPDATA%\Programs\CardDesk\CardDesk.dll` 的 SHA-256 为 `B7B01FD6E92EFF5B9ABE3249458F5E08B7A1FBADE4F5A05D339CCA729593FD16`，与验证录制所用构建以及 `artifacts/CardDesk-1.4.7-win-x64/app/CardDesk.dll` 的 SHA-256 完全一致。
- 最终运行状态：三卡桌面，顶部应用为 DSH（`final-desktop-1.4.7.jpg`）。

## 说明与未验证项

- DSH 的 Chromium 浏览器顶栏无法被 `PrintWindow` 抓取（已尝试 flag 0/1/2、窗口 DC BitBlt、子窗口 `Chrome_RenderWidgetHostHWND`）；因此覆盖层目标面展示的是 DSH 页面内容，真实顶栏在淡出阶段并入。淡出把约 40px 顶栏的补入摊到约 150ms，逐帧差异明显小于硬切。
- 整页过渡 `DeskController.PageTransitions.cs` 同步改为 `EnsureBackdropBehindApps()`，但当前三卡 4/4/4 布局只有一页，未能在实机走查整页滑动的背景丢帧；改动与棱柱覆盖层完全同构。
- focus 模式内切应用时的暖停放仅在早先代码状态中有一次日志验证（当时因旧外框比较被立即冷停放），本次最终验证集中在用户录屏的桌面三卡布局；当 focus/detail/翻页使卡片区域变化时，暖停放窗口会按设计冷停放，之后再切回可能仍会经历冷窗口重绘。
- 录制期间主机由微信、DSH、OBS 同时占用，OBS 日志有 2.4% 渲染丢帧；逐帧验证对 30fps 录制中的每个已编码帧执行，未覆盖 OBS 丢掉的亚帧时刻。手机录屏与两次修复前 OBS 录制均已检出背景消失，因此该结论对故障路径是有区分度的。
