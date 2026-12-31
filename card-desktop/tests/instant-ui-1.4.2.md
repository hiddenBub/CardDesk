# CardDesk 1.4.2：语言与深浅色切换立即生效

日期：2026-12-30　版本：**1.4.2**　安装方式：发布包升级安装到默认目录（非管理员）

## 需求

- 设置窗口中切换深色/浅色或简体中文/English，点击“保存并应用”后立即生效，不再要求重启 CardDesk。
- 已接管的微信、浏览器、DSH 等应用不得关闭或重启。

## 实现

- `UiTheme.ChangeMode`：进程内切换 `dark/light`，立即刷新所有 `UiTheme.Brush(...)` 创建的刷子颜色、渐变、发光、控件模板与状态信息，并通过 `OnChanged` 通知。
- `DeskView`：按钮/卡片/底部栏刷子改为可热更新实例；`RefreshTheme` 触发整体重绘，文字在 `Paint` 时按当前 `Loc.Language` 重新获取。
- `DeskController.ApplyUiPreferencesHot`：设置保存后先切换 `UiTheme` 和 `Loc`，再调用已打开窗口的语言刷新、刷新已托管原生标题栏的深浅色，并重绘主界面；不触碰 `_managed` 的任何进程/窗口生命周期。
- `Localization`：选择英文时重新应用英文静态文本；切回中文时通过英文→中文反查表恢复源文本；新增设置窗口、消息中心、应用目录、应用选择器、托盘弹层、最近应用删除对话框、Toast、桌宠偷看、详情遮罩、边缘手势 HUD 的 `RefreshLanguage`。
- 设置页文案由“重启后生效”改为“保存并应用后立即生效，无需重启”；底部保存状态也显示已立即应用。

## 验证（1.4.2）

- Release 构建：**0 警告 / 0 错误**；规则测试：**121/121 PASS**。
- 临时热切换构建（pid 40712）通过真实 UI Automation 点击设置中的浅色 + English 并点击“保存并应用”：保存前 `UiInfo: theme=dark language=zh-CN`，保存后立刻 `UiInfo: theme=light light=True language=en-US primary=#FF0A0A0A pill=#FFE6E6E6 card=#FFE6E6E6 root=#FFF5F5F5`；同一 pid 内截图确认界面立即变为浅色英文，无须重启。
- 在**不关闭并重新打开设置窗口**时选择 Dark + Simplified Chinese 并点击“保存并应用”：同一 pid 立刻 `theme=dark light=False language=zh-CN`，设置窗口标题、文字、背景同步立刻变为深色中文；截图确认保存按钮仍可用、未触发窗口重建。
- 进程核对：切换过程中 CardDesk 始终为 pid 40712（启动 22:22:09），Edge 16 个进程、微信 5 个进程；没有重启或关闭用户应用。
- 测试完成后退出临时构建，从原备份恢复 `settings.json`/`messages.json`（6 卡原绑定、深色中文、空消息集）。

## 最终交付（1.4.2）

- 发布包：`artifacts/CardDesk-1.4.2-win-x64.zip`，**14,648,631 字节**，SHA-256 `B1562263DB700D7126E772476F7E6563E452F7C6328076393A41D239D0950D53`。
- 包沙盒测试：**PKG-01..10 ALL PASS**；健康回归：**HC-01..12 ALL PASS**；规则测试 **121/121**。
- 正式安装：文件版本 **1.4.2.0**，普通权限，pid **44856**，自启动已注册；安装版、dist 与发布包负载的 CardDesk.dll SHA-256 均为 `8CFED9E572A42043C186764C589C940C164FF6C7F2A01E445EFA143B0886566A`。
- 最终用户配置保持 6 卡原绑定（C1 dsh/任务管理器/微信、C2 桌宠/msedge、C3 资源管理器、C4 豆包、C5/C6 空），page=0、custom、`theme=dark language=zh-CN`，消息集为空，任务栏隐藏。