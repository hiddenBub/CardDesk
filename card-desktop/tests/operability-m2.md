# 里程碑 2：可运维性 — 配置备份、自检报告与版本信息

## 配置备份与容错
- `SettingsStore` 改为原子写入：先写临时文件，再用 `File.Replace` 替换主文件并自动把上一版保存为 `settings.json.bak`；首次保存时直接落盘。
- 每次进程启动、在任何配置修改之前调用 `EnsureStartupBackup()`，把上次配置保存为 `settings.startup-backup.json`（仅内容变化时刷新，不会被会话内后续保存覆盖）。
- `Load()` 读取顺序：`settings.json` → `settings.json.bak` → `settings.startup-backup.json` → 默认值；主文件损坏时复制为 `settings.json.corrupt` 并写 WARN 日志，避免静默重置用户布局。
- 新增命令 `backupsettings`：生成带时间戳的手动备份文件；保存失败不再静默吞掉，而是写入 WARN 日志。

## 自检报告
- 新增 `SelfCheckService`，生成本机运行状态报告 `%LOCALAPPDATA%\CardDesk\selfcheck.txt`（不含窗口内容与凭据、不上传网络）。
- 控制命令 `selfcheck`（及 `selfcheck:write`）触发，报告包括：版本、进程与是否管理员、当前高亮卡、布局/卡片数/托管窗口/后台停放/视图隐藏、触摸板手势状态、任务栏状态、异常恢复快照窗口数、通知监听状态、DSH 本地状态、桌宠素材来源与状态、设置文件与两个备份是否存在、设置摘要、日志大小与归档数。
- 设置窗口底部新增“生成自检报告”按钮（写入命令文件交由控制器生成报告），标题下方显示版本号与备份已启用提示。
- 运行版本从程序集版本读取：`CardDesk.csproj` 增加 `<Version>1.1.0</Version>`，启动日志输出 `Main: CardDesk v1.1.0`。

## 验证
- 构建 0 警告 0 错误；规则测试 59/59 通过（新增 OPS-01 自检报告内容断言）。
- 实机：启动日志出现 `Main: CardDesk v1.1.0`；`settings.json`、`settings.json.bak`、`settings.startup-backup.json` 均已生成。
- 实机触发 `selfcheck`：`selfcheck.txt` 正常生成，包含版本 1.1.0、管理员=是、托管窗口=2、手势已启动=是、恢复快照=3 个窗口、配置摘要与备份状态；日志有 `SelfCheck: report written ...`。
- 日志滚动已生效：轮转后当前日志约 0.1MB，存在 1 个归档。
