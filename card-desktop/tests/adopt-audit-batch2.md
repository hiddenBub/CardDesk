# 第二批 12 应用动态审计（2026-12-28）

环境：Windows 10 19045；CardDesk 运行中 pid 35860、EdgeGlide pid 35976；settings 基线 SHA256 `D9CFC047BDC6EB46`，cards=3、page=0（C1=dsh + 任务管理器 + 任务计划程序测试键，C2=edge,clash,terminal，C3=微信,此电脑,画图）。

方式：三张卡已满，使用 `tests/carddesk-adopt-batch-full.ps1` 自动新建探测页（slot 3）→ `adoptcheck:<应用>` → `cardclose:3` → 校验设置回到基线。每项结束都恢复基线；只清理本批启动且仍存活的进程，不关闭用户已有应用。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| 屏幕键盘 | NOT_ADOPTED | `osk.exe` 启动后 20s 候选为空，无被接管窗口 |
| Weather（审计时旧标签“天气”） | ADOPTED | UWP `Microsoft.BingWeather_8wekyb3d8bbwe!App`，`ApplicationFrameWindow`，宿主 `ApplicationFrameHost` pid 13116，score=1000；标签已变为英文 `Weather`，首次用“天气”查询 NOT_FOUND，后用 `Weather` 补测（batch2b）成功 |
| Calendar | ADOPTED | UWP `ApplicationFrameWindow`，score=1000，约 750ms |
| Maps | ADOPTED | UWP `ApplicationFrameWindow`，score=1000，约 600ms |
| Media Player | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| Movies & TV | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| Microsoft Store | ADOPTED | UWP `ApplicationFrameWindow`，score=1000 |
| ODBC Data Sources (32-bit) | NOT_ADOPTED | 候选为空；小对话框/权限场景未产生可接管窗口 |
| ODBC Data Sources (64-bit) | NOT_ADOPTED | 候选为空 |
| Office 语言首选项 | ADOPTED | `SETLANG`，`NUIDialog`，score=960，customChrome=True、cropTitlebar=False、fitClient=False |
| Git CMD | ADOPTED | `git-cmd`，`ConsoleWindowClass`，score=960，customChrome=True |
| Math Input Panel | NOT_ADOPTED | 候选窗口为无关的 `olk`（Outlook），与 `mip.exe` 不匹配；未接管 |

统计：**8 ADOPTED / 4 NOT_ADOPTED**（12 个应用）。

## 发现与处理

1. **UWP 关闭超时**：首次关闭 Weather 时，`RecentDelete: request-close` 发出后 8s 内窗口仍在；超时分支尝试强制关闭时跳过共享宿主 `ApplicationFrameHost` pid 13116，随后 `failed ... reason=timeout-remaining=1`。日志显示 Weather 窗口在失败后约 1.8s（09:42:21.851）自行消失；09:45:06 再次 `cardclose:3` 时 handles=0，绑定移除、探测页回收成功。已在 R40 对“仅剩共享系统宿主”的超时场景增加 6s 宽限（`SharedHostCloseGraceMs`），仍不杀共享宿主；`Weather` 复测在 18:40:37 完成（约 7.5s，未再次触发 8s 超时，宽限分支未直接命中）。
2. **标签变化**：UWP Weather 的 Start Menu 显示名已由“天气”变为 `Weather`，静态审计 TSV 仍记录旧中文名；后续建议审计脚本优先使用稳定 AppId。已用 `Weather` 补测并通过。
3. **无关候选清理风险**：Math Input Panel 的候选列表出现本批期间新启动的 `olk`（Outlook）窗口；旧 runner 会解析该候选 pid 并当作本项残留强杀。runner 已改为仅对 `ADOPTED` 且非共享宿主的新进程做兜底清理；本轮 `olk` 是本批新启动且已结束，不是用户原有进程。

结果文件：`%LOCALAPPDATA%\CardDesk\adopt-audit-batch-batch2.tsv`、`adopt-audit-batch-batch2b.tsv`。
