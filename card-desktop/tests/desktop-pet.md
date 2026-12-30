# 桌面宠物（本地常驻、零额外 token）

CardDesk 中央卡片提供本地宠物“鲸鱼娘”，不启动独立宠物进程、不向 DSH 发送模型请求、不修改 DSH 会话。宠物待机/工作动画读取本机 `whale-girl` PNG 精灵；状态来自 CardDesk 已有 `DshMetricsService` 的本地会话日志只读快照。

## 位置与动画规则
- 中央 C2 卡高亮桌宠本体时，宠物居中显示在 C2 卡里，其他卡不显示偷看副本。
- C1 高亮时（宠物不在选中的 C1），偷看图贴在 **C1 框线右侧外**；C3 高亮时贴在 **C3 框线左侧外**；C2 高亮的是非桌宠应用时，偷看图贴在 **C2 框线顶部外**。
- 切换高亮卡时先显示旧位置的 walk-out 过渡，再在目标卡边缘显示偷看/Normal，避免把宠物本体搬到别的卡。偷看层是一个独立置顶、透明、点击穿透的窄窗口，不遮挡应用输入。
- 用户提供四张 `Downloads/desktoppet/{left,right,top,bottom}.png` 偷看姿态；原图是不透明白底棋盘格，CardDesk 使用处理为 RGBA 的副本（外轮廓以外透明）并放到安装目录 `pet-assets/clean`。缺自定义图时回退到本机 whale-girl 精灵帧。文件映射按用户要求：**C1 右边框使用 `left.png`，C3 左边框使用 `right.png`，C2 顶部使用 `top.png`**。

## 本地资源与配置
- 桌宠是 CardDesk 的虚拟本地目标 `desktop-pet`，没有 exe、没有 ProcessPatterns、不进入普通进程托管。C2 固定保留微信/浏览器绑定并优先显示桌宠条目；从中央卡的应用菜单选择其他绑定时，宠物切换为 C2 顶部偷看，仍可通过同一中心的桌宠条目切回。
- 相关代码：`DesktopPet.cs`（状态/精灵/自定义偷看图/位置引擎）、`DesktopPetPeekWindow.cs`（透明置顶点击穿透偷看窗）、`DeskController.cs` 的 `DrawDesktopPet/RefreshPetVisual` 与 `DeskView.cs` 的 `PetDrawRequested` 绘制钩子。
- 图像清理工具：`tools/PetBackgroundCleanup` 将边界连通的近白棋盘底清除为透明，输出为 RGBA PNG；安装版发布时同时复制到 `pet-assets/clean`。

## 验证
- Release 构建：0 警告、0 错误；规则测试 56/56 通过（含 C1 右侧、C3 左侧、C2 顶部的框线外几何断言）。
- 实机截图验证：C1 右侧透明偷看、C3 左侧透明偷看、C2 顶部透明偷看及中央桌宠本体。
- 常态运行只读取本机精灵 PNG 与 DSH 日志快照；没有新增模型调用，因此没有额外 token 消耗。
