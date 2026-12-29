# 微信 / 企业微信 / 钉钉消息接入可行性实测（R47，2026-12-28）

环境：CardDesk 管理员运行（pid 20620，settings `RunAsAdministrator=True`）；Windows 10 19045；测试期间未读取/输出聊天内容。

## 实测结果

| 项目 | 结果 | 证据 |
|---|---|---|
| 微信 | 已安装并运行，版本 `4.2.1.11` | 路径 `C:\Program Files\Tencent\Weixin\Weixin.exe`；主窗口 pid `7588`，HWND `0x300988`，class `Qt51514QWindowIcon`，title `Weixin`；另有 `0x21051E`（title `Photos and Videos`，CardDesk 停靠到屏幕外）。**UI Automation `FromHandle` 后 `DESCENDANTS=0`**，无任何可读子元素；主窗口标题不含未读数字。 |
| 企业微信 | 已安装，测试时未运行；版本 `5.0.2.6008` | 路径 `C:\Program Files (x86)\WXWork\WXWork.exe`。测试启动 pid `22472`：窗口 `WeChatLogin`（HWND `0x4E07E0`，title `WeCom`，300×420），为**登录窗口**，不能测试登录后的会话列表。UIA 树 `DESCENDANTS=1`，仅一个 `PerryShadowWnd` 空 Pane，无列表/未读/消息文本。测试后已结束 WXWork 进程，恢复原状态。 |
| 钉钉 | 本机未安装 | 开始菜单无钉钉；`C:\Program Files (x86)\DingDing`、`C:\Program Files\DingDing`、`...\DingTalk`、`%LOCALAPPDATA%\DingTalk` 均不存在；静态应用清单 124 项中也没有钉钉。 |
| Windows 通知监听 | API 可用且当前已授权 | Windows PowerShell 5.1（非打包桌面进程）成功加载 `Windows.UI.Notifications.Management.UserNotificationListener`；`GetAccessStatus()=Allowed`；`GetNotificationsAsync(Toast)` 读取到 4 条活动通知来源：`Windows.Defender.SecurityCenter`×1、`Microsoft.Explorer.Notification`×2、`Microsoft.ScreenSketch_8wekyb3d8bbwe!App`×1。测试时没有微信/企业微信通知，故未实测其实际 Toast 到达。 |

## 现有 CardDesk 接入点

- `DeskController.MonitorAppMessages()`（约 2571 行）每 2 秒取可见窗口，仅筛选进程名含 `wechat`/`weixin` 或等于 `qq`/`qqnt`，对窗口标题变化用正则 `[\(\[]\s*\d+\s*[\)\]]|\d+\s*条|未读|新消息` 判断，然后 `AddMessage(...)`。企业微信、钉钉未纳入；当前微信主标题 `Weixin` 无未读数字，现有标题检测实际抓不到微信未读数。
- 右下消息栏已有 `_messages`、`_state.UnreadMessages`、`MessageCenterWindow`；工作台图标在 `DeskView` 自绘，目前没有 per-app 未读角标字段/绘制。

## 可行性结论

1. **右下消息栏 + 工作台图标右上角未读角标：可以实现**，UI/数据模型扩展是直接的。
2. **真实未读会话数/聊天内容：当前不能可靠直接读取**。微信 4.2.1.11 主窗口为 Qt 且 UIA 无子元素；企业微信登录窗口 UIA 也只有空 Pane；两者标题均不含未读数；钉钉未安装。读取本地数据库（加密/私有）不合适；截图 OCR 可行但脆弱，不建议作为主方案。
3. **推荐主方案：Windows Toast 通知监听**。本机 API 已可用且授权为 Allowed；可监听微信/企业微信/钉钉等推送通知，提取应用来源、通知标题/摘要，写入右下消息栏，并在工作台对应应用右上角显示“通知计数”。限制：
   - 弹出的是通知数，不一定等于软件内真实会话未读数；
   - 需要应用开启系统通知、未被勿扰模式屏蔽，且 CardDesk 需要一次性请求通知访问权限（`RequestAccessAsync` 可能弹一次授权）；
   - 测试时没有微信/企微通知样本，接入后需实际收消息验证其 AUMID/通知格式。
4. **标题回退**可保留给旧版/QQ 等仍把未读数写在标题的应用；对企业微信/钉钉需逐版本验证。
5. **UI Automation 适配器**：当前版本实测不可行（微信 0 子元素、企微仅空 Pane）；除非应用自身开启可访问性支持或后续版本暴露控件，否则不应依赖。

建议下一步：先实现“通知监听 → 消息栏 + 工作台图标角标”的通知计数版本，并保留标题回退；钉钉安装后再补适配。需要用户确认允许请求 Windows 通知访问权限，并接受“通知计数（非软件内真实未读会话数）”的语义。
