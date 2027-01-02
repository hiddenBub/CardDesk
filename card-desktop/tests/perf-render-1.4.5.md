# CardDesk 1.4.5 性能、动画与渲染修复记录

日期：2026-12-31 ~ 2027-01-01  
环境：Windows 10/11 x64，单屏 2560×1600 @150%，Release 构建  
对照：修复前安装版 CardDesk 1.4.4（启动于 21:29）与新安装的 1.4.5

## 一、修复前实测

CardDesk 主进程：

- 可见空闲 10 秒采样：CPU 14.3%（单核口径），WS 127.5MB，Private 246.4MB，30 线程 / 1043 句柄。
- `perf`（199.1 秒窗口）：`renders=192 (1.0/s)`、`shellInv=193`、`tickAvg=40.672ms`、`metrics=4.054ms`、`notify=11.035ms`、`recent` 单次核心 153ms + 候选枚举 320ms、`dshBg=65 (avg 40.4ms)`、`alloc=1255.5MB`（累计）、Gen2 56 次、GC pause 1192.5ms。
- `recent` 每约 30 秒在 UI 线程做两次 `EnumWindows`，一次约 470ms；`tray` 每次扫出 336 个重复项；每秒无条件整壳失效重绘。
- DSH 活跃会话每轮解压都产生约 160MB LOH 分配（见下）。
- 后台子进程：常驻 PowerShell 通知监听 helper，生命周期均值约 6.9%（另一窗口 2–7%），WS 约 95MB，Private 约 72MB。

动画/渲染日志：

- 卡片内切换：`ApplyConfig` 约 0.7–1.7 秒；翻转覆盖层在动画完成后 0.81–3.55 秒才关闭，遮住真实窗口与选中框动画。
- 选中框：普通选中 334–352ms，切换期间 625–1897ms。
- 整页覆盖层：旧页静帧 → 滑动完成总时长 1.61–1.65 秒，滑动 435–450ms，其中 `Background` 队列 + 140ms 固定预暖导致约 1.1 秒定格。
- 设置窗口：`dialog open` → `open animation start` 约 832–1876ms，一次 300ms 动画实际 967ms。
- 4–5 张卡时 `count / 3` 整除导致第 2 页不可达。

## 二、根因与修复

### 1. 空闲 CPU / 内存

- 微信音频回环原实现只要 `Poll(false)` 被调用就 `Start()`，空闲时持续采集系统音频并解析/丢弃。现在 `gateActive=false` 立即 `Suspend()` 释放回环设备，静音后 250ms 防抖再启动。实测 `spectruminfo`：`running=False frames=0 bytes=0`。
- 通知监听从每秒/2 秒轮询的 PowerShell 改为编译版 WinRT helper（`tools/NotificationHelper`，随发布包部署；PowerShell 仅保留开发回退）。helper 降至约 54MB、单独基准 0.8% 单核；主进程通过 `kind=compiled` 启动。
- 最近应用刷新：`TouchRecentApp`/前台切换/通知只更新现有指示（O(最近项)）；周期全量扫描由 30 秒改为 180 秒、单次 `EnumWindows`、过渡/模态期间跳过。
- 托盘：按稳定 ID 去重（336 → 约 29 项）；后台扫描 120 秒 → 600 秒；启动时构造与 `Start` 的两次强制扫描合并为一次。
- 指标采样：PDH CPU/内存/电量从每秒改为 3 秒。
- 音频会话枚举：1.6 秒 → 3 秒；微信 PID 快照 5 秒 → 30 秒；告警路径不再读取峰值/拼接状态字符串。
- 内存维护：移除 UI 线程上的每 5 分钟强制 Gen2 执行；改为启动 5 分钟后才开始、在后台线程 `Optimized` GC + `TrimWorkingSet`，在过渡/模态/切换期间跳过。

### 2. DSH 指标解析（本次最大内存修复）

`ZstdSharp.Decompressor.Unwrap(span)` 会按活动会话 zstd 帧声明的约 164MB 最终大小分配临时缓冲，而当前实际只解出约 6MB；每次解析约 160MB LOH 分配，是 Gen2/Private 增长主因。改为：

- `Utf8JsonReader` + `ReadOnlySpan<byte>` 低分配逐行解析，保留字段乱序、BOM/CRLF、坏行恢复、usage 求和与状态判定语义；
- 使用 `Decompressor.TryUnwrap(src, destinationSpan, out written)` 并复用 8MB 起始的目标缓冲区，按实际大小增长，上限 64MB；
- 连续相同状态的正常解析日志限流至每 60 秒一次。

真实会话探针：`Unwrap(span)` 分配约 166MB；`TryUnwrap` 到 8MB 复用缓冲区分配 0MB 且结果一致。1.4.5 的 `perf` 窗口 `allocInterval` 降至 1.9MB / 28 秒（此前同负荷窗口约 785MB / 73 秒）。

### 3. 动画卡顿与渲染

- 移除 Tick 末尾无条件 `_view.RefreshShell()`：按可见状态签名（布局、卡片、顶栏文本、最近应用、消息、底栏状态、周期倒计时等）仅在变化时重绘；桌宠动画走自己的定向失效路径，不触发整壳重绘。
- 选中框从整壳 `OnRender` 移到独立 `DrawingVisual` 图层，由 `CompositionTarget.Rendering` 驱动，不再每帧重画整屏。
- 卡片翻转/整页覆盖层从 15ms `DispatcherTimer` + 整窗重绘改为 vsync `CompositionTarget.Rendering`。
- 卡片翻转覆盖层不再等待整条 `ApplyConfigurationAsync` 与额外 320ms：切换完成 + 140ms，或动画结束 + 260ms 硬上限；同时修复 `Close` 早于窗口就绪的残留竞态、双面翻转 90° 中点空白帧、背景色不一致。
- 整页覆盖层：快照 0.5× → 0.75×；在 `Render` 优先级启动滑动、固定 `Thread.Sleep` 改为可取消的 40ms 预热；关闭后恢复主窗口 z-order（与翻转一致）；快速连续翻页不再在旧覆盖层仍在屏时截屏。
- 设置窗口：不再首帧后替换整个 Content 重新布局；根树直接挂载并以 0→1 淡入；关闭开始后迟到的 `ContentRendered` 不再反向覆盖关闭动画。
- 修复 `ChangePage`/`GoToPage` 页数计算：`Count / 3` → `(Count + 2) / 3`。
- `WindowManager.Position` 在同几何且同裁剪模式下跳过重复 `SetWindowPos`/`SetWindowRgn`，保留真实几何变化时的更新。

## 三、1.4.5 实测

安装版 1.4.5，可见空闲 25 秒采样：

| 指标 | 修复前（1.4.4） | 修复后（1.4.5） |
|---|---:|---:|
| CardDesk CPU（单核口径） | 14.3% | **6.9%** |
| 通知 helper CPU（同窗口） | 约 2–7%（均值约 6.9%） | **2.9%**（单独基准 0.8%） |
| CardDesk WS（例行维护前） | 127.5MB | 239.0MB |
| CardDesk Private（例行维护前） | 246.4MB | **179.1MB** |
| CardDesk WS（维护后） | 约 105–127MB 锯齿 | **45.3MB** |
| CardDesk Private（维护后） | 约 181–255MB 且持续上升 | **187.5MB** |
| 通知 helper WS | 约 95MB | **约 54MB** |

`perf`（28.0 秒窗口，空闲可见）：

- `renders=5 (0.2/s)`、`shellInv=6`（修复前 1.0/s，且每秒无条件重绘）
- `tickAvg=6.559ms`（修复前 40.672ms，约 -84%）
- `metrics=0.679ms`、`notify=1.963ms`、`tray=0.003ms`、`guard avg=0.599ms`
- `dshBg=9 (avg 3.850ms)`、`allocInterval=1.9MB`、`managed=16.8MB`
- 空闲 `spectruminfo`：`running=False frames=0 bytes=0`

动画时序：

- 同卡切换应用：翻转动画 416/444ms；`ApplyConfig` 393–406ms、激活约 81–122ms；覆盖层在动画完成后 **321/222ms** 关闭（旧版 810–3547ms）；无冻结整壳。
- 选中框：335ms、360ms（旧版切换场景 625/1367/1494/1897ms）。
- 整页切换（临时 6 卡测试后已恢复 3 卡设置）：`pageCount=2`，旧页覆盖层 shown → slide start 635ms → slide 464ms → closed，总计 **1.149 秒**（旧版 1.61–1.65 秒）；页切换后主窗口置底/壁纸正常。
- 设置窗口：打开动画 start 延迟约 **600ms**（旧版 832–1876ms），动画 306ms，关闭约 233ms；截图确认界面完整绘制。

## 四、验证与限制

- `dotnet build -c Release`：0 warning，0 error。
- 规则测试：**132 passed, 0 failed**（新增 DSH-05..10 字段乱序/坏行/usage/审批/嵌套伪字段测试）。
- Release 打包成功：`artifacts/CardDesk-1.4.5-win-x64.zip`，安装器 SHA-256 校验通过并安装到 `%LOCALAPPDATA%\\Programs\\CardDesk`。
- 以普通桌面上下文（CUA 启动）复测了主界面、三卡渲染、设置、卡片翻转、选中框、整页切换、DSH 顶栏数据与安装版 helper。
- 测量期间主机正被 WeChatAppEx（约 3 核）和 DSH 多进程占用，CPU 为进程单核口径且受系统负载影响；helper 单独基准 0.8%，同窗口 2.9%。
- 桌宠/托盘/DSH 等数据在常规使用下仍会按设计低频刷新；未改变 DSH 15/60 秒解析节奏与 AI 功能语义。
- 真实鼠标点击未作为最终断言手段（桌面输入 helper 受当前前台/权限隔离限制），动画与界面路径通过应用原生命令、日志与 freefall 截图验证；测试期间临时添加的空卡页已删除并恢复原始 3 卡设置。
