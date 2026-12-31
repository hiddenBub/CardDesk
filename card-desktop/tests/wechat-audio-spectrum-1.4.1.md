# CardDesk 1.4.1：微信音频频谱融合识别

日期：2026-12-30　版本：**1.4.1**　安装方式：通过发布包升级安装到默认目录（非管理员）

## 本轮需求

- 不能只按微信音频活动时长判断语音通话；加入三分频能量、声纹/频谱指纹匹配、宽带与节奏候选。
- 固定新消息提示音优先判为短消息，不进入通话；持续宽带/铃声候选达到门限后升级为“微信语音提示”持久 Toast；通话结束后关闭。
- 用户要求后续思考/进度说明强制中文，代码和必要英文技术 Token 除外。

## 实现

### 频谱和指纹（`WeChatAudioSpectrum.cs`）

- 2048 样本（或附近 2 的幂）FFT，汉宁窗；输出低（<300 Hz）/中（300–3400 Hz）/高（>3400 Hz）三频带能量、总能量、谱质心、带宽、瞬态密度/节奏强度、33 维对数频带频谱指纹。
- `WeChatFingerprint.Score` 用 33 频带余弦相似度作为声纹重合度；支持将用户提供的固定新消息提示音 WAV/PCM 提取为 33 维指纹并持久化到 `%LOCALAPPDATA%\CardDesk\wechat-notification-fingerprint.json`（只存指纹，不保存音频）。命令 `wechataudio:<wav路径>` 导入、`wechataudio:remove` 删除；UI 中正式配置入口仍在设置层可继续扩展。

### 融合检测器（`WeChatAudioDetector.cs`）

- 固定新消息提示音指纹命中（默认余弦相似度 ≥0.80）时，立即产生 `ShortAlert` 并清空通话活动，不进入语音提示。
- 语音候选：有频谱帧时，仅在**持续活动 + 宽带/节奏或通话提示音指纹/基础提示音匹配**同时满足门限时升级；默认持续活动阈值由 2.5 秒提高到 4.5 秒，宽带持续阈值 4.5 秒。
- 纯中频人声帧（低频+高频占比不足阈值）即使持续活跃，也不会仅因时长升级为通话。
- 语音拥有独立活动保持：短时静音不会立刻关闭；会话结束/微信回到前台时立即调用 `EndSession` 清除活动。保留 `LegacyDurationOnly` 兼容旧流程和原有 VOICE-01..04 回归测试。
- 记录 `LastDecision`：低/中/高能量、宽带、节奏、指纹分数、固定提示音命中、候选与最终语音状态；`spectruminfo` 命令输出诊断。

### 采集（`WeChatAudioCaptureService.cs`）

- 在 Windows 默认渲染设备上使用 NAudio `WasapiLoopbackCapture`，将实时 PCM 转单声道浮点并只保留短时频谱分析，不落盘。
- 本机 Windows 10 19045 不支持 Windows 10 20348+ 的进程树回采入口；该环境自动使用“系统回环 + 微信会话活跃门控”：只有在至少一个被监控微信会话 Active 时才把音频帧送入分析器。Windows 10 20348+ 会走回采模式（当前环境不能实测该分支）。
- 应用退出释放采集和事件资源；微信不在前台时清空缓冲并重置检测器。

### 控制器与 Toast

- `DeskController.MonitorAudioAlerts` 在每个音频帧上调用新检测路径，并读取固定新消息提示音指纹（如已导入）。语音开始时消息中心写入/合并“微信语音提示”并显示持久 Toast；短音仍走原“微信有新消息”短 Toast；语音结束关闭持久 Toast。
- 新增诊断：`spectruminfo`、`wechataudio:<path>`、`wechataudio:remove`、`wechataudio:selftest`。`SelfTest` 仅注入内存合成帧，不写音频文件、不触发 UI 提醒。

## 验证（1.4.1）

- Release 构建：**0 警告 / 0 错误**。
- 规则测试：**121/121 PASS**（原 112 项 + 新增 SPECTRUM-01..04、VOICE-05..09）。覆盖三分频归类、宽带混合信号、同音指纹匹配/异音低相似度、固定新消息提示音不误判通话、持续宽带升级语音、静音宽限期内保持/之后结束、纯中频人声不升级、主动会话结束立即清除。
- 本机采集自测：默认回环在诊断时 **frames=343 / bytes=6,692,864**，微信会话 Inactive 时门控结果为 `active=False low=mid=high=0`（无越权分析其他应用帧）；`wechataudio:selftest` 单帧宽带分析为 `broadband=0.667 low=mid=high=0.26354`，`event=None`，`voice=False`。
- 固定提示音指纹导入：`wechataudio:<test.wav>` 生成 33 个频带指纹；`wechataudio:remove` 删除后文件不存在，均验证成功。
- **未实际拨打/接听微信语音通话，也未用真实微信新消息提示音与用户自定义说唱铃声做现场误报/漏报校准**；当前门限为保守默认值，并保留可调阈值。仅凭回放音频无法 100% 区分“长视频/说唱铃声/真实通话”，但固定新消息提示音指纹优先，纯中频持续声音不再误升级。
- 测试过程中发现测试/应用运行后设置文件状态曾变为 `light` 且 C2 顶部改变；已中止测试、从用户原备份恢复 6 卡配置（C1 dsh/任务管理器/微信、C2 桌宠/msedge、C3 资源管理器、C4 豆包、C5/C6 空，page=0，custom，三项托盘固定不变）并重启确认 `theme=dark language=zh-CN`、消息集为空。
- 最终发布包 rtifacts/CardDesk-1.4.1-win-x64.zip：**14,646,178 字节**，SHA-256 $packageSha；沙盒测试 PKG-01..10 ALL PASS；健康回归 HC-01..12 ALL PASS。\n- 正式安装：文件版本 1.4.1.0，安装进程 pid **22316**（普通权限，自启动已注册）；安装版、dist 与发布包负载的 CardDesk.dll SHA-256 均为 $dllSha。\n- 最终用户配置保持 6 卡：C1=dsh（绑定 dsh、任务管理器、微信）、C2=desktop-pet（msedge、desktop-pet）、C3=explorer、C4=豆包、C5/C6 空；page=0、custom、	heme=dark language=zh-CN，消息集为空，任务栏隐藏。
