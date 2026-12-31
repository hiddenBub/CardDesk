> 历史记录说明：本文验证的是 **1.3.5**；随后 **1.4.0** 增加微信语音提示/持续 Toast 与全界面明暗色/中英文并重新打包安装；当前版本见 [wechat-voice-and-i18n-1.4.0.md](wechat-voice-and-i18n-1.4.0.md)。

# CardDesk 1.3.5：C1/C3 展开（聚焦）时桌宠改用顶部偷看位置

日期：2026-12-30　版本：**1.3.5**　安装方式：通过 1.3.5 发布包升级安装到默认目录（非管理员）

## 问题反馈

用户反馈：“桌宠在 C1 和 C3 展开时应该切换成顶部类似 C2 的偷看图片”。

## 根因

复现时 CardDesk 正处于 C1 的聚焦（展开）状态：C1 占满整行宽度，而桌宠仍然停在旧三栏布局里 C1 的右侧边缘，显示的是侧边偷看图。代码定位：

- `DeskController.RefreshPetVisualCore` 对所有 `_viewMode != "desktop"` 直接早退：
  - 只把 `_state.PetPlacement.Visible` 设为 false；
  - **没有更新也没有隐藏独立的 `DesktopPetPeekWindow` 偷看浮窗**。
- 因此从三栏桌面进入聚焦时，上一帧的 `DesktopPetPeekWindow` 会留在旧位置、旧侧向（C1 的右侧边、C3 的左侧边），而聚焦卡片宽度已变成整行，看起来就是“桌宠卡在旧位置/侧边偷看”。C2 在三栏布局下走的是 `Top` 偷看位置，所以视觉上“类似 C2 的顶部偷看图片”。
- 详情（detail）模式也存在同样隐患：旧偷看浮窗不会被隐藏。

## 修复

- `DeskController.RefreshPetVisualCore`：
  - 仅 `_viewMode == "detail"` 时走隐藏分支：标记 `PetPlacement.Visible=false`，并显式调用 `_petPeekWindow.HidePeek()`；详情全屏不再残留偷看浮窗。
  - `_viewMode == "focus"` 继续走正常的桌宠布局计算，不再早退。聚焦时 `VisibleCardIndices` 只有当前展开卡片、`ColumnSpans` 为 `{12}`（单个全宽卡片）：
    - 展开的 C1/C3（非桌宠卡）→ `PetLayoutEngine.SideForCard(0, 1, petCardSelected:false)` 返回 **Top**，`Compute` 把偷看位置放在展开卡片顶部居中；`DesktopPetPeekWindow` 使用用户提供的 `top.png`（与 C2 顶部偷看相同的图片）。
    - 展开的 C2 且顶部就是 `desktop-pet` 时仍保持 `Inside` 居中陪伴（PET-14）。
    - 聚焦时清除 `_petWalkInProgress`，避免残留三栏时代的“侧边离开”动画位置。
  - 三栏桌面的原有位置不变：选中 C1 仍从右侧边偷看、选中 C3 仍从左侧边偷看、选中非桌宠 C2 仍从顶部偷看。
- 测试：
  - 将此前编号重复的启动迁移测试 `PET-11` 重命名为 **PET-12**（原 `PET-11 center pet remains inside C2...` 保留），消除两个测试同名的编号冲突。
  - 新增 **PET-13**：单列全宽（聚焦）非桌宠卡时使用 Top 偷看、顶部居中且在卡片上边界之外。
  - 新增 **PET-14**：聚焦桌宠卡时仍居中在卡片内部（Inside）。
  - 规则测试总数从 106 增至 **108**。

## 验证（1.3.5）

- 测试构建（pid 23488，版本 1.3.5，代码与最终发布一致）：
  - `focus:0` 聚焦 C1 后执行 `petstate`：
    - `DesktopPetState: card=1 col=0 side=Top anim=False state=think frame=0 source=本机 whale-girl + 自定义偷看图 peek=Top pending=False`
    - 截图：桌宠位于 C1 展开卡片的顶部居中，显示顶部正面偷看图（不再是旧 C1 右侧边缘的侧边图）。
  - `focus:2` 聚焦 C3 后执行 `petstate`：
    - `DesktopPetState: card=1 col=0 side=Top anim=False state=think frame=0 source=本机 whale-girl + 自定义偷看图 peek=Top pending=False`
    - 截图：桌宠同样位于 C3 展开卡片的顶部居中，使用顶部偷看图（不再是旧 C3 左侧边缘）。
  - `return` 返回三栏桌面后恢复原有选中状态与桌面布局；测试前配置已备份，最终安装后核对与备份一致。
- 详情模式：代码分支已改为显式 `HidePeek` 隐藏旧浮窗（本轮视觉验证聚焦 C1/C3；未另行做详情截图）。
- Release 构建：0 警告、0 错误。
- 规则测试：**108/108 PASS**。
- ZIP 沙盒安装/卸载：`PKG-01..10 ALL PASS`。
- 升级安装 1.3.5 成功：pid **17028**，普通权限，启动日志 `Main: CardDesk v1.3.5`；11 项热键注册成功。
- 发布包：`artifacts/CardDesk-1.3.5-win-x64.zip`，**14,614,794 字节**，SHA-256 `C0111EA289D1666503E3C1D671626B44CE8078C358A9780FA713BBF5ADB74B02`。
- 负载 / 安装版 / `dist` 的 `CardDesk.dll` 哈希一致：`C57DBF81F804AD9A5CF68E8E6854F3DF48CD83553806DE4F0501A85CE625572B`。
- 健康检查：`tests\carddesk-health-check.ps1` **HC-01..12 ALL PASS**。
- 最终用户配置保持（与测试前备份一致）：C1=`dsh`（绑定 dsh、任务管理器、微信），C2=`desktop-pet`（绑定 msedge、desktop-pet），C3=资源管理器，C4=豆包，C5/C6 空；`CurrentPage=0`、`CurrentMode=custom`、11 项默认热键、`RunAsAdministrator=false`。

## 说明与限制

- 本次只改变**聚焦/展开视图**的桌宠偷看位置（C1/C3 改为顶部居中）；三栏桌面模式下的左右侧偷看行为保持不变。
- 聚焦 C2 且顶部为桌宠时仍显示卡片内居中陪伴，不改为顶部偷看。
- 详情（全屏）模式下隐藏桌宠偷看浮窗，避免旧浮窗残留；返回桌面后恢复。
- 桌宠仍使用现有 `top.png` 偷看图；如果以后更换 `top.png`，聚焦 C1/C3 与 C2 会同步使用新图。
