# Windows Toast 消息接入：右下消息栏 + 工作台角标（R48，2026-12-28）

## 实现

- 新增 `NotificationMonitorService`：后台启动一个 Windows PowerShell 5.1 (-Sta, UTF-8) 子进程，循环调用 `UserNotificationListener.Current.GetNotificationsAsync(Toast)`，每 2 秒输出一行 JSON（status + 活动 Toast 的 appId/displayName/id/created/title/body）。脚本会检查父进程 PID 自动退出；CardDesk 启动失败时 15 秒后重试，Dispose 时结束子进程；若访问状态为 `Unspecified` 会尝试 `RequestAccessAsync()` 一次。
- `DeskController.MonitorNotifications()` 在每秒 tick 中读取 helper 最新快照：
  - 首次快照仅建立基线并统计未读角标（不把启动前已有通知当作新消息）；
  - 后续新通知按 AUMID/displayName 识别为 **微信 / 企业微信 / 钉钉**（企业微信优先于微信匹配，避免“企业微信”含“微信”误判），调用 `AddMessage` 写入右下消息栏（标题+正文，最多 240 字）；日志只记录来源与标题长度，不记录消息正文；
  - 按当前活动 Toast 数量更新三类应用的计数，调用 `RefreshRecentApps()` 刷新工作台。
- `RecentAppItem.NotificationCount` + `DeskView.DrawRecentDock`：工作台对应图标右上角绘制橙色圆形角标（白字/深色字按现有主题，`>99` 显示 `99+`；编辑态隐藏角标以保留删除按钮）；`RecentApps` 日志签名包含 `:notifyN`。
- 新增诊断命令 `--command clearmessages`（与 `messages` 并列），用于清空测试消息与未读计数。
- 保留既有 `MonitorAppMessages()`（微信/QQ 窗口标题正则）作为回退。

## 验证

环境：管理员 CardDesk（pid `2580`）、EdgeGlide pid `11592`、Taskmgr pid `28236`；settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。Release 构建 0 警告 0 错误；规则测试 `45 passed, 0 failed`；安装版与 dist `CardDesk.dll` SHA256 均为 `41F90605C71F9E71726FFB2789C5853747657085FA1EE355EE41193622B4BCB5`。

| 用例 | 结果 | 证据 |
|---|---|---|
| helper 启动与权限 | PASS | 日志 `Notification: helper started pid=10136`、`Notification: status=Allowed active=4`；helper 进程持续运行（powershell pid 10136）。 |
| 本地 WeChat AUMID Toast 捕获 | PASS | 用 `ToastNotificationManager` 以微信 AUMID `{6D809377-6AF0-444B-8957-A3773F02200E}\Tencent\Weixin\Weixin.exe` 生成本地测试 Toast（不给联系人发消息）：活动通知 4→5；日志 `Notification: new kind=WeChat source=微信 titleLength=...`、`RecentApps: ... 微信[...]x1:notify1`。 |
| 消息栏与角标显示 | PASS | 底部区域截图（物理分辨率）显示工作台微信图标右上角橙色角标 `1`，右下消息栏显示 `1 条未读 · CardDesk test notification： Local mock WeChat notification`；用带 UTF-8 BOM 的测试脚本再测中文，消息栏正确显示 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`，卡片/UI 与 CardDesk 端编码正常。 |
| 清理测试通知/消息 | PASS | `ToastNotificationManager.History.Remove(tag, group, aumid)` 后活动通知回到 4、RecentApps 日志不再带 `:notify1`；`--command clearmessages` 后底部截图消息栏恢复“暂无消息”、微信角标消失。 |
| helper 生命周期 | 已实现，退出清理未单独实机观察 | helper 每 2 秒检查父 PID，CardDesk `Dispose` 调用 `Kill(entireProcessTree:true)`；当前运行中 helper pid 10136 正常；未在测试末尾退出 CardDesk（保持用户要求管理员应用运行），因此未单独验证退出后 helper 消失。 |

注意：第一次测试 Toast 中文乱码是临时测试脚本（`write` 写入 UTF-8 无 BOM，Windows PowerShell 5.1 按 ANSI 读取脚本默认中文）导致；将测试脚本写为带 BOM 后中文正常。CardDesk 内嵌 helper 脚本只含 ASCII、JSON 输出为 UTF-8，C# 以 UTF-8 读取，未出现乱码。

## 限制

- 计数是**当前活动 Toast 通知数**，不等同于软件内真实未读会话数；应用通知被关闭、勿扰模式或通知被系统清除时不会显示/会减少。
- 仅用本地 Toast 以微信 AUMID 验证了端到端链路；未收到真实微信/企业微信/钉钉消息（企业微信未登录，钉钉未安装），真实通知的 AUMID/字段需实际收到消息后再确认。
- 需要 Windows 通知访问权限（本机 `GetAccessStatus()=Allowed`）；其他机器可能弹一次通知访问授权。
- helper 脚本写入 `%LOCALAPPDATA%\CardDesk\notification-helper.ps1`，依赖 Windows PowerShell 5.1 的 WinRT 支持；测试中已验证可用。微信/企微/钉钉的本地 UIA 树（R47）当前不可读，因此没有采用 UI Automation 或本地数据库方案。

## R49 更新：工作台角标改为纯红点（不显示数量）

- 按用户要求不做 OCR，也不在图标角标显示具体条数；`DeskView` 的角标由“橙色数字圆”改为**纯红点**（`#FFEF4444` 填充，5 DIP 半径，深色描边），只要有活动通知就显示红点，不再绘制数字；内部仍用 `NotificationCount > 0` 判定是否有通知，消息提示栏逻辑不变。
- 验证：部署 hash `E0F066E32206922B94493A80E1F34473C73AEE5F778EC5E3B3A1B18F6DC5258F`（0 警告 0 错误、45/45 测试）；本地微信 AUMID 测试 Toast 后日志 `Notification: new kind=WeChat source=微信 titleLength=13`、`RecentApps: ...微信[...]x1:notify1`，底部截图显示微信图标右上角**红色圆点（无数字）**，消息栏显示 `1 条未读 · CardDesk 通知测试：本地模拟微信通知，用于验证消息栏与工作台角标`；移除测试 Toast 后活动通知回到 3、RecentApps 不再带 `:notify1`、红点消失，`clearmessages` 后消息栏恢复“暂无消息”。
- 最终 CardDesk pid `34868`（管理员）、EdgeGlide pid `17720`、Taskmgr pid `28236`、helper pid `5828`；settings `1292E614AFEE7F36`、`RunAsAdministrator=True`。

## R50：微信声音提醒 + 数字角标

- 新增 AudioActivityMonitor（NAudio Core Audio）：每 100ms 轮询默认播放设备的进程音频会话，监听 Weixin.exe/WeChat.exe 的 AudioSessionState；仅在进程音频会话从 Inactive 变 Active 时算一次声音提醒（900ms 去抖），不读取、不录制、不改系统音量。
- 微信提示音触发时：工作台微信图标显示红色实心圆 + 淡灰外框/淡灰数字（AudioAlertCount）；右下角消息栏合并为一条“微信有新消息”；右上角 Toast 使用微信应用图标 + “您有一条新消息”，重复提醒刷新同一 Toast 而不堆叠。
- 微信窗口为当前前台窗口时不累计提醒次数（IsWeChatForeground）。
- 消息中心消息可点击：点击后清空该应用消息提示，关闭消息中心，并切换到对应应用。
- 实测：真实微信提示音 50ms 轮询日志从 0 累计到 7 次，右下角始终一条消息，工作台数字角标累计；微信前台期间不增加计数。
