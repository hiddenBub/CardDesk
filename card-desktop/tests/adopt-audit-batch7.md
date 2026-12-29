# 第七批 3 应用动态审计（2026-12-28）

环境：R43 构建运行中（CardDesk pid 39292、EdgeGlide pid 37492、Taskmgr pid 28236 中等权限后台）；settings 基线/最终 SHA256 `045F217D1F82D208`，`RunAsAdministrator=False`，cards=3、page=0，C1 active=dsh。探测页 slot 3，每项结束恢复基线。

| 应用 | 结果 | 证据/说明 |
|---|---|---|
| Visual Studio Code | ADOPTED | `Chrome_WidgetWin_1`，进程 `Code`，title Visual Studio Code，customChrome=True、cropTitlebar=True（42 DIP）、fitClient=True，resolverScore=960，elapsed=1360ms；关闭后本批新启动的 Code pid 29112 仍存活，由 runner 兜底结束 |
| Logi Options+ | ADOPTED | `Chrome_WidgetWin_1`，进程 `logioptionsplus`，title Logi Options+，customChrome=True、cropTitlebar=True（42 DIP）、fitClient=True，resolverScore=960，elapsed=2385ms |
| Grok Build | ADOPTED | `Chrome_WidgetWin_1`，进程 `Cursor`（AppId `Anysphere.Cursor`），title Grok Build，customChrome=True、cropTitlebar=True（42 DIP）、fitClient=True，resolverScore=960，elapsed=2594ms |

统计：**3 ADOPTED / 0 NOT_ADOPTED**。结果文件：`%LOCALAPPDATA%\CardDesk\adopt-audit-batch-batch7.tsv`。

## 说明

- 跳过：`百度网盘`（后台已有 BaiduNetdisk 进程）、`OneDrive`（后台 OneDrive 进程）、`WPS Office`（后台 wps 进程）、`微信`/`Microsoft Edge`/`Clash Verge`/`DeepSeek Harness`/`文件资源管理器`（用户正在使用）、Git Bash（用户终端）；其余剩余项多为系统管理/安全/远程控制/隐私/硬件工具或重型 IDE，未在无人值守批处理中启动。
- 本轮后累计审计 71 个唯一应用：**62 ADOPTED / 9 NOT_ADOPTED**；静态表 124 行剩余 53 行（含 CardDesk 自身已过滤、用户正在用的 Git Bash 已跳过），约 51 个可继续评估。
