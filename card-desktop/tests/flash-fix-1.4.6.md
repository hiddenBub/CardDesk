# CardDesk 1.4.6 卡片内切应用闪屏修复

> 后续（1.4.7）：用户手机录屏复核发现 1.4.6 在 `微信 → DSH` 时仍会出现 DSH 整窗白屏约 0.4 秒。根因是 DSH 被移出屏幕/重新附加后需要重载，1.2 秒超时恰好撤到空白窗口。修复与 OBS 录屏证据见 [flash-fix-1.4.7.md](flash-fix-1.4.7.md)。

## 问题

1.4.5 的翻转动画前 420ms 使用旧页截图和深色“图标卡片”作为目标面；动画结束后只按固定延时撤下覆盖层，没有确认目标应用窗口已经绘制出有效内容。因此最后会从深色图标面（或目标应用的白底首帧）突然切到真实应用，在负载较高或 Chromium/WebView 目标上更容易被感知为闪屏。

另外，快速连续切换时旧覆盖层关闭是异步的，新翻转可能把旧覆盖层截入快照，或在旧层尚未消失时展示第二层。

## 1.4.6 修复

- 翻转目标面优先使用 `PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT)` 截取真实目标窗口画面；只接受非纯色、具有实际内容的目标窗口截图，否则保留图标面回退。
- 动画结束后不再把“动画后 260ms”作为提前撤下条件；必须在切换+激活完成后才进入目标绘制等待（切换本身最长等待 1500ms 作为故障兜底）。
- 目标就绪检查：激活后至少 90ms，轮询目标窗口（40ms 间隔，最多 1200ms；若截图接口本身不可用/被拒绝，300ms 后回退），用同一截图接口确认不是纯白/纯黑/纯色空帧；一旦得到有效内容，就把覆盖层目标面更新为最新真实画面，保持 50ms 后撤下覆盖层，使撤下动作与真实应用内容连续。即使在线截图失败，覆盖层仍保留启动时已截取的真实目标面回退；若启动时也没有目标画面，则以约 160ms 的滑出揭开作为回退，避免深色图标面直接硬切到应用。
- 覆盖层在 100ms 左右仍呈现真实目标画面，而不是深色图标卡片；撤下后真实窗口已经是同一内容。
- 快速连续切换：若 `_cardPrismOverlay` 仍存在，关闭旧层并跳过本次翻转（不再同步截屏到旧覆盖层，也不叠加第二个不透明覆盖层）。

涉及文件：

- `CardPrismOverlayHost.cs`
- `CardPrismOverlayWindow.cs`
- `WindowSurfaceSnapshot.cs`（新增）
- `DeskController.CardTransitions.cs`
- `DeskController.ModeConfig.cs` / `DeskController.cs`（激活句柄传递）

## 复测

1.4.6 候选构建从已安装目录以 CUA 启动，`targetSnapshot` 日志为 `True`：

- `DSH → 微信`：`CardPrism: start ... targetSnapshot=True`；`ApplyConfig activated ...`；`CardPrismOverlay: target surface ready face=2 waitMs=114 snapshot=True`；随后 101ms 覆盖层关闭。
- `微信 → DSH`：`targetSnapshot=True`；`target surface ready face=1 waitMs=90 snapshot=True`；随后 102ms 覆盖层关闭。
- 使用 PowerShell GDI `CopyFromScreen` 约 5fps 录制卡片区域（录屏期间主机仍被微信/DSH 多进程高负载占用）：
  - 1.4.5 的 `微信 → DSH`：`f21` 为深色图标目标面（平均 RGB≈26/35/45），`f22` 直接跳到真实 DSH（≈230/230/231），末帧差值约 198.6。
  - 1.4.6 的 `微信 → DSH`：`f19–f21` 已是真实 DSH 内容（平均≈231/230/230，白像素约 83.8%，非纯白空帧）；`f22` 真实 DSH（≈230.7/230.8/231.5），末帧差值降至约 13.9；没有 >95% 纯白或纯黑空帧。
- 最终 1.4.6 安装包再次双向复测（01:03）：`DSH → 微信` `targetSnapshot=True`、`target surface ready waitMs=101 snapshot=True`，102ms 后关闭；`微信 → DSH` `targetSnapshot=True`、`target surface ready waitMs=94 snapshot=True`，82ms 后关闭。高负载下曾观察到 DSH 目标在线截图持续为空并触发 fallback；此时使用启动时已截取的真实 DSH 目标面直接平滑撤下，若启动时也没有目标画面则自动改用 160ms 滑出揭开，不会硬切深色图标面。

## 说明

1.4.6 的 `CopyFromScreen` 录制帧率受限（约 5fps），因此不能排除 1–2 个 60Hz 帧的亚 200ms 瞬时变化；不过目标面在实际撤下前已经显示真实目标内容，撤下前后画面差值由约 199 降为约 14，且目标截图/就绪状态由应用日志与截图共同确认。若目标应用为纯色界面或 `PrintWindow` 失败，仍会在有界等待后按原图标面回退，不会无限阻挡切换。
