# 第四批 10 应用动态审计（2026-12-28）

环境同上：CardDesk pid 35860、EdgeGlide pid 35976，settings 基线/最终 SHA256 `D9CFC047BDC6EB46`，cards=3、page=0；探测页 slot 3 清理后均恢复基线。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| 命令提示符 | ADOPTED | 进程 `cmd`，`ConsoleWindowClass`，score=960，customChrome=True、fit=True |
| Windows PowerShell ISE | ADOPTED | 进程 `powershell_ise`，`HwndWrapper[...]`，score=960 |
| Windows PowerShell ISE (x86) | ADOPTED | 进程 `powershell_ise`，`HwndWrapper[...]`，score=960 |
| Windows 传真和扫描 | ADOPTED | 进程 `WFS`，score=960，customChrome=True、cropTitlebar=False、fit=False |
| 豆包 | ADOPTED | 进程 `Doubao`，`Chrome_WidgetWin_1`，score=1000 |
| Copilot | ADOPTED | 进程 `copilotapp`，`Chrome_WidgetWin_1`，score=1000；关闭后本批新启动的 `copilotapp` pid 40860 仍存活，由 runner 兜底结束 |
| Skype | ADOPTED | 进程 `Skype`，`Chrome_WidgetWin_1`，score=900 |
| Xbox Console Companion | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| Excel | ADOPTED | 进程 `EXCEL`，class `XLMAIN`，score=960，customChrome=True、cropTitlebar=False、fit=False；窗口关闭后本批新启动的 `EXCEL` pid 30904 仍存活，由 runner 兜底结束 |
| Word | ADOPTED | 进程 `WINWORD`，class `OpusApp`，score=960，customChrome=True、cropTitlebar=False、fit=False；窗口关闭后本批新启动的 `WINWORD` pid 31632 仍存活，由 runner 兜底结束 |

统计：**10 ADOPTED / 0 NOT_ADOPTED**。结果文件：`%LOCALAPPDATA%\CardDesk\adopt-audit-batch-batch4.tsv`。

## 说明

- Copilot/Excel/Word 的窗口关闭与卡片清理均已完成，但应用进程在本批测试结束后仍存活；runner 只对本项 `ADOPTED` 的非共享宿主新进程兜底 kill，不触碰已有用户进程。说明这些应用“关窗不等于进程退出”，后续如需节省后台资源可单独评估托盘/后台进程语义。
- 三批（batch2 12 + batch3 11 + batch4 10）共 33 个应用；加第一批 20 个，已审计 53 个。静态表 124 行剩余 71 行，其中 1 行是 CardDesk 自身（已自过滤），Git Bash 因用户正在使用而跳过；实际可继续审计约 69 个。
