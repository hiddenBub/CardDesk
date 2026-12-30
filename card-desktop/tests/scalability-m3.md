# 里程碑 3（第一批）：接管排除规则、显示器诊断与健康回归

## 排除托管进程（可配置）
- `DeskSettings.ExcludedProcesses`（进程名列表，大小写不敏感、支持末尾 `*` 前缀通配）；`Normalize` 负责去空白/去重/限制 64 项，`Clone` 深拷贝。
- 设置窗口新增“排除托管的进程”输入区（逗号/空格/分号分隔），保存后立即生效；启动和每次保存设置时同步到 `WindowManager.SetUserExcludedProcesses`。
- `WindowManager.GetCandidates` 在枚举阶段跳过所有匹配排除规则的进程，因此这些窗口不会被接管、停放、隐藏或自动纳入工作台；显式绑定同样需要先移除排除项。
- 命令入口 `exclude:notepad, task*` 可即时更新并持久化（`exclude:` 清空），用于自动化与排障。
- 退出/停驻等其他流程仍通过 `GetCandidates` 枚举候选，不需要重复判断。

## 显示器/DPI 诊断
- 启动日志新增 `Display: 1 屏 [\\.\DISPLAY1=2560x1600(primary)...] DPI缩放=1.5`。
- 自检报告新增“显示器”行（屏数、各屏物理边界、工作区、主屏、WPF DPI 缩放）和“排除托管的进程”行。
- 注：完整的“非主屏整窗容器 + 混合 DPI 热插拔重排”仍需后续增量实现；本轮建立了诊断基线与排除机制。

## 健康回归脚本
- 新增 `tests/carddesk-health-check.ps1`（UTF-8 BOM，兼容 Windows PowerShell 5.1）：
  - 构建（检查 0 编译器警告）；运行规则测试。
  - 比对安装版与 `dist` DLL 哈希。
  - 运行时通过命令文件触发 `selfcheck` 并等待新报告；校验版本/运行态/备份/显示器字段。
  - 校验 `recovery.json` 存在与日志等级格式。
- 脚本不关闭或重启用户应用、不改设置，仅写入 `selfcheck` 命令；适合每次部署后执行。

## 验证
- 构建 0 警告 0 错误；规则测试 63/63 通过（新增 EXCL-01..04，OPS-01 覆盖自检字段）。
- 实机 `exclude:notepad`：启动记事本后窗口保持正常可见位置（rect=589,108,1116,965），日志无 Attach/park 记录；`exclude:` 清空后设置恢复空列表。
- 实机设置窗口截图确认显示 `CardDesk v1.1.0 · 配置自动备份已启用`、底部“生成自检报告”按钮；滚动区域包含“排除托管的进程”。
- 实机执行健康脚本（-SkipBuild）：HC-03..HC-11 全部 PASS（HC-01/02 在完整模式下验证）。

## 第二批：显示拓扑变化处理
- DeskWindow 处理 WM_DISPLAYCHANGE 消息：重新读取主屏逻辑尺寸并调整壳窗口大小/位置，再调用 DeskController.OnDisplayChanged() 记录 Display 摘要、重新计算布局并让托管窗口归位。
- 命令 displayrefresh 可触发同一流程；实机日志确认 Display: changed 1 屏 [\\.\DISPLAY1=2560x1600(primary)0,0,2560x1540] DPI缩放=1.5。
- 限制：本机仅有单一显示器，非主屏容器、混合 DPI 跨屏与热插拔多屏场景无法在本机实测，待具备第二显示器环境时验收。
