# 里程碑 4（第四批）：内存与重绘 / 循环性能治理

## 测量方法
- 新增 `RenderStats` 与命令 `perf`：输出统计窗口内的 `OnRender` 次数、外壳/桌宠失效请求数、OnTick 及各分段平均耗时、受保护循环（窗口守卫、桌宠刷新）频率与耗时、最近应用刷新次数与明细、后台 DSH 更新次数与耗时、工作集/私有/托管内存、累计分配字节、GC 暂停时间与 Gen0/1/2 次数，随后重置计数器。
- `DeskView` 的 `InvalidatePet` 与新增 `RefreshShell` 都会记录失效来源；控制器内 49 处 `_view.InvalidateVisual()` 改为调用带计数的 `RefreshShell`。
- 所有数字来自本机同一会话下的实机 `perf` 与进程 CPU 采样，不是估算。

## 优化前基线（2026-12-30 10:09，57.5 秒窗口，pid 28440）
- 进程 CPU（30 秒采样）约 **8.6%** 单核。
- `OnTick` 平均 **86.637ms/秒**：
  - `RefreshRecentApps`：52 次，平均 39.477ms/次；
  - `UpdateMetrics`：平均 30.663ms/次；
  - `MonitorNotifications` + `MonitorAudioAlerts`：7.032ms/次；
  - `RefreshTrayItems`：3.435ms/次；`RepositionAll`：3.005ms/次；
  - 窗口守卫 50ms 定时器：14.6 次/秒；桌宠刷新：12.8 次/秒，平均 0.422ms。
- 内存：5 秒周期的强制 GC + `SetProcessWorkingSetSize(-1,-1)` 让工作集在 13MB 与 100MB+ 间锯齿波动；私有内存 176–250MB；57.5 秒内 GC0/1/2 = 59/38/34。
- 渲染：指针停在卡片标题上时触发跑马灯（50ms 定时器），`OnRender` 约 19 次/秒；这属于正常悬停动画。

## 实施的改动
### 1. 最近应用刷新（39.5ms → 约 8ms/次）
- `RefreshRecentAppsThrottled`（仅 OnTick 使用）：最多每 4 秒枚举候选窗口并计算输入签名（候选窗口句柄/进程/标题/类名、选中卡、移除状态、卡片绑定、托管窗口、通知/声音计数、目标数量）；签名不变且距上次 12–15 秒内不重算；超过 15 秒强制兜底。窗口出现/关闭等事件仍直接调用 `RefreshRecentApps`。
- `ApplicationWindowResolver` 增加基于 `ConditionalWeakTable<ModeTarget, TargetProfile>` 的匹配档案缓存：可执行文件路径/名称、已归一化的进程模式、标签分词（原 `Regex.Matches`）与包标识每个目标实例只计算一次。匹配规则与评分保持原样。
- 实测 `RefreshRecentApps` 单次计算由 314–637ms 降至约 **7.9ms**（targetLoop 约 2.1ms、实例句柄解析约 5.6ms）。

### 2. 指标与监控（UpdateMetrics 30.7ms → 0.1ms）
- `DshMetricsService.Update()` 移到后台 `Task`（`KickDshUpdate`，2.2 秒节流、单飞标志防重入）；UI 每秒读取最新 `Snapshot` 引用。
- `NetworkInterface.GetIsNetworkAvailable()` 实测约 27ms/次；现在仅在顶部状态项 `network` 可见时才查询，并缓存 15 秒。
- 未检测到微信/企业微信进程时，声音监控的进程枚举退避到每 3 秒一次；存在微信时保持 150ms 节流。
- 托盘扫描周期从 8 秒放宽到 15 秒。

### 3. DSH 会话解析（重大隐患修复）
- 现场排查：正在写入的 DSH 会话压缩后约 **36–38MB**，解压后达到 **3,045,457,920 字节（约 3GB）**；`ZstdSharp.Decompressor.Unwrap` 因默认 `maxDecompressedSize=2GB` 直接抛出 `ZstdException`（约 12ms）。
- 旧实现每约 2.5 秒静默重试一次：每次都 `ReadAllBytes` 36MB（LOH），再解压失败，形成 14MB/s 级的无效分配与频繁 Gen2 GC；且解析其实从未成功，令牌/会话 ID 一直为空。
- 现在：
  - 仅当更新 DSH 状态需要时才尝试，并根据压缩体积分层节流：≤256KB 每 3 秒（稳定 2 秒后补解析）、≤4MB 每 15 秒（稳定 6 秒/距上次 8 秒后补解析）、≤16MB 每 60 秒（稳定 10 秒/20 秒后补解析）、**>16MB 跳过内联解析**并仅记录一次 WARN。
  - 无法内联解析的大会话改用文件增长推断状态：长度增长→`工作中`；持续 30 秒无增长→`待命`；会话切换后自动恢复解析。令牌数、会话 ID 等保持最近一次成功解析值（大文件时为空）。
  - 解压失败按错误类型处理：超限/过大→永久跳过该文件；其它错误只记录一次 WARN 并按节流间隔退避，不再每次轮询重试。
  - 解析改为直接按 UTF-8 字节逐行 `JsonDocument.Parse(ReadOnlyMemory<byte>)`，不再生成整份解码字符串；同时把行游标推进放到解析之前，避免 `continue` 路径重复解析同一行；`ParseJsonl(byte[])` 公开以便规则测试。

### 4. 移除强制 GC 与工作集清空
- 移除了控制器里的 `TrimMemoryIfIdle`（5 秒强制双重 GC+清空工作集，后一度改为“90 秒一次非阻塞压缩 GC”）。实测后者与后台大分配并发时触发 GC 抖动：51 秒内 GC0/GC1 达到 22 万次、OnTick 平均被拖到 3.2 秒，因此彻底删除，不再主动调用 `GC.Collect` 或 `SetProcessWorkingSetSize`，交由 .NET 运行时与 Windows 内存管理器按需处理。
- 结果：不再出现 13MB ↔ 100MB+ 的工作集锯齿；私有内存由 176–250MB 降至 173–210MB 区间；累计分配从“45 秒 656MB”降到“整个进程生命周期 33.8MB”。

### 5. 桌宠与定时器
- `DesktopPetPeekWindow.ShowPeek`：位置、尺寸、侧边、状态、帧均未变化时直接返回；不再在每次 120ms 刷新中清空 `Image.Source`、重建标签 `TextBlock`/画刷或重复设置窗口几何。
- `RefreshPetVisual` 复用现有 `PetPlacementInfo` 实例而不是每次分配。
- 窗口守卫定时器 50ms → 150ms（最大化拦截与背景层级保护实测仍正常）。

## 优化后实测（2026-12-30 10:26–10:27，pid 39724，31.4 秒窗口）
- 进程 CPU（30 秒采样）：**1.9%**（原 8.6%）；私有内存 173.3MB，工作集 233.5MB。
- `OnTick` 平均 **15.95ms/秒**（原 86.64ms）：`RefreshRecentApps` 7.87ms/次 × 2 次；`UpdateMetrics` 0.103ms；`MonitorNotifications/Audio` 2.335ms；`RefreshTrayItems` 1.266ms；`RepositionAll` 3.205ms；后台 DSH 更新 11 次、平均 0.387ms；`TrimTicks` 已移除。
- 空闲（光标移离卡片标题）`OnRender` **1.0 次/秒**；悬停标题时跑马灯约 19–20 次/秒仍属正常行为。
- GC：进程生命周期内 GC0/1/2 = 10/8/7、累计暂停 16.9ms、累计分配 33.8MB（此前仅 45 秒就分配 656MB、21 次 Gen2）。
- 最近应用功能回归：打开记事本后 8 秒内日志出现 `RecentApps: ..., 草稿[notepad]x1`；关闭后回到三个原有应用；未漏刷新。
- 自检：大 DSH 会话显示 `工作中` → 文件停止变化约 30 秒后显示 `待命`；日志仅一条 `DshMetrics: 会话文件 36.xMB 超过内联解析上限 16MB` WARN。
- 构建 0 警告 0 错误；规则测试 **86/86** 通过（新增 DSH-01..04：字节 JSONL 解析、BOM/CRLF/坏行、令牌累计、工作中/等待授权/待命推断）；健康脚本 `HC-01..12` 全部 PASS。
- 部署哈希 `211ACB389AA31F36CAAEA344DF1154C25EEB04214093D2945A2681D68CD5D0C1`。

## 说明与限制
- 任务管理器中的“工作集”读数会比以前高（不再人为清空页面）；私有内存才是实际占用，已由 176–250MB 降至约 173–210MB，CPU 与页面错误明显下降。
- 压缩体积超过 16MB 的 DSH 会话不做内联解析，状态仅按文件活动推断，令牌数/会话 ID 为空；小于该阈值的会话按分层频率解析并正常显示状态与令牌。
- `perf` 命令会输出快照并清零计数，适合后续回归时对比。
- 现有 `EdgeGestures/Native_MemoryTrimmer.cs` 未被本项目任何位置实例化，未改动。
