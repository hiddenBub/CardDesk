> 历史记录说明：本文验证的是 **1.2.0** 交付轮的安装包/卸载流程；随后 **1.3.0** 增加了可配置全局快捷键、**1.3.1** 将应用目录滚轮调慢为每格 1 行、**1.3.2** 修复了应用切换等待与启动置顶保留、**1.3.3** 支持应用在卡片之间移动、**1.3.4** 增加拖拽移动并精简重复的卡片顶部按钮、**1.3.5** 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置、**1.4.1** 增加微信语音提示/持续 Toast 与全界面明暗色/中英文，并均重新打包、升级安装；当前版本与最终产物见 [wechat-voice-and-i18n-1.4.1.md](wechat-voice-and-i18n-1.4.1.md)（以及 [pet-focus-peek-1.3.5.md](pet-focus-peek-1.3.5.md)、[drag-move-1.3.4.md](drag-move-1.3.4.md)、[app-move-1.3.3.md](app-move-1.3.3.md)、[hotkeys-1.3.md](hotkeys-1.3.md)、[catalog-scroll-1.3.1.md](catalog-scroll-1.3.1.md)、[app-switch-latency-1.3.2.md](app-switch-latency-1.3.2.md)）与 docs/09。

# 里程碑 5：安装包、卸载还原、权限最小化与 CI — 验证记录

日期：2026-12-30　版本：**1.2.0**　运行环境：Windows 11 x64（普通用户、非管理员 shell；.NET 8 Desktop Runtime 8.0.19）

## 1. 产物
- 发布目录：`artifacts\CardDesk-1.2.0-win-x64\`（脚本 + `app\` 负载 19 个文件）
- 发布包：`artifacts\CardDesk-1.2.0-win-x64.zip`
- 大小：14,600,488 字节（复核修复后的最终包，见第 10 节）
- SHA-256：`9814ED556AC9FC1A9D4ADD4123DDAF5ED648A76DAACB4B0349088536899BE367`
- 负载中 `CardDesk.dll` 与安装版、`card-desktop\dist\CardDesk.dll` 哈希一致：`E4E227321F996D1A3DD2847BCEF9A3D0F2254CC0C0AF77F327D3008AE53C1B4C`

## 2. 沙盒安装/卸载冒烟（`packaging\Test-PackageInstall.ps1`）
对发布目录与发布 ZIP 各执行一次（均为 `-NoRegistry -NoStart`，隔离临时目录，不写注册表/快捷方式，不触碰运行中的真实 CardDesk 与真实 `settings.json`）：

```
PASS PKG-01 sandbox install exits 0
PASS PKG-02 installed executables and runtime files exist
PASS PKG-03 pet peek assets installed
PASS PKG-04 uninstaller copied into install dir
PASS PKG-05 install-info.json matches package version
PASS PKG-06 installed CardDesk.dll matches verified payload
PASS PKG-07 installed files match SHA256 manifest
PASS PKG-08 sandbox uninstall exits 0
PASS PKG-09 install directory removed after uninstall
PASS PKG-10 user settings untouched by sandbox install/uninstall
PACKAGE TESTS: ALL PASS
```
两次均 `PACKAGE TESTS: ALL PASS`；测试期间真实 CardDesk（pid 21688）保持运行不受影响。

## 3. 实机升级安装（在运行中的 1.1.0 安装上执行 `Install-CardDesk.ps1 -Autostart`）
- 安装器输出：版本 1.2.0、已校验 19 个文件；停止当前安装实例 → 复制 → 注册 → 启动新实例，退出码 0。
- 旧实例（pid 21688）正常退出日志：`10:31:57.458 Controller: Exit` → `Taskbar restored`；新实例（pid 4680）启动：`10:31:58.552 Main: starting` → `Main: CardDesk v1.2.0` → `ApplyConfig: completed`。
- 自检（10:32:12）：`版本: 1.2.0`、`进程: pid=4680 管理员=否`、`布局: three 卡片数=3 托管窗口=2 后台停放=1`、`触摸板边缘手势: 已启动=是`、`任务栏: 已隐藏`、`异常恢复快照: 已写入 3 个窗口`。
- 安装目录已清理为干净负载：无旧 EdgeGlide、deploy-test.txt、README.md 等遗留；新增 `install-info.json`、`VERSION.txt`、`SHA256SUMS.txt`、`Uninstall-CardDesk.ps1/.cmd`。
- HKCU 卸载登记：`DisplayName=CardDesk 车机桌面`、`DisplayVersion=1.2.0`、`Publisher=CardDesk`、`InstallLocation=...\Programs\CardDesk`、`DisplayIcon=...\CardDesk.exe,0`、`UninstallString`/`QuietUninstallString` 指向安装目录的 `Uninstall-CardDesk.ps1`、`NoModify=1`、`NoRepair=1`、`InstallDate=20261230`、`EstimatedSize≈15.2MB`。
- `HKCU\...\Run\CardDesk` 仍指向安装路径；开始菜单 `CardDesk.lnk` 指向安装路径；`taskbarVisible=False`。
- 用户配置保留：`CurrentMode=custom`、`CustomModes=0`、`RunAsAdministrator=False`、`ExcludedProcesses=[]`、`MutedMessageSources=[]`、`C1=dsh C2=desktop-pet C3=microsoft.windows.explorer`。

## 4. 实机卸载（CardDesk 运行中，执行安装目录的 `Uninstall-CardDesk.ps1`）
- 卸载器输出：请求退出并还原 → 移除开机自启动项 → 移除卸载登记 → 移除开始菜单快捷方式 → 保留用户数据 → 删除程序文件 → `CardDesk 已卸载。`，退出码 0。
- 卸载后验证：
  - CardDesk 进程已退出；安装目录已删除（`installDirExists=False`，含延迟清理进程）；
  - 日志：`10:32:20.957 Controller: Exit` → `10:32:21.070 Taskbar restored` → `DeskWindow: Closed` → `Main: app.Run returned` → `Main: disposed`；
  - `recovery.json` 不存在、`command.txt` 已消费；
  - `taskbarVisible=True`（任务栏恢复可见）；
  - HKCU Run 的 `CardDesk` 值不存在；`HKCU\...\Uninstall\CardDesk` 不存在；开始菜单快捷方式不存在；
  - 用户数据保留：`%LOCALAPPDATA%\CardDesk\settings.json` 存在且内容/卡片绑定不变（`CurrentMode=custom`，`C1=dsh C2=desktop-pet C3=microsoft.windows.explorer`，`RunAsAdministrator=False`）。

## 5. 实机全新安装（`Install-CardDesk.ps1 -Autostart`）
- 输出：已校验 19 个文件 → 复制 → 注册 → 启动 pid 42240，退出码 0。
- 自检（10:32:43）：`版本: 1.2.0`、`进程: pid=42240 管理员=否`、`托管窗口=2`、`后台停放=1`、`任务栏: 已隐藏`、`异常恢复快照: 已写入 3 个窗口`、`通知监听: Allowed`、`消息中心: 共 0 条`。
- `Run\CardDesk` 值存在并指向安装路径；卸载登记 `DisplayVersion=1.2.0`；开始菜单快捷方式存在；`taskbarVisible=False`。
- 本地 `dist` 重新发布（`-p:Version=1.2.0`）后的 DLL 哈希与安装版一致。

## 6. 构建、测试与健康回归
- `dotnet build card-desktop/CardDesk.csproj -c Release -warnaserror`：**Build succeeded，0 Warning(s)，0 Error(s)**。
- 规则测试：**88 passed, 0 failed**（复核后新增 SELF-01/02；见第 10 节）。
- 完整健康回归脚本 `tests\carddesk-health-check.ps1`（含构建、规则测试、安装/dist 哈希、自检刷新与各字段、恢复快照、日志等级）：**HC-01..12 ALL PASS**，退出码 0。
- 安装器/卸载器脚本已确认在 Windows PowerShell 5.1 下通过语法检查并实际执行成功；普通用户 shell（`elevatedShell=False`）全程无 UAC 提权。
- `packaging\Build-Package.ps1`、`packaging\Test-PackageInstall.ps1`、安装器、卸载器均为 UTF-8（带 BOM 的 .ps1）或纯 ASCII（.cmd/.yml）。

## 7. 权限最小化检查
- `app.manifest`：`<requestedExecutionLevel level="asInvoker" uiAccess="false"/>`；CI 中有强制校验步骤。
- 安装/卸载只写 `%LOCALAPPDATA%` 与 HKCU；实测没有管理员权限、没有 UAC 提示即可完成升级安装、卸载与重装。
- 普通权限下自检报告 `管理员=否`；管理员模式仍为设置中的显式可选项（用户此前已取消，本机保持 `RunAsAdministrator=False`）。

## 8. 测试后状态
- 首轮验证结束时 CardDesk 1.2.0 以普通权限运行（pid 42240，任务栏隐藏、2 个托管窗口、3 张卡片），安装目录为干净负载；开始菜单快捷方式、HKCU Run 自启动、HKCU 卸载登记均指向该安装。复核修复与最终重装后的状态见第 10 节（pid 21516）。
- 用户配置未改变：`CurrentMode=custom`、`CustomModes=0`、`RunAsAdministrator=False`、`ExcludedProcesses=[]`、`MutedMessageSources=[]`、卡片 C1=dsh、C2=desktop-pet、C3=microsoft.windows.explorer。
- 测试前的数据备份放在 `%TEMP%` 下的临时目录，验证完成后均已删除。

## 9. 限制与未覆盖
- GitHub Actions 工作流未在远端实际运行（本机未推送到 GitHub 触发 CI）；已在本机逐条执行等价命令并使用相同脚本，首次推送后需在 Actions 页面确认实际结果。
- 发布包为框架依赖（需要 .NET 8 Desktop Runtime）；未构建自包含/MSI/Inno Setup 安装包。
- 如果 CardDesk 以管理员身份运行且卸载脚本无权结束该进程，脚本会报错并提示先手动退出；普通权限实例的卸载/还原已验证。
- 管理员权限 “helper 拆分” 未实施；当前采用“默认普通权限 + 管理员模式显式可选”的最小权限模型。
- 多显示器混合 DPI 等 M3 遗留项仍需第二台显示器验收。

## 10. 复核与二次修复（2026-12-30 10:35–10:39）

用户要求“再检查检查”后做了一轮独立复核，发现并修复了以下问题：

1. **开始菜单重复快捷方式**：机器上除新安装器创建的 `CardDesk.lnk` 外，还留有旧版手工安装的 `车机桌面.lnk`，指向同一 `CardDesk.exe`。旧卸载器只删除 `CardDesk.lnk`，卸载后会留下失效快捷方式。
   - 修复：安装器创建 `CardDesk.lnk` 后，如发现 `车机桌面.lnk` 指向本安装目录/可执行文件则合并删除；卸载器对 `CardDesk.lnk` 与 `车机桌面.lnk` 两个已知名称都做“仅当目标指向本安装目录才移除”的清理。
   - 验证：崩溃卸载实测输出同时移除两个快捷方式；最终全新安装后开始菜单只剩 `CardDesk.lnk`（实测列出仅此一项）。
2. **崩溃后直接卸载不会还原桌面**：旧卸载器只在“结束了正在运行的 CardDesk 进程”时才检查并执行 `--restore-recovery`。若 CardDesk 已因崩溃/强杀退出但 `recovery.json` 仍在（任务栏隐藏、窗口仍被裁剪），直接卸载会删除程序却留下异常桌面状态。
   - 修复：正常模式（非 `-NoRegistry`）下只要 `recovery.json` 与安装的 `CardDesk.exe` 同时存在，就先执行 `--restore-recovery`，再删除程序；`-NoRegistry` 沙盒测试模式仍只在确实结束了本安装目录进程后才恢复，避免影响真实运行实例。
   - 实测：对运行中的 pid 42240 执行 `Stop-Process -Force` 模拟崩溃 → `recovery.json` 保留、`taskbarVisible=False`；运行修复后的卸载器（CardDesk 不处于运行状态）→ 日志 `Recover: 已从上次异常退出恢复 3 个窗口，失败 0，跳过 0，任务栏已恢复`、`Main: restore-recovery ...`；随后卸载退出码 0，安装目录删除、两个快捷方式/Run 值/卸载登记均移除、`recovery.json` 清除、`taskbarVisible=True`、用户数据与设置保留。
3. **脚本 BOM 回归**：编辑 `.ps1` 时补丁工具移除了 UTF-8 BOM，Windows PowerShell 5.1 解析中文脚本报语法错误（`PARSE ERROR`），当时重建出的包脚本是坏的。
   - 修复：重新为全部 `.ps1` 加回 UTF-8 BOM 并通过 Windows PowerShell 5.1 `Parser.ParseFile` 检查；在 `Build-Package.ps1` 增加硬校验：任何 `.ps1` 不带 UTF-8 BOM 直接中止打包。
   - 验证：4 个脚本 `PARSE OK`；最终 ZIP 的沙盒安装/卸载测试 `PKG-01..10 ALL PASS`。
4. **构建哈希随提交变化**：重新打包时 SDK 把当前 git 提交号写入 `InformationalVersion`，导致仅脚本/文档提交后同一 1.2.0 的 DLL 哈希改变，`HC-04 Installed matches latest dist build` 失败（`installed=072AC152…`、`dist=C9326F…`）。
   - 修复：`CardDesk.csproj` 增加 `<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>`，构建可复现。
   - 验证：最终发布包负载与 `card-desktop\dist\CardDesk.dll` 哈希一致：`E4E227321F996D1A3DD2847BCEF9A3D0F2254CC0C0AF77F327D3008AE53C1B4C`；重新安装后 HC-01..12 全部 PASS。
5. **应用目录自显示复核**（用户追加提问）：`Get-StartApps` 现在确实会列出 `CardDesk`（AppID 为 `…\Programs\CardDesk\CardDesk.exe`），但应用目录数据源 `InstalledAppService.GetAll()` 会经 `AppCatalog.IsSelfApp` 过滤名称 `CardDesk`/`车机桌面`、AppId/快捷方式路径含 `carddesk` 的条目；应用选择器使用 `AppCatalog.GetAllTargets()/GetCardPickerTargets()` 的 `IsSelfTarget` 过滤并拒绝 `AppCatalog.Get("carddesk")`；窗口枚举本身排除自己进程。
   - 验证：最终安装启动日志 `AppCatalog: raw=124 filtered=123`（恰好过滤自身 1 项）；实机诊断 `--list-apps` 输出 123 项、自身匹配 0；`--list-targets` 输出 121 项、自身匹配 0；截图显示“本机应用 · 共 123 个”，可见列表中无 CardDesk；新增规则测试 SELF-01/02（规则测试 88/88）。

### 复核后的最终状态（2026-12-30 10:38）
- 最终发布包 `artifacts\CardDesk-1.2.0-win-x64.zip`：14,600,488 字节，SHA-256 `9814ED556AC9FC1A9D4ADD4123DDAF5ED648A76DAACB4B0349088536899BE367`；沙盒 ZIP 测试 ALL PASS。
- CardDesk 1.2.0 普通权限运行（pid 21516），日志 `Main: CardDesk v1.2.0`、`AppCatalog: raw=124 filtered=123`、`ApplyConfig: completed`；自检 `管理员=否`、`托管窗口=2`、`任务栏: 已隐藏`、`异常恢复快照: 已写入 3 个窗口`。
- 开始菜单只保留 `CardDesk.lnk`；HKCU Run 自启动、HKCU 卸载登记（1.2.0）指向安装目录；`dist`/安装版/发布包负载 DLL 哈希一致（`E4E227…`）。
- 规则测试 88/88；健康回归 `HC-01..12 ALL PASS`；用户配置保持 `CurrentMode=custom`、`RunAsAdministrator=False`、`ExcludedProcesses=[]`、`MutedMessageSources=[]`、卡片 `dsh / desktop-pet / microsoft.windows.explorer`。
