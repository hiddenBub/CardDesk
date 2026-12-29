# 橙色复选框与单选框样式（R46，2026-12-28）

## 实现

- 新增 `UiTheme.cs`，在 `Program.Main` 创建 `Application` 后调用 `UiTheme.Apply(app)`，向应用资源注册 `CheckBox` 与 `RadioButton` 的隐式样式；所有当前及后续 WPF 复选框/单选框自动生效，无需逐个设置。
- 自定义 `ControlTemplate`：
  - 选中（`IsChecked=True`）填充橙色 `#FFFF8A3D`（与项目强调色一致），复选框显示白色对勾，单选框显示白色圆点；
  - 未选中为深色 `#FF111B24` 底、`#FF4A6072` 边框；悬停与键盘聚焦时边框变为橙色；禁用时透明度 0.45；
  - 复选框支持不确定状态（橙色填充 + 白色横线）；
  - 文本通过 `ContentPresenter` 绑定原有 `Foreground/FontSize/FontFamily`。
- 项目中目前所有 CheckBox 均位于 `SettingsWindow`（无本地 Style 覆盖，自动应用全局样式）；当前源码没有 RadioButton 实例，全局 RadioButton 样式已就绪供新增/后续控件使用。

## 验证

- 模板解析：使用 Windows PowerShell `-Sta` + WPF `XamlReader.Parse` 解析 `UiTheme` 中两份模板，结果均为 `ControlTemplate`，目标类型分别为 `CheckBox` 和 `RadioButton`。
- 构建：Release 0 警告 0 错误；规则测试 `45 passed, 0 failed`；安装版与 `dist` `CardDesk.dll` SHA256 均为 `F4A582935DD841D7777594F571D91FA31519716D8EF646573A76E30B360A3560`。
- 部署/权限：用户通过 UAC 确认管理员启动；最终 CardDesk pid `20620`、EdgeGlide pid `35348`（管理员），Taskmgr pid `28236`；日志 `Main: elevated instance launched pid=20620`、`Main: RunAsAdministrator=true; already elevated`、`Main: starting`、`ApplyConfig: completed 车机桌面已就绪`；settings 哈希 `1292E614AFEE7F36`、`RunAsAdministrator=True`。
- 界面实机：打开设置窗口截图，顶部“顶部状态监控”中 4 个已勾选“显示”复选框均已呈橙色填充 + 白色对勾，无蓝色/白色默认复选框残留。由于 CardDesk 现为管理员进程，普通权限自动化的滚轮/点击被 UIPI 拦截，无法自动滚动验证下方“长期循环模式/启动方式”复选框；它们与上方复选框使用同一全局 CheckBox 样式。当前源码无 RadioButton 实例，无法做其视觉实机验证，仅完成模板解析。

## R45 按钮路径后续实机确认

用户在 21:08 左右点击设置中的“立即以管理员身份重启”并在 UAC 点“是”，日志随后记录：

- `21:08:15.145 Controller: Exit`
- `21:08:15.164 EdgeGlide: stopped`
- `21:08:15.272 Main: RunAsAdministrator=true; already elevated`
- `21:08:15.283 Main: elevated-takeover requested; waiting for previous instance to exit`
- `21:08:15.484 Main: starting`
- `21:08:18.938 EdgeGlide: started pid=40456`
- `21:08:19.038 ApplyConfig: completed 车机桌面已就绪`

随后新构建再次以管理员启动为 CardDesk pid20620（UAC 确认），说明 R45 按钮 → UAC 同意 → 旧实例退出 → 管理员新实例互斥接管的完整路径已完成实机验证，不再只是代码实现。
