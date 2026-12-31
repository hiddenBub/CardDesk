# CardDesk 1.4.0：微信语音提示与全界面明暗色 / 简体中文·English

日期：2026-12-30　版本：**1.4.0**　安装方式：通过 1.4.0 发布包升级安装到默认目录（非管理员、已开启自启动）

## 需求

1. 微信语音通话也要识别；识别为语音时，顶部消息 Toast 要持续显示“微信语音提示”，普通消息声音仍保持短提示。
2. 整个 CardDesk 界面支持明暗色，以及简体中文 / English。

## 实现

### 微信语音与持续 Toast

- 新增 `WeChatAudioDetector`（纯逻辑，可回归）：微信进程不在前台时，把默认播放端点上的微信音频会话活动送入检测器。
  - 连续活跃（允许 ≤500 ms 的轮询间隙）达到 **2500 ms** → `VoiceStarted`。
  - 语音期间短暂安静不会立刻关闭；安静达到 **3000 ms** → `VoiceEnded`。
  - 未达到语音阈值的短音，在结束 **700 ms** 后 → 仍走原有的 `ShortAlert` /“微信有新消息”短 Toast。
- 语音开始：消息历史添加/合并“微信语音提示”，未静音时显示持久 Toast；`MessageToastWindow.IsPersistent` 为 true，`Tick` 不再按 5.35 秒自动关闭。语音结束或退出时关闭该 Toast。
- 持久语音 Toast 会阻止后续普通 Toast 覆盖；关闭语音后会继续显示排队中的普通消息。微信在前台或微信进程消失时重置检测器并结束语音提醒，保持原“前台不提醒”策略。
- 静音来源仍然只记录消息，不显示 Toast。消息中心/Toast 通过 `Loc.T` 在英文界面显示 `WeChat voice call` / `Voice call`；实际存盘内容仍为稳定的中文消息文本。
- 验证命令：`voicetoast:on`、`voicetoast:off`、`toastinfo`、`audioprobe`；日志新增 `anyActive / voiceActive / voiceAlert`。
- **限制（如实说明）**：这是基于微信音频会话持续时长的启发式识别，不使用微信私有接口，也不是通话状态机；未实际拨打/接听微信语音通话验证。连续播放较长的微信语音消息/视频/媒体也可能被计为语音提示，实际效果取决于微信音频会话在通话中的活动方式。

### 全界面明暗色

- 新增 `UiTheme`：`SettingsStore.LoadUiPreferences()` 在 `Program.Main` 创建窗口前读取 `Theme`（`dark` 默认 / `light`）与 `Language`（`zh-CN` 默认 / `en-US`）。
- 以语义色映射覆盖 CardDesk 自绘界面：主壳/卡片/底部栏、设置窗口、应用目录、应用选择器、消息中心、Toast、系统托盘弹层、最近应用删除对话框、应用顶部遮罩、边缘手势 HUD、桌宠偷看/悬浮提示、自绘 CheckBox/RadioButton、托管窗口标题栏（浅色传 0）。
- 修复高透明度深色背景在浅色主题下仍为深色的问题；Toast 浅色背景已验证。
- 设置窗口“外观与语言”提供深色/浅色、简体中文/English 单选项；保存写入 `settings.json`。**保存后重启 CardDesk 生效**，底部状态会给出提示。
- 应用目录中的应用名、系统托盘项文本等由 Windows / 第三方应用提供，不属于 CardDesk 自有文案，未强行翻译；CardDesk 自身的标题、说明、计数、按钮、状态和提示均已本地化。

### 全界面多语言

- 新增 `Localization`（`Loc.T` 精确字典、`Loc.F` 格式化字典、`Loc.Apply` 递归翻译 WPF 静态文本/标题/提示）；补齐主界面绘制文案、设置窗口全部区域、消息中心、Toast、应用目录、应用选择器、托盘弹层、删除对话框、桌宠、状态工具提示、控制器底部状态、网络/壁纸错误和托盘 WinForms 菜单等。
- 英文下主界面模式按钮/标签宽度按实际英文文本测量，长副标题自动换行；“1 message”等单复数做了基础处理。
- 修复验证过程中发现的托盘弹层关闭崩溃：`TrayFlyoutWindow.OnDeactivated` 在 `Close()` 过程中再次 `Close()` 会抛 `InvalidOperationException`；新增 `_closing` 与 `IsVisible` 守卫，并通过 `closetray` + 存活检查复测。

## 验证（1.4.0）

- Release 构建：**0 警告 / 0 错误**。
- 规则测试：**112/112 PASS**（新增 `VOICE-01..04`，覆盖短音不误报语音、持续活动触发语音、轮询小间隙不重置阈值、重置不产生过期结束事件）。
- 可视化验证（临时将设置改为 `light` + `en-US`，完成后恢复）：
  - 主界面、设置窗口上/中/下段、消息中心、应用选择器、应用目录、系统托盘弹层、最近应用删除对话框、悬浮电量工具提示和持久语音 Toast 均通过浅色/English 截图检查；最近应用删除标题显示 `AI Chat` 和单数实例说明，消息中心显示 `1 message`。
  - Toast 状态：`voicetoast:on` 后立即与 **7 秒后**均 `present=True visible=True persistent=True voice=True voiceAlertActive=True`；`voicetoast:off` 后全部 false。未调用微信真实通话。
  - 通过设置 UI 选择 Dark + Simplified Chinese 并保存：`settings.json` 变为 `theme=dark language=zh-CN`，底部英文提示保存后需重启；退出重启后进入深色中文界面，验证保存链路。随后恢复用户测试前配置与消息。
- 最终安装：pid **36716**，`CardDesk.exe` 文件版本 **1.4.0.0**，普通权限；`HKCU\...\Run\CardDesk` 指向安装目录；启动日志 `Main: CardDesk v1.4.0`，11 项热键注册成功，`ApplyConfig: completed`，`AppCatalog: raw=124 filtered=123`。
- 发布包：`artifacts/CardDesk-1.4.0-win-x64.zip`，**14,631,424 字节**，SHA-256 `CBBC0E5D3CCA1A652B42DDD49298E36F2236DDF4BBBCEADAEF7D836FA0904EF1`。
- 包安装沙盒测试：**PKG-01..10 ALL PASS**；安装版 / `dist` / 包负载 `CardDesk.dll` 哈希一致：`9100D1D4F0AA37CC826BACA629AB1D15522FA48321D1560F16A086EAB8C7784B`。
- 健康回归：**HC-01..12 ALL PASS**。
- 最终用户配置保持：6 张卡片原始绑定不变（C1 dsh/任务管理器/微信、C2 msedge/桌宠、C3 资源管理器、C4 豆包、C5/C6 空），第 0 页，`theme=dark`、`language=zh-CN`，`messages.json` 为空集；测试临时消息与设置已从备份恢复并随正式版本重新启动。

## 相关文件

- 语音：`WeChatAudioDetector.cs`、`AudioActivityMonitor.cs`、`DeskController.cs`、`MessageToastWindow.cs`
- 主题/语言：`UiTheme.cs`、`Localization.cs`、`SettingsStore.cs`、`SettingsWindow.cs` 及各窗口/视图/服务
- 回归：`tests/CardDeskRuleTests/Program.cs`（`VOICE-01..04`）
