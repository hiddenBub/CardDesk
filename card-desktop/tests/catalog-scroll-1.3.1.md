# CardDesk 1.3.1：应用目录滚轮调慢（每格 1 行）

日期：2026-12-30　版本：**1.3.1**　安装方式：通过 1.3.1 发布包升级安装到默认目录（非管理员）

> 历史记录说明：本文验证的是 **1.3.1**；随后 **1.3.2** 修复了应用切换等待与启动置顶保留、**1.3.3** 支持应用在卡片之间移动、**1.3.4** 增加拖拽移动并精简顶部按钮、**1.3.5** 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置、**1.4.1** 增加微信语音提示/全界面明暗色与中英文并重新打包安装，当前版本见 [wechat-voice-and-i18n-1.4.1.md](wechat-voice-and-i18n-1.4.1.md)。

## 问题反馈

用户反馈：“应用目录滚动调慢点，现在太快了”。

## 根因（`AppCatalogWindow`）

- 应用目录滚动区 `ScrollViewer` 设置 `CanContentScroll = true`，内容为 25 行 × 5 列的 `StackPanel`；实测其滚动偏移单位是**行/项**而不是像素：`viewport=7 行`、`extent=25 行`、`max=18 行`（7 行约一屏）。
- 旧代码对同一个 `ScrollViewer` 同时注册了两个处理器且都没有标记事件已处理：
  - `PreviewMouseWheelEvent`：`ScrollSlowly(stage, -e.Delta / 12.0)`（向下每格 +10 行）；
  - `MouseWheelEvent`（`handledEventsToo=true`）：再次 `-e.Delta / 12.0`（+10 行）；
  - 由于未设置 `e.Handled`，`ScrollViewer` 默认滚轮处理还会再滚动一次。
- 一次标准滚轮（`Delta=±120`）因此叠加约 10 + 10 + 默认步长（>20 行），超过 `max=18` 直接被钳制到顶部/底部，形成“一格跳整页/跳到末尾”的飞快体感。

## 修复

- 改为**单一** `PreviewMouseWheel` 处理器，调用 `ScrollSlowly(...)` 后当内容可滚动（`max > 0`）即设置 `e.Handled = true`，彻底阻止默认 `ScrollViewer` 与冒泡阶段的第二次处理；移除了重复的 `MouseWheelEvent` 处理器。
- 滚动速度集中为常量 `WheelStepPerNotch = 1.0`：每格标准滚轮（`Delta=120`）精确移动 **1 行**（约 1/7 屏）；`ScrollSlowly` 计算 `-e.Delta * 1.0 / 120.0` 并钳制在 `[0, max]` 内。高精度滚轮/触摸板的小 `Delta`（如 30）按比例移动 0.25 行；滚到边界时事件仍被消费，不会触发默认滚动。
- `ScrollSlowly` 改为返回 `bool`（无可滚动空间时返回 false），防止在窗口刚打开尚未完成测量时误吞事件。
- 右侧自绘滚动条（镜像滑块/轨道点击拖动）与 `PanningMode=VerticalOnly` 的触摸拖动保持不变。
- 为可验证性增加诊断入口：
  - `AppCatalogWindow.ScrollDiagnostics` 输出 `offset / viewport / extent / max / wheelEvents / stepPerNotch`；
  - 控制器命令 `catalogscrollinfo`（把诊断写入日志）与 `catalogscrolltest:<行数>`（调用同一 `ScrollSlowly` 路径滚动指定行数用于自动化检查）。

## 验证（CardDesk 1.3.1）

- 构建：`dotnet build -c Release` 0 警告 0 错误；规则测试 94/94 通过。
- 实机打开应用目录（pid 5180，普通权限）：
  - 初始：`CatalogScroll: offset=0 viewport=7 extent=25 max=18 wheelEvents=0 stepPerNotch=1`；
  - 真实滚轮向下 1 格：`offset=1 … wheelEvents=1`；
  - 再向下 4 格：`offset=5 … wheelEvents=5`；
  - 再向下 10 格：`offset=15 … wheelEvents=15`（不会超过 `max=18`）；
  - `catalogscrolltest:-100` 回到顶部：`offset=0`；
  - `catalogscrolltest:10` → `offset=18`（底部），`catalogscrolltest:-100` → `offset=0`（同一条 ScrollSlowly 路径）。
- 截图对比：滚动前首行是“360压缩 / 3D Viewer / 百度网盘 / 本地安全策略 / 步骤记录器…”，向下 5 格（`offset=5`）后首行变为“写字板 / 迅雷 / 远程桌面连接 / 运行 / 字符映射表…”，恰好前进 5 行（每格 1 行），无跳页、无空白。
- 修复前后对比：旧版单格会叠加多次滚动并直接钳制到 `max`；1.3.1 单格 = 1 行，需要 18 格才会从顶部滚到底部（约 2.6 屏、约 18 个滚轮刻度），慢速且可控。

## 交付与回归

- 发布包：`artifacts\CardDesk-1.3.1-win-x64.zip`，14,609,027 字节，SHA-256 `3AE31520427DF0028F85A641738CDDBB0B5D5424DA66FB7AAD337E6B2B3F24DE`；ZIP 沙盒安装/卸载测试 `PKG-01..10 ALL PASS`。
- `CardDesk.dll` 哈希（发布包负载 / 安装版 / `dist` 一致）：`D9BD8C8FEC9197440D480E1551DAC7F43AAD86C2020DB0216BC64F17723276E1`。
- 通过 1.3.1 发布包从 1.3.0 升级安装（19 个文件校验通过、退出码 0）：启动日志 `Main: CardDesk v1.3.1`、`Hotkeys: registered [...]`（11 项全部成功）、`ApplyConfig: completed`；自检版本 1.3.1、普通权限、2 个托管窗口、任务栏隐藏。
- 用户设置保持不变：`Hotkeys` 11 项为默认组合键、`CurrentMode=custom`、`CustomModes=0`、`RunAsAdministrator=False`、`ExcludedProcesses=[]`、`MutedMessageSources=[]`、卡片 `dsh / desktop-pet / microsoft.windows.explorer`。
- 完整健康回归 `tests\carddesk-health-check.ps1`：**HC-01..12 ALL PASS**。

## 说明

- 1.3.1 仅修改应用目录滚轮处理（外加 1.3.1 版本号与文档/测试钩子），不影响卡片切换、热键配置、安装/卸载流程。
- 若以后觉得 1 行/格仍偏快或偏慢，只需调整 `AppCatalogWindow.WheelStepPerNotch`（单位：行/标准格），无需改其它逻辑。
