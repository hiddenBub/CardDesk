> 历史记录说明：本文验证的是 **1.3.0**；随后 **1.3.1** 调整了应用目录滚轮速度、**1.3.2** 修复了应用切换等待与启动置顶保留、**1.3.3** 支持应用在卡片之间移动、**1.3.4** 增加拖拽移动并精简顶部按钮、**1.3.5** 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置、**1.4.1** 增加微信语音提示/全界面明暗色与中英文并重新打包安装，当前版本见 [wechat-voice-and-i18n-1.4.1.md](wechat-voice-and-i18n-1.4.1.md)。

# CardDesk 1.3.0：可配置全局快捷键（应用切换 / 卡片切换等）

日期：2026-12-30　版本：**1.3.0**　安装方式：通过 1.3.0 发布包升级安装到默认目录（非管理员）

## 背景

CardDesk 此前只有写死的全局热键（`Ctrl+Alt+1/2/3` 情景、`Ctrl+Alt+R` 重置、`Ctrl+Alt+F` 应用切换、`Ctrl+Alt+S` 设置、`Ctrl+Alt+Q` 退出），没有卡片/翻页热键，也不能在设置中修改；另有写死在键盘钩子里的 `Win+←/→` 翻页、`Win+1…9` 跳页。用户提出：CardDesk 已经托管应用窗口，应用切换等快捷键也应可配置。1.3.0 因此增加完整的可配置全局快捷键。

## 默认快捷键（11 个动作）

| 动作（id） | 默认组合键 | 说明 |
|---|---|---|
| 常规模式 `mode:default` | `Ctrl+Alt+1` | 切换到常规情景 |
| 编程模式 `mode:programming` | `Ctrl+Alt+2` | 切换到编程情景 |
| 文案模式 `mode:copywriting` | `Ctrl+Alt+3` | 切换到文案情景 |
| 上一张卡片 `card:prev` | `Ctrl+Alt+Left` | 选中并聚焦上一张卡片（跨页循环，跳过空卡） |
| 下一张卡片 `card:next` | `Ctrl+Alt+Right` | 选中并聚焦下一张卡片（跨页循环，跳过空卡） |
| 上一页 `page:prev` | `Ctrl+Alt+PageUp` | 上一页卡片 |
| 下一页 `page:next` | `Ctrl+Alt+PageDown` | 下一页卡片 |
| 应用切换 `switchapp` | `Ctrl+Alt+F` | 打开当前卡片的“切换应用”弹窗（原热键保留） |
| 重置网格比例 `reset` | `Ctrl+Alt+R` | 当前布局均分 |
| 打开设置 `settings` | `Ctrl+Alt+S` | 打开车机桌面设置 |
| 还原桌面并退出 `exit` | `Ctrl+Alt+Q` | 还原窗口/任务栏并退出 |

固定的键盘行为保持不变并已在设置界面注明：`Win+←/→` 上一页/下一页、`Win+1…9` 跳到指定页（仅 CardDesk 或被托管窗口在前台时由键盘守卫处理），`F11` 在托管窗口内被屏蔽；Windows 的 `Alt+Tab` 仍由系统管理。

## 实现要点

- 新增 `Hotkeys.cs`：`HotkeyAction` 目录（11 个动作）、`HotkeyCatalog.NormalizeMap`、`HotkeyGesture` 解析/格式化。
  - 组合键必须是 Ctrl/Alt/Shift + 主键，且至少包含 Ctrl 或 Alt；支持 A–Z、0–9、F1–F12、方向键、PageUp/PageDown、Home/End、Insert/Delete、Space/Tab/Enter/Backspace；拒绝 Win 修饰键（与固定 Win 快捷键避免冲突）。
  - 规范化输出如 `Ctrl+Alt+Right`（修饰键顺序 Ctrl→Alt→Shift）；对大小写与空格宽容。
  - `DeskSettings.Hotkeys`（`Dictionary<string,string>`，动作→组合键，空串=禁用）随 `settings.json` 原子保存与备份；`Normalize` 对缺失动作补默认值、保留显式禁用、清空非法值、按目录顺序去重（先到先得）、丢弃未知动作。
- `DeskWindow` 改为动态注册：按 `HotkeyCatalog.All` 的顺序使用 `RegisterHotKey` 注册每个已配置组合键，记录成功/失败日志（`Hotkeys: registered [...]`、`Hotkeys: failed [...]`）；监听 `DeskController.HotkeysChanged` 在设置保存后即时全部重新注册，无需重启；设置/应用选择器/应用目录打开期间 `HotkeysSuppressed=true`，不触发全局动作（同时保护设置窗口录制组合键）。
- 新增控制器动作：`RequestStepCard(±1)`（跨页循环选择下一张非空卡片，详情/聚焦状态先返回桌面，调用 `SelectCard` 聚焦并激活窗口）、`RequestStepPage(±1)`；其余动作复用既有 `RequestMode/RequestSwitchApp/RequestReset/RequestOpenSettings/RequestExit`。
- 设置窗口新增“全局快捷键”区域：每项显示动作名称、说明和当前组合键输入框；点击输入框进入录制（提示“请按下组合键…”），按下新组合键即更新草稿并校验：
  - 非法（无 Ctrl/Alt、只有 Shift、不支持的键、Win 键）→ 状态栏提示原因，不修改；
  - 与其他动作冲突 → 提示被哪个动作占用，不修改；
  - `Esc`、`Delete`/`Backspace`（无修饰键）→ 禁用该项（显示“未设置（点击后按键）”）；
  - 提供“恢复默认快捷键”按钮；全局“恢复默认”也会重置快捷键；保存后立即生效。
- 自动化/诊断命令：`hotkeys`（日志输出当前配置与是否抑制）、`hotkey:<动作>=<组合键>`（校验、保存、即时重注册；留空禁用，如 `hotkey:card:next=Ctrl+Alt+Down`、`hotkey:page:next=`）。

## 规则测试（94/94 通过）

新增 `HOTKEY-01..06`：
- 01：11 个默认组合键互不重复且都能解析为规范形式；
- 02：解析容忍大小写与空格并规范化为 `Ctrl+Alt+Left`，修饰键位与虚拟键正确；
- 03：拒绝无修饰键、只有 Shift、Win 修饰键、未知按键、重复修饰键；
- 04：`NormalizeMap` 缺失补默认、规范化、保留禁用、清空非法项、冲突先到先得、丢弃未知动作；
- 05：`DeskSettings.Normalize` 规范化并深拷贝 `Hotkeys`；
- 06：`TryFormat` 支持键生成规范串、拒绝无 Ctrl/Alt 与未知虚拟键。

## 实机验证（1.3.0，pid 25612）

- 安装：通过 `artifacts\CardDesk-1.3.0-win-x64\Install-CardDesk.ps1 -Autostart` 从 1.2.0 升级，校验 19 个文件，退出 0；启动日志 `Main: CardDesk v1.3.0`；`Hotkeys: registered [mode:default=Ctrl+Alt+1, …, exit=Ctrl+Alt+Q]` 共 11 项、无 `Hotkeys: failed`。
- 真实按键（keybd_event 生成系统按键，全局热键由 RegisterHotKey 捕获）：
  - `Ctrl+Alt+Right` → 日志 `Hotkey: step-card delta=1 selected=1`，自检“当前高亮卡: C2[desktop-pet]”；
  - `Ctrl+Alt+Left` → `Hotkey: step-card delta=-1 selected=0`，自检回到 `C1[dsh]`；
  - `Ctrl+Alt+F` → 日志 `PickerOpen: kind=switch sourceSlot=0 highlighted=0 …`（应用切换弹窗打开）；弹窗打开期间热键被抑制；用 `closepicker` 关闭后 `Ctrl+Alt+Right` 恢复正常切换。
- 动态改键（命令入口，与设置保存共用同一逻辑）：`hotkey:card:next=Ctrl+Alt+Down` → 日志 `Hotkeys: updated` 与 `Hotkeys: registered […card:next=Ctrl+Alt+Down…]`；按 `Ctrl+Alt+Down` 成功切到 C2；按旧键 `Ctrl+Alt+Right` 不再触发（step-card 日志计数 5→5）；`hotkey:card:next=` 禁用后注册列表不含 card:next，按键不触发；恢复 `Ctrl+Alt+Right` 后按键重新可用。
- 校验：`hotkey:card:next=Shift+R` → WARN `Hotkeys: invalid … 快捷键必须包含 Ctrl 或 Alt（不能只用 Shift）`；`hotkey:card:next=Ctrl+Alt+Q` → WARN `Hotkeys: conflict … with=还原桌面并退出`；设置保持原值 `Ctrl+Alt+Right`。
- 设置界面：滚动截图确认“全局快捷键”区域（各行动作、说明与组合键输入框、“恢复默认快捷键”按钮、固定 Win 键说明、版本标签 `CardDesk v1.3.0`）；真实鼠标点击“重置网格比例”输入框后按 `Ctrl+Alt+G`，截图确认输入框高亮为 `Ctrl+Alt+G` 且提示“已将「重置网格比例」设置为 Ctrl+Alt+G（保存设置后生效）”；点击“保存并应用”后日志 `Settings: dialog closed accepted=True` → `Hotkeys: settings applied` → 重新注册列表含 `reset=Ctrl+Alt+G`；随后通过 `hotkey:reset=Ctrl+Alt+R` 恢复默认并确认 `settings.json` 所有快捷键已恢复默认。
- 最终 `settings.json`：`Hotkeys` 11 项为默认组合键；卡片 `C1=dsh C2=desktop-pet C3=microsoft.windows.explorer`、`CurrentMode=custom`、`RunAsAdministrator=False`、排除/静音为空、桌宠目录为空均保持不变。

## 打包与回归

- 发布包：`artifacts\CardDesk-1.3.0-win-x64.zip`，14,608,534 字节，SHA-256 `0A8AE8AE5F53A24B01301760E1DDCB998619E8DA5ECD7E80C0FF3CDBFDAA23FF`；ZIP 沙盒安装/卸载测试 `PKG-01..10 ALL PASS`。
- `CardDesk.dll` 哈希（发布包负载 / 安装版 / `dist` 一致）：`7D175B2C2A656B6EB3C7D299FCD11DA15DBD52C545AE95446629968810673639`。
- `dotnet build -c Release -warnaserror` 通过；规则测试 **94 passed, 0 failed**；完整健康回归 `tests\carddesk-health-check.ps1` **HC-01..12 ALL PASS**（版本 1.3.0、非管理员、托管窗口 2、任务栏隐藏）。
- 最终安装仍为 1.3.0（pid 25612，普通权限），开始菜单仅 `CardDesk.lnk`，HKCU Run 自启动与卸载登记指向最新安装。

## 说明与限制

- 全局热键通过 Win32 `RegisterHotKey` 注册；若组合已被其它程序/驱动占用，会写 WARN 日志（`Hotkeys: failed [...]`）但其余绑定继续生效，设置界面无法预先检测这类占用，只做本应用内冲突校验。
- 未开放 Win 键作为可配置修饰键；系统 `Alt+Tab` 不改写，仍由 Windows 管理；应用切换热键打开的是 CardDesk 当前卡片的“切换应用”弹窗（选择该卡片绑定的应用），不是替换系统 Alt+Tab。
- 录制时无法捕获被系统在到达 WPF 前吞掉的组合（如 `Alt+Tab`、`Ctrl+Alt+Del`）。
- `Win+←/→/数字` 与 F11 屏蔽仍为固定行为，暂未纳入设置项。
