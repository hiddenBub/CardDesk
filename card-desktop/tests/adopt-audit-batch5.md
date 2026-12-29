# 第五批 10 应用动态审计与 NVIDIA 复测（2026-12-28）

环境：CardDesk pid 35860（batch5 期间）→ R41 重启后 pid 35388、EdgeGlide 37732；settings 基线/最终 SHA256 `D9CFC047BDC6EB46`，cards=3、page=0；探测页 slot 3 清理后均恢复基线。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| 控制面板 | ADOPTED | `CabinetWClass`，进程 `explorer`，title Control Panel，score=1000，customChrome=True、crop=False、fit=False |
| 运行 | NOT_ADOPTED | UWP `Microsoft.Windows.Shell.RunDialog`，20s 候选为空 |
| 企业微信 | ADOPTED | `WeChatLogin`，进程 `WXWork`，title WeCom，score=960，crop=False、fit=True |
| Access | ADOPTED | `OMain`，进程 `MSACCESS`，score=960，crop=False、fit=False |
| PowerPoint | ADOPTED | `PPTFrameClass`，进程 `POWERPNT`，score=960，crop=False、fit=False；关闭后本批新启动的 POWERPNT pid 16264 仍存活，由 runner 兜底结束 |
| Publisher | ADOPTED | `MSWinPub`，进程 `MSPUB`，score=960，crop=False、fit=False；关闭后本批新启动的 MSPUB pid 5144 仍存活，由 runner 兜底结束 |
| Outlook (classic) | ADOPTED（加载窗口） | 接管到 `MsoSplash`、进程 `OUTLOOK`、标题“正在打开 - Microsoft Outlook”，score=960；**不是最终主窗口**，关闭后本批新启动的 OUTLOOK pid 29108 被 runner 兜底结束，主窗口适配尚未验证 |
| OneNote | ADOPTED | `Framework::CFrame`，进程 `ONENOTE`，title OneNote，score=960，crop=False、fit=False |
| Yuanbao | ADOPTED | `Tauri Window`，进程 `yuanbao`，title 元宝，score=960，crop=False、fit=False |
| Phone Link | ADOPTED | `WinUIDesktopWin32WindowClass`，进程 `PhoneExperienceHost`，score=1000，crop=False、fit=False |

统计：**9 ADOPTED / 1 NOT_ADOPTED**（10 个应用）。结果文件：`%LOCALAPPDATA%\CardDesk\adopt-audit-batch-batch5.tsv`。

## NVIDIA Control Panel 复测（batch5b，R41 修复后）

- 修复前（batch3）：UWP 入口 `NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel` 启动后的真实窗口为进程 `nvcplui`、class `#32770`、title NVIDIA Control Panel、score=0，未接管。
- R41：`AppCatalog.AddInstalledTarget` 为 NVIDIA Control Panel（按名称或 AppId 识别）追加显式进程别名 `nvcplui`（与 Git Bash 的 `mintty` 别名同类，不改通用匹配规则）。
- 修复后部署 `F2B6E569...`，复测 `NVIDIA Control Panel`：`ADOPTED`，`#32770`、进程 `nvcplui`、hwnd `0x1B10BC`、score=900、elapsed=341ms、customChrome=True、crop=False、fit=False；`cardclose:3` 后 0.39s 完成并恢复基线。结果文件 `adopt-audit-batch-batch5b.tsv`。
