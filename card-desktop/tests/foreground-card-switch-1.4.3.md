# CardDesk 1.4.3：前台应用切回卡片、跨屏跟随与过渡动画

日期：2026-12-31　版本：**1.4.3**　安装方式：发布包升级安装到默认目录（非管理员）

## 问题与根因

- 用户报告：C2 同时绑定 Edge 和微信、当前显示 Edge 时，从 C3 切到微信不会把微信拉回 C2，也不会高亮 C2。
- 代码根因：`DeskController.UpdateSelectedCardFromForeground` 只按进程匹配当前 `_managed` 列表，并要求目标卡片已经位于 `VisibleCardIndices`；它只更新高亮，不切换卡片顶层应用，也不把同卡绑定但当前未显示的窗口从停放位置拉回，更不会跨屏幕跟随。`WindowManager.ApplyCustomChrome` 会把托管窗口设为 `WS_POPUP`，后台绑定窗口停在屏幕外，因此切换到它时用户看不到窗口。
- 另确认：系统 Alt+Tab 本身没有被 CardDesk 拦截；真实 SendInput 能打开 `Task Switching` 并切换前台应用。实际缺陷是上述“前台窗口归属与卡片显示状态不同步”。

## 实现

- 新增 `ForegroundCardSwitchPolicy.FindHomeSlot`：用真实前台 HWND 的候选信息和 `ApplicationWindowResolver.Score` 只在各卡片的 `BoundApps` 中查找归属；未绑定应用、本地桌宠不参与，管理员窗口不会被尝试接管。
- `TryActivateBoundAppForForeground`：当目标卡片顶层应用不同或前台窗口实例不同时，记录 `_preferredInstanceHandle/_preferredInstanceKey/_preferredInstanceSlot`，通过 `ApplyConfigurationAsync` 把该实例拉回所属卡片、停放旧窗口、保存绑定并高亮目标卡片。当前卡片的已显示窗口走原高亮路径；已在当前卡片但在其它屏幕或被当前布局隐藏时走 `SelectCard` 翻页。
- 启动时记录初始前台窗口，在它真正变化前不把启动前已激活的窗口误当成用户切换，避免覆盖保存的卡片顶层应用和页面。
- 切屏动画：`DeskController` 在 190ms 内用三次缓出、30 DIP 水平位移移动新页原生窗口；`DeskView` 对卡片框架、分隔条、桌宠和圆角遮罩应用同一水平偏移；前进从右滑入，后退从左滑入。滑动期间原生窗口位置/裁剪区域和自绘卡片保持同一偏移坐标系。
- 设置窗口动画：打开时在首帧渲染后淡入、0.985→1 缩放、12→0 DIP 位移；关闭（保存、取消、命令关闭和失焦自动关闭）先淡出、缩小到位移后真正 `Close`，保持原有 `Closed`/`Result` 语义。

## 验证

- 规则测试：`126 passed, 0 failed`（新增 `FG-01..05`）；Release `-warnaserror` 0 警告 0 错误。
- 同卡非显示应用：选中 C3 后把屏幕外微信窗口 `0x790B0C`（原位置 `-21376,-21333,-20834,-20426`）切到前台；日志出现 `ForegroundApp ... slot=1 ... topChanged=True instanceChanged=True -> pull-to-card`，窗口被拉到 C1 区域 `21,66,563,972`，C1 顶层应用变为微信，自检 `当前高亮卡: C1[微信]`，旧 DSH 窗口被停放而非关闭。
- 跨屏跟随：临时六卡配置把微信绑定到第二屏 C4（其余卡片保留原应用）；切到微信后日志 `ForegroundApp ... managed-slot=4 page-switch`、`Page: 屏幕二 ... selected=3`，`CurrentPage=1`，自检 `当前高亮卡: C4[微信]`，微信窗口进入 C4 区域 `21,66,1686,972`（第二屏只有 C4 非空，因此单卡全宽）。随后 `prevpage` 可返回第一屏并恢复 DSH 可见。
- 切屏过渡：前进/后退日志均出现 `PageSlide: start dir=1/-1 distance=30` 与 `PageSlide: complete`；切屏过程中新页原生窗口与自绘框架共享偏移。未录制逐帧视频，验证依据为动画开始/完成日志、窗口最终位置与页面/高亮状态。
- 设置动画：打开日志 `Settings: open animation start/complete`（本次约 259ms）；失焦自动关闭日志 `close animation start/complete`（约 148ms）后 `dialog closed accepted=False`，窗口消失且 CardDesk 存活；命令关闭同样经过动画并正常关闭。
- 正式安装：`1.4.3.0`，普通权限，pid **45792**；自检 `版本: 1.4.3`、高亮 `C1[dsh]`、`three`、3 卡、任务栏已隐藏、空消息集；用户原始配置恢复为 C1 `dsh`（绑定 dsh、任务管理器、微信）、C2 `msedge`（绑定 msedge、desktop-pet）、C3 `microsoft.windows.explorer`，`page=0`、`custom`、`theme=dark`、`language=zh-CN`，settings SHA-256 `CEB9AED46B4536462E5D4F8B405862393E8D31D56ECBF169D6B7449C875FFC78`。最终正式版再次实测 C1 顶层 `dsh → 微信 → dsh` 后该哈希完全恢复。
- 健康回归：`HC-01..12 ALL PASS`；ZIP 沙盒安装/卸载 `PKG-01..10 ALL PASS`。

## 最终交付

- 发布包：`artifacts/CardDesk-1.4.3-win-x64.zip`，**14,651,722 字节**，SHA-256 `0F880865203F35AE0FCAB3E73AD4C41DC73ABF57D5872C7430D967F63DAB09ED`。
- 发布负载、dist 与正式安装的 `CardDesk.dll` SHA-256 均为 `1584A7FA91228950B3F96DA7771F4F49145F74BF4BDA9BA44D26DD55C00E0FC7`；文件版本 `1.4.3.0`。
- 限制：只响应显式绑定到卡片的应用；提权应用受 UIPI 限制不接管；设置窗口构造和首次渲染较慢，打开动画是在首帧渲染后播放，动画本身约 0.26s，但打开前可能出现短暂的深色背景；未对切屏做逐帧视频采集，只验证了动画开始/完成和最终几何/高亮状态。
