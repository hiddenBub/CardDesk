# 第六批 5 应用动态审计（2026-12-28）

环境：R41 构建运行中（CardDesk pid 35388、EdgeGlide pid 37732）；settings 基线/最终 SHA256 `D9CFC047BDC6EB46`，cards=3、page=0；探测页 slot 3 清理后均恢复基线。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| 迅雷 | ADOPTED | `Chrome_WidgetWin_0`，进程 `Thunder`，title 迅雷，score=960，customChrome=True、crop=True、fit=True，约 1.75s |
| Outlook | NOT_ADOPTED | UWP `Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows`，20s 候选为空 |
| WPS Office | ADOPTED | `OpusApp`，进程 `wps`，title WPS Office，score=690，crop=False、fit=True，约 1.94s |
| 远程桌面连接 | ADOPTED | `#32770`，进程 `mstsc`，title Remote Desktop Connection，score=960，crop=False、fit=False |
| Cortana | ADOPTED | UWP `ApplicationFrameWindow`，title Cortana，score=1000，crop=True、fit=True |

统计：**4 ADOPTED / 1 NOT_ADOPTED**（5 个应用）。结果文件：`%LOCALAPPDATA%\CardDesk\adopt-audit-batch-batch6.tsv`。

## 本轮累计与限制

- 已审计 68 个唯一应用：batch1 20（17/3）、batch2 12（8/4）、batch3 11（NVIDIA R41 修复后 10/1）、batch4 10（10/0）、batch5 10（9/1）、batch6 5（4/1）→ **58 ADOPTED / 10 NOT_ADOPTED**。
- 静态审计表 124 行剩余 56 行，其中 1 行是 CardDesk 自身（已自过滤）、Git Bash 因用户正在使用而跳过，约 54 个可继续；其余未测项多为系统管理/安全/远程控制/隐私外设工具或用户正在使用的应用，需逐项评估风险后再测。
- 仍存在入口/窗口不一致的边界：Windows Media Player 与 Outlook (classic) 目前接管到首启/加载窗口（`setup_wm`、`MsoSplash`），最终主窗口未验证；NVIDIA Control Panel 与远程桌面连接为 `#32770` 对话框；Outlook (UWP) 与“运行”候选为空。以上不在本轮扩展适配范围内，留待后续按需处理。
