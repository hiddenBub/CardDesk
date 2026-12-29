# 第三批 11 应用动态审计（2026-12-28）

环境同 batch2：CardDesk pid 35860、EdgeGlide pid 35976，settings 基线/最终 SHA256 `D9CFC047BDC6EB46`，cards=3、page=0。探测页 slot 3，每项结束恢复基线。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| 大黄蜂云课堂播放器 | NOT_ADOPTED | 20s 候选为空，未出现可接管窗口 |
| 网易有道翻译 | ADOPTED | `YodaoMainWndClass`，进程 `YoudaoDict`，score=960，customChrome=True、fit=True |
| Apipost | ADOPTED | `Chrome_WidgetWin_1`（Electron），进程 `Apipost`，score=960，customChrome=True |
| Dolby Atmos | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| NVIDIA Control Panel | NOT_ADOPTED → R41 修复后 ADOPTED | 入口为 UWP AUMID，实际窗口 `nvcplui`、class `#32770`、title NVIDIA Control Panel、score=0、new=True；当时未接管。R41 已添加 `nvcplui` 显式进程别名并复测为 `ADOPTED`（score=900），详见 [batch5 报告](adopt-audit-batch5.md) |
| Mail | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| Tips | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| Snip & Sketch | ADOPTED | UWP `ApplicationFrameWindow`，score=1000（与旧“截图工具”NOT_ADOPTED 不同入口） |
| Sticky Notes (new) | ADOPTED | 进程 `ONENOTE`，class `Framework::CMemoryFrame`，score=1000，cropTitlebar=False、fit=False |
| Windows Media Player | ADOPTED（首启对话框） | 实际接管的是 `setup_wm` 的 `#32770` 首启设置窗口，score=690、customChrome=True、crop=False、fit=False；**主播放器窗口尚未验证** |
| Windows PowerShell (x86) | ADOPTED | 进程 `powershell`，`ConsoleWindowClass`，score=930 |

另：Git Bash 已由用户在 2026-12-27 08:05 启动（`git-bash`/`mintty`/`bash` 仍在运行），属于用户正在使用的终端，本批**跳过**，不关闭、不接管。批处理命令在 11 项完成、基线已恢复后以 `0xC000013A` 中断；日志中没有 Git Bash 的 AdoptCheck 记录，CardDesk/EdgeGlide 仍正常运行。

统计（11 项，初次审计）：**9 ADOPTED / 2 NOT_ADOPTED**；R41 修复 NVIDIA 后为 **10 ADOPTED / 1 NOT_ADOPTED**。本批无 TSV（批处理被中断）；结果从 `carddesk.log` 的 `AdoptCheck: result=` 行核对。
