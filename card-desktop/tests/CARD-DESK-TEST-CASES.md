# CardDesk 功能测试用例

> 证据说明（2026-12-27）：本文件与 `test-results.md` 是历史轮次的用例/记录，不是当前源码全量已通过的声明。当前实现状态、关闭/原生顶部栏/恢复的未闭环项及新验收矩阵见 [docs/README.md](../docs/README.md)，尤其是 [03-close-lifecycle.md](../docs/03-close-lifecycle.md) 与 [07-roadmap-and-acceptance.md](../docs/07-roadmap-and-acceptance.md)。

约定：阻塞（P0/P1，影响启动、主界面、卡片切换/布局、应用目录、退出还原）立即修复；非阻塞（P2/P3，视觉细节、便利功能）本轮结束后修复。每轮执行结果记录到同目录 `test-results.md`。

## A. 启动与退出
| 编号 | 级别 | 前置 | 步骤 | 期望 |
|---|---|---|---|---|
| A1 | P0 | CardDesk 未运行 | 启动 exe | 主窗口可见，任务栏隐藏，3 张默认卡片加载，日志无 fatal |
| A2 | P1 | 运行中 | --command exit | 恢复任务栏、关闭/还原受管窗口、进程退出，exit code 0 |
| A3 | P1 | 运行中 | 重启 CardDesk | settings.json 保留卡片布局、壁纸、托盘、状态项 |
| A4 | P2 | 运行中 | 检查日志 | 无未处理异常/Command error |

## B. 应用目录（最近应用最左侧）
| 编号 | 级别 | 步骤 | 期望 |
|---|---|---|---|
| B1 | P0 | 命令 appcatalog | 窗口打开、在最顶层、无异常日志 |
| B2 | P1 | 检查条目数 | 与 Get-StartApps 过滤结果一致（当前 125），含 UWP/MSIX |
| B3 | P1 | 检查过滤 | 无 .url/http/帮助/主页/手册/卸载器条目 |
| B4 | P1 | 查找有图标的条目 | 软件自身图标显示，图标存在时不显示首字占位 |
| B5 | P1 | 查找无图标的条目 | 显示应用名首字，且不与图标重叠 |
| B6 | P1 | 滚轮向下多次 | 可平滑慢速滚动到最后一个应用，无瞬移 |
| B7 | P1 | 观察滚动条 | 5px 圆角，轨道白色、滑块灰色，滑块随滚动移动 |
| B8 | P1 | 悬停应用卡片 | 柔和主题高亮，无系统默认整块方块，圆角完整 |
| B9 | P1 | 点击关闭按钮 | 目录关闭，不做应用启动 |
| B10 | P2 | 点击某个应用 | 应用启动并向右侧卡片/最近应用方向工作（至少不崩溃） |
| B11 | P2 | 观察窗口位置 | 覆盖中间内容区，上下左右外扩 2px，圆角 22，5 列居中 |

## C. 卡片布局与循环
| 编号 | 级别 | 步骤 | 期望 |
|---|---|---|---|
| C1 | P0 | 命令 cyclelayout 连续 3 次 | three -> two -> one -> three，卡片宽度随布局变化 |
| C2 | P1 | 检查 settings.layout | 与当前布局一致，重启保持 |
| C3 | P1 | 命令 nextpage / prevpage（>3 卡） | 页码正确循环，到末页回首页 |
| C4 | P1 | 单卡/2 卡/3 卡时关闭卡片 | 卡片左移，尾部空槽不显示，剩余卡铺满 |
| C5 | P1 | 2 卡关闭后拖分隔条 | 只保存到 TwoSpans，不污染 ThreeSpans |
| C6 | P1 | reset 命令 | 当前可见卡均分 12 列 |
| C7 | P2 | 命令行 exit 后检查 | 任务栏恢复，受管窗口恢复原样式 |

## D. 卡片切换应用 / 应用适配
| 编号 | 级别 | 步骤 | 期望 |
|---|---|---|---|
| D1 | P0 | 选择卡片 1，切换到浏览器/终端等已知应用 | 新应用窗口出现在卡片内，旧应用关闭或移出 |
| D2 | P0 | 切换到应用目录中的任意已安装应用 | 生成动态 target，窗口出现并绑定（不要求全部可无头自动化） |
| D3 | P1 | 重启后检查动态 AppKey | settings 不被 Normalize 清空，卡片保留应用 |
| D4 | P1 | 切换到同应用另一张卡 | 不允许重复占用，提示已使用 |
| D5 | P1 | 选择空卡片添加应用 | 优先填当前页空槽，满页新建页 |
| D6 | P1 | 关闭中间卡后添加应用 | 添加进剩余空槽，不覆盖已有应用 |
| D7 | P2 | 切换 Chromium/Tauri/Win32/UWP 应用 | 卡片标题/客户区对齐/圆角裁剪无异常，可统一适配 |
| D8 | P2 | 切换为循环模式后检查 | 按设定周期在情景模式/卡片应用间循环，重启保持 |
| D9 | P1 | 切换 Notepad/360压缩 等 KnownFolder GUID AppID | 解析真实路径并启动，窗口 attach 到卡片 |
| D10 | P1 | 切换 Settings/Photos 等 UWP AppID | ApplicationFrameHost/SystemSettings 通用匹配，窗口 attach 到卡片 |
| D11 | P1 | 切换 #32770 对话框类 Win32 应用 | 不被 WindowManager 全局排除，可进入卡片管理 |
| D12 | P2 | 打开与关闭 AppPicker | `switchapp` / `closepicker` 命令可打开关闭；搜索框可按名称/AppKey 过滤全部动态应用 |
| D13 | P2 | 使用 cyclemode:1 开启循环并等待 1 分钟 | 自动从常规切换到编程模式并更新三张卡片，关闭后可恢复默认 |
| D14 | P1 | 切换 Windows Security 等标题本地化的 UWP AppID | ApplicationFrameHost 按不可变 AppID 包/app 身份匹配，等待冷启动窗口，handle 显示在 ApplyConfig handles 并 attach 成功 |

## E. 聚焦与详情
| 编号 | 级别 | 步骤 | 期望 |
|---|---|---|---|
| E1 | P1 | desktop 点击卡片 | 进入 focus：占满中间 |
| E2 | P1 | focus 再点击标题 | 返回三屏（不闪屏） |
| E3 | P1 | one 布局点击卡片或 detail 命令 | 进入 detail 全屏，顶部 shield 返回主页 |
| E4 | P1 | detail 点击顶部任意处 | 返回三屏，shield 隐藏 |

## F. 托盘、状态、设置、快捷键
| 编号 | 级别 | 步骤 | 期望 |
|---|---|---|---|
| F1 | P1 | 设置开关并关闭（X/取消） | 不残留黑卡，主画布重绘，z-order 正常 |
| F2 | P1 | Win+Shift+S 截图后取消 | 主窗口自动置底，卡片不变黑 |
| F3 | P1 | 托盘下拉、固定项 | 固定项显示在顶部，设置能切换 |
| F4 | P1 | 音量/网络/壁纸命令 | 不崩溃，状态更新 |
| F5 | P2 | Ctrl+Alt+R/F/S/Q | 重置、切换应用、设置、退出还原有效 |

## 阻塞判定
- P0 立即停止其他工作并修复（启动失败、空白/黑屏、目录打不开、卡片切换丢应用、退出不恢复）。
- P1 本迭代内修复并回归。
- P2/P3 记录到结果表，本轮测试结束后按优先级修复。

## R17 卡片容量、固定归属、调度与分页测试用例（实现并执行）

### A. 纯规则矩阵（tests/CardDeskRuleTests/Program.cs，命令 `dotnet run --project tests/CardDeskRuleTests/CardDeskRuleTests.csproj -c Release`）
覆盖 37 项，全部 PASS：

#### 规则1：当前页占用卡片少于3张（卡片可启用堆叠）
| 编号 | 前置占用 | 高亮 | 来源 | 预期 |
|---|---|---|---|---|
| R1-01 | 0卡 | 任意 | 最近应用 | 新卡C1，不写旧卡栈 |
| R1-02 | C1=1应用 | C1 | 最近应用 | 新卡C2而非加入C1 |
| R1-03 | C2=2应用、C1/C3空 | C2 | C2添加按钮 | 新卡C1（最早空槽） |
| R1-04 | C1=2、C3=1、C2空 | C1 | 非高亮C3添加按钮 | 仍新建C2，填按钮卡已有空位不是继续塞C3 |
| R1-05 | C2=3、C1/C3空 | C2 | 最近应用 | 新卡C1，占用槽不足3优先新卡 |

#### 规则2：3个占用卡，高亮卡有容量（BoundApps <3）
| 编号 | 占用 | 高亮 | 来源 | 预期 |
|---|---|---|---|---|
| R2-01 | 1/1/1 | C2 | 最近应用 | 追加C2 |
| R2-02 | 1/1/1 | C2 | C2添加按钮 | C2 |
| R2-03 | 1/1/1 | C2高亮 | 非高亮C3添加按钮 | 按钮卡C3 |
| R2-04 | 3/2/3 | C2 | 最近应用 | C2（2→3） |
| R2-05 | 3/3/2 | C1 | 非高亮C3添加按钮 | C3（按钮有容量即使C1/C2满） |
| R2-06 | 3/2/3 | C2 | 非高亮C3添加按钮（C3满） | 高亮C2便利承接 |
| R2-07 | 1/3/3 | C1 | 非高亮C2添加按钮（C2满） | 高亮C1 |

#### 规则3：3个占用卡，高亮卡已满（=3）且并非所有卡都满
| 编号 | 占用 | 高亮 | 来源 | 预期 |
|---|---|---|---|---|
| R3-01 | 3/1/2 | C1满 | 最近应用 | 按C1→C2→C3顺序第一个有容量：C2 |
| R3-02 | 3/2/1 | C1满 | 最近应用 | C2（选第一个空位卡而非最少应用数） |
| R3-03 | 3/1/2 | C1满 | C1高亮添加按钮 | C2 |
| R3-04 | 3/2/3 | C1满 | 非高亮C2添加按钮（C2有容量） | C2 |
| R3-05 | 3/3/1 | C1满 | 非高亮C2添加按钮（C2也满） | 遍历顺序第一个有容量C3 |
| R3-06 | 2/3/3 | C2满 | 非高亮C3添加按钮满 | 遍历顺序第一个有容量C1 |
| R3-07 | 2/3/3 | C2满 | 最近应用 | C1 |

#### 规则4：当前页3卡全满（3/3/3=9应用）
| 编号 | 前置 | 预期 |
|---|---|---|
| R4-01 | 仅第一屏全满，最近应用打开第10个 | 自动追加第2屏，C4为新卡，NeedsNewPage=true |
| R4-02 | 仅第一屏全满，从满卡添加按钮打开第10个 | 追加第2屏C4 |
| R4-03 | 第二屏已存在且为空卡 | 切到已有第二屏的C4，不重复建屏 |
| R4-04 | 第二屏已有3卡但C4仍有容量 | 切到第二屏，放C4（页内容量规则） |
| R4-05 | 第二屏仅2个占用卡 | 优先新卡C6，不堆入已有卡 |
| R4-06 | 第二屏也全满，第三屏有容量 | 顺延到第三屏第一个有容量卡C7 |
| R4-07 | 4屏共12卡全部3应用 | 不再创建屏幕，拒绝放置并提示已满 |
| R4-08 | maxPages=2 两屏全满 | 达上限拒绝，不越界 |

#### 归属、持久化与迁移
- OWN-01..07：添加第一个成为顶部；第二/第三保留旧绑定；重复添加拒绝；超过3拒绝且不改当前顶部；`ActivateBoundApp`只改AppKey不动BoundApps；未绑定不可激活；Clone深复制。
- MIG-01：旧单应用 `AppKey` settings 自动迁移为每卡 `BoundApps=[AppKey]`。
- MIG-02：超过3截断、跨卡重复剔除、空/重复key清理、active顶部与绑定保持一致。
- MIG-03：`BoundApps` 与活动 `AppKey` JSON 序列化再读一致（真实重启后6槽、9+1绑定仍在）。

### B. 实机集成回归（2026-12-27 03:00–03:34）
| 场景 | 操作/日志 | 结果 |
|---|---|---|
| 旧配置迁移 | 运行中重启读取旧 settings AppKey | 三卡各自动生成 BoundApps，正常接管DSH/有道/Clash |
| 规则2 最近应用进高亮卡 | C1高亮，点最近未绑定浏览器 | `PlaceApp key=edge origin=recent highlighted=0 -> slot=0 reason=highlighted-or-recent`; C1 `[dsh,edge]=>edge`; C2/C3不变 |
| 规则2 同卡固定顶部调度 | 最近点DSH再点Edge | `BoundActivate homeSlot=0 topChanged=true`; C1始终 `[dsh,edge]`，仅=>dsh/=>edge变化；其他卡不变 |
| 规则2 非高亮添加按钮有容量 | C1=[dsh,edge]非高亮，C2高亮，点C1添加选记事本 | `PickerOpen kind=add sourceSlot=0 highlighted=1`; `PlaceApp ... -> slot=0 reason=button-card`; C1 `[dsh,edge,notepad]=>notepad` |
| 规则2 非高亮满回退高亮 | C1满3，C2有道1高亮，点C1添加选VS Code | `button=0 highlighted=1 -> slot=1 reason=fallback-highlighted`; C2 `[有道,code]=>code`; C1不变 |
| 规则3 最近应用全卡高亮满遍历 | C1满3高亮，C2=[有道,code]有1格，点最近未绑定微信 | `highlighted=0 -> slot=1 reason=first-available-card`; C2 `[有道,code,微信]=>微信`，未覆盖旧绑定 |
| 规则2/3 非高亮按钮有容量 | C2满3高亮，C3=[clash]1应用，点C3添加选终端 | `button=2 highlighted=1 ->slot=2 reason=button-card`, C3 `[clash,terminal]` |
| 填充至全满 | C3添加字符映射表 | `[clash,terminal,charmap]=>charmap`，三卡各3共9应用，仍第1屏 |
| 规则4 满页自动翻屏 | 点最近新应用Explorer | `slot=3 page=1 count=1 reason=next-screen-new-page needsNewPage=True pages=2`，settings自动写CurrentPage=1、Cards=6；底部显示 `屏幕一` `屏幕二`，屏幕二橙色高亮，首卡承载Explorer |
| 缺陷修复 | 翻屏后初版给Explorer静态LaunchPath为system32\explorer.exe导致path missing/15s假完成 | 改为 `%WINDIR%\\explorer.exe`；重启后日志 `Launch: C:\WINDOWS\explorer.exe` + Attach CabinetWClass `0x1502F6`，截图确认第2屏真实Explorer标题栏和底部两个屏幕按钮 |
| 规则4 不足3卡时添加不误翻页 | 旧冒烟：关闭后dsh,terminal,_，聚焦terminal新增notepad；另实测从focus添加 | 新卡落在当前屏C3，状态变desktop three，三窗口侧栏同屏显示；无第2屏；nextpage不生效 |
| 第二卡内有道+微信往返 | 最终C2 BoundApps `[微信,有道]`，最近点微信：`homeSlot=1 topChanged=true`→fg=Weixin；点有道→fg=有道 | 两次C2绑定数组和长度不变，三卡顺序/数量未变；旧顶部隐藏且最近可恢复 |
| 旧功能回归 | `tests/carddesk-layout-smoke.ps1`（聚焦直接开二屏旧断言按规则1更新为同页新增/非全屏，数量由37→34） | 34/34 PASS exit0，覆盖任务栏隐藏、单/双/三布局切换、拖拽跨度/重置、详情、壁纸、模式恢复等；无fatal/Exception/Command error |

### C. 限制/已知边界
- 最多 4 屏（12卡×3应用）；满额给出底部提示“所有屏幕的卡片已满（每卡最多 3 个应用）”。这属于上限保护，规则4正常前3次满页顺延都有测试。
- 底部“屏幕一/屏幕二”截图确认显示；事件由 `PageSelectedRequested → GoToPage` 绑定。自动化因后台覆盖窗口无法对 CardDesk 做真实系统坐标点击，页切换逻辑通过 `page:<index>` 命令钩子、next/prev命令与视觉截图检查；改由鼠标点击的路径为同一 `GoToPage`。
- 关闭含多应用的整张卡会暂按关闭该卡当前窗口并隐藏其余；已验证任务清理，不是本次规则主线。
