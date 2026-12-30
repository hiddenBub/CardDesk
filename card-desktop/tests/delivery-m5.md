# 里程碑 5：安装包、卸载还原、权限最小化与 CI — 验证记录

日期：2026-12-30　版本：**1.2.0**　运行环境：Windows 11 x64（普通用户、非管理员 shell；.NET 8 Desktop Runtime 8.0.19）

## 1. 产物
- 发布目录：`artifacts\CardDesk-1.2.0-win-x64\`（脚本 + `app\` 负载 19 个文件）
- 发布包：`artifacts\CardDesk-1.2.0-win-x64.zip`
  - 大小：14,600,312 字节
  - SHA-256：`68CEEE97C4D67CDE264C2EC04B1774B1C1542FEAA4B57F3278ACD23936D6FCE7`
- 负载中 `CardDesk.dll` 与安装版、`card-desktop\dist\CardDesk.dll` 哈希一致：`C9326F0CF2331DBEF5B20FE605B08B6BD1740EF2759F004087503E23380CC303`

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
- 规则测试：**86 passed, 0 failed**。
- 完整健康回归脚本 `tests\carddesk-health-check.ps1`（含构建、规则测试、安装/dist 哈希、自检刷新与各字段、恢复快照、日志等级）：**HC-01..12 ALL PASS**，退出码 0。
- 安装器/卸载器脚本已确认在 Windows PowerShell 5.1 下通过语法检查并实际执行成功；普通用户 shell（`elevatedShell=False`）全程无 UAC 提权。
- `packaging\Build-Package.ps1`、`packaging\Test-PackageInstall.ps1`、安装器、卸载器均为 UTF-8（带 BOM 的 .ps1）或纯 ASCII（.cmd/.yml）。

## 7. 权限最小化检查
- `app.manifest`：`<requestedExecutionLevel level="asInvoker" uiAccess="false"/>`；CI 中有强制校验步骤。
- 安装/卸载只写 `%LOCALAPPDATA%` 与 HKCU；实测没有管理员权限、没有 UAC 提示即可完成升级安装、卸载与重装。
- 普通权限下自检报告 `管理员=否`；管理员模式仍为设置中的显式可选项（用户此前已取消，本机保持 `RunAsAdministrator=False`）。

## 8. 测试后状态
- CardDesk 1.2.0 以普通权限运行（pid 42240，任务栏隐藏、2 个托管窗口、3 张卡片），安装目录为干净负载；开始菜单快捷方式、HKCU Run 自启动、HKCU 卸载登记均指向该安装。
- 用户配置未改变：`CurrentMode=custom`、`CustomModes=0`、`RunAsAdministrator=False`、`ExcludedProcesses=[]`、`MutedMessageSources=[]`、卡片 C1=dsh、C2=desktop-pet、C3=microsoft.windows.explorer。
- 测试前备份的数据目录位于 `%TEMP%\carddesk-data-backup-20261230-103153`（仅用于本次验证兜底，可删除）。

## 9. 限制与未覆盖
- GitHub Actions 工作流未在远端实际运行（本机未推送到 GitHub 触发 CI）；已在本机逐条执行等价命令并使用相同脚本，首次推送后需在 Actions 页面确认实际结果。
- 发布包为框架依赖（需要 .NET 8 Desktop Runtime）；未构建自包含/MSI/Inno Setup 安装包。
- 如果 CardDesk 以管理员身份运行且卸载脚本无权结束该进程，脚本会报错并提示先手动退出；普通权限实例的卸载/还原已验证。
- 管理员权限 “helper 拆分” 未实施；当前采用“默认普通权限 + 管理员模式显式可选”的最小权限模型。
- 多显示器混合 DPI 等 M3 遗留项仍需第二台显示器验收。
