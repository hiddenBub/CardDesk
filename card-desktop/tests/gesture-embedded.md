# 内嵌触摸板手势与 HUD（R51）

## 实现
- CardDesk 内嵌 CardDesk.EdgeGestures.EmbeddedEdgeGestureService，复用 EdgeGlide 的 Precision Touchpad Raw Input、EdgeGestureEngine、亮度 WMI 控制和 Core Audio 音量控制；不再启动独立 EdgeGlide.exe，也不再持有旧子进程。
- 内嵌服务保留独立 InputPump 隐藏窗口和 WH_MOUSE_LL 指针抑制，启动时注册 Precision Touchpad（HID UsagePage 0x0D / Usage 0x05，RIDEV_INPUTSINK | RIDEV_DEVNOTIFY）。
- HUD：EdgeGestureHudWindow 以两层独立透明竖条放在内容区左右边缘；左侧顶部太阳/发光图标 + 纵向亮度条，右侧顶部喇叭图标 + 纵向音量条，Window Opacity 固定为 1，自动隐藏只切换内容 Visibility，避免 WPF layered window 的 Opacity=0/1 失效。
- HUD 提供 WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE，不抢焦点、不拦截点击。
- 控制器空闲时执行 managed LOH compaction / GC.Collect，目标降低 CardDesk 工作集与私有内存波动。

## 验证
- 构建成功，0 警告 0 错误；CardDeskRuleTests 45 passed, 0 failed。
- 内嵌手势启动日志确认 Precision Touchpad detected and Raw Input registered；Task/Process 确认 EdgeGlide 进程数为 0。
- 诊断命令分别显示 brightness/volume HUD 截图，确认左太阳图标+亮度竖条、右喇叭图标+音量竖条，连续切换显示正常。
- 内嵌手势后 CardDesk 的内存工作集仍约 178–222MB，私有内存约 122–150MB；销毁独立 EdgeGlide 进程约减少 28MB 工作集，但 150MB 的严格目标仍受 WPF 渲染、运行时和 Windows Forms/WPF 资源影响，后续继续 profiling。
