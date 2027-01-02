# 1.4.7 用户三项问题复核记录（2027-01-02）

本轮在用户真实配置（C1=dsh / C2=msedge / C3=explorer，设置 SHA-256 `CEB9AED4…`）上重新部署 `5d8f275` 构建并逐项验证。

## 1. 卡片内切换应用不再露桌面壁纸 / 不再白屏

- 实现依据：1.4.7 的暖停放（旧应用原地遮挡不重挂）+ 覆盖层 `EnsureBackdropBehindApps`（不再无条件 `SetWindowPos(HWND_BOTTOM)`）+ 目标画面就绪后才淡出。
- 本轮实测 `DSH ↔ 微信` 两次切换：
  - `CardPrism: start slot=1 faces=3 rotation=120/-120`
  - `ApplyConfig: reuse-parked` + `warm-park`，没有重新 Attach/重定位旧窗口
  - `CardPrismOverlay: target surface ready face=2 waitMs=1 snapshot=True`、`face=1 waitMs=0`，无 fallback
  - 切换后截图（`artifacts/diag/switch-wechat.png`、`switch-back-dsh.png`）：三卡、顶栏、底栏、卡片间隙均为 CardDesk 自身背景，未出现壁纸；DSH 与微信内容均为真实画面，无白屏。
- 说明：切换瞬间的亚帧级丢帧无法用单张截图排除，该项以 1.4.7 交付时的 OBS 30fps 逐帧验证（8 次切换背景消失事件 0、整窗空白帧 0，见 `flash-fix-1.4.7.md`）为准。

## 2. 单击 C1 → C2 只选中、不放大

- `clickcard:1`（当前选中 C1）：日志仅 `SelectCard: index=1 mode=desktop layout=three`，自检 `当前高亮卡: C2[msedge]`、`视图隐藏=0`，布局仍为三栏。
- 再次 `clickcard:1`（点击已选中卡）：进入聚焦，自检 `视图隐藏=2`；`return` 后回到 `视图隐藏=0`。

## 3. CPU / 输入卡顿

- 进程 CPU：10 秒采样 0.156 CPU 秒 → 总 CPU **0.1%**（16 逻辑核）。
- `perf`：`tickAvg=9.3ms`（修复前 236ms）、`guard avg=0.123ms`、`recent avg=11.7ms`（`candidates=0.002ms`，已缓存）、`notify=0.406ms`、`reposition=0.016ms`、`tray=0.001ms`。
- 修复前 `tickSections` 合计约 143ms/秒；现在 `tickSections` 合计不足 1ms/秒，主 UI 线程占用大幅下降，与输入卡顿消失一致。

## 构建与状态

- `dotnet build card-desktop/CardDesk.csproj -c Release -warnaserror`：0 警告 0 错误。
- 规则测试：`132 passed, 0 failed`。
- 运行进程 pid 1016，版本 1.4.7，原始三卡配置与设置哈希已恢复。
