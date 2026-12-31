# CardDesk 1.3.3：应用可在卡片之间移动

日期：2026-12-30　版本：**1.3.3**　安装方式：通过 1.3.3 发布包升级安装到默认目录（非管理员）

> 历史记录说明：本文验证的是 **1.3.3**；随后 **1.3.4** 增加拖拽移动并精简重复的卡片顶部按钮、**1.3.5** 修复聚焦展开时 C1/C3 的桌宠顶部偷看位置、**1.4.0** 增加微信语音提示/全界面明暗色与中英文，并重新打包安装；当前版本见 [wechat-voice-and-i18n-1.4.0.md](wechat-voice-and-i18n-1.4.0.md)。

## 需求

用户反馈：“应用会固定在某个卡片中，没法移动”。此前 `CardConfig.BoundApps` 的设计是单归属、每卡最多 3 个应用；在目标卡片的添加/切换选择器里，已属于其他卡片的应用会显示“已用于其他卡片”并禁用，唯一能做的是回到原卡片切换顶部，确实无法把应用移到另一张卡。

## 使用方式

1. 在**目标卡片**右上角点击 **+**（添加应用；悬停提示为“添加应用（可选择其他卡片的应用移入）”）。
2. 在弹出的“添加应用 · 卡片 N”中，原本属于其他卡片的应用现在可点击，并标注“**从卡片 K 移入**”。
3. 点击后该应用从原卡片移除、加入目标卡片，并成为目标卡片的当前/顶部应用；窗口（如果正在运行）跟随移动到目标卡片。
4. 若目标卡片已有 3 个应用，其他卡片的应用仍会被禁用，选择器顶部提示“本卡已有 3 个应用：其他卡片应用暂不可移入”；在“卡片应用”列表的副标题里也提示到目标卡片右上角使用 + 来移动应用。
5. 桌宠（`desktop-pet` / 鲸鱼娘）固定在中央卡（C2），不能移入其他卡片；选择器里显示“固定在原卡片，不能移入”。

> 当前不支持拖拽手势；跨屏幕（多页）移动通过翻到目标页、在目标卡片点 + 选择应用即可。目标卡片在第二页时标题/提示会显示真实卡片编号（如“卡片 5”），同时修正了此前标题最多显示“卡片 3”的问题。

## 实现

- 新增 `card-desktop/CardAppMovePolicy.cs`（纯策略，可规则测试）：
  - 以一次原子操作完成：校验源/目标卡片、源卡片是否存在该绑定、目标容量（默认 3）、桌宠固定规则；目标卡已满时不做任何修改。
  - 从源卡片移除该绑定；若源卡片当前顶部就是被移走的应用，则回退为源卡片 `BoundApps` 的最后一个；若源卡片已空则 `AppKey=""`。
  - 将应用追加到目标卡片的 `BoundApps` 并设为 `AppKey`（顶部）。目标已绑定同一应用时只去重源卡片并激活目标，不造成溢出。
  - 返回 `CardAppMoveOutcome`（是否成功、源卡片、应用键、源/目标顶部应用、失败原因）。
- `DeskController`：
  - `PlaceNewApp` 新增可选参数 `allowMoveOwned`（默认 false）。只有从“针对某张目标卡片的添加/切换选择器”进入时才允许把其他卡片的绑定移入；从应用目录、最近应用、右键新建实例等入口仍然只调度到应用的原归属卡，不会意外改变归属。
  - 精确键或同一应用身份（别名，如 `edge` 与 `msedge`）都能定位原归属卡并移动；新增 `MoveBoundApp` 统一事务：调用策略、必要时退出详情、移除空页、切到自定义模式、选中目标卡并切页、保存设置、写 `MoveApp:` 日志，随后以 `ApplyConfig`（只对本卡发起启动等待）移动窗口并激活。
  - 移动后若目标应用尚未运行，按目标卡片正常启动逻辑打开；如果已在运行/后台停放，则窗口跟随到目标卡片。
  - 选择器还允许把本卡已绑定应用选为顶部（沿用原行为）；目标卡已满时仅禁止移入其他卡片应用。
- `AppPickerWindow`：
  - 新增 `usedOwnersByIdentity`、`allowMoveUsed`、`pinnedIdentities` 参数；行新增 `MoveAllowed / Pinned / OwnerLabel`。原本禁用的“已用于其他卡片”行在可移动时变为可点击，并显示“从卡片 K 移入”；居中的 `+` 选择器副标题说明移动语义。
  - 行点击与 `AcceptTargetForVerification` 使用同一可点击条件（`!UsedByOther || MoveAllowed`），避免验证路径与实际点击不一致。
- `DeskView`：卡片 `+` 按钮的悬停提示更新为“添加应用（可选择其他卡片的应用移入）”。
- 新增规则测试 `MOVE-01..07`：非顶部应用移动保留源顶部；移动顶部回退；目标满拒绝且不修改；同卡/不存在/无效目标拒绝；桌宠固定；移空源卡并可移回；重复绑定修复不溢出。

## 验证（1.3.3）

### 规则测试与构建

- Release 构建：0 警告、0 错误。
- 规则测试：**106/106 PASS**（原 99 项 + `MOVE-01..07`）。
- ZIP 沙盒安装/卸载：`PKG-01..10 ALL PASS`。

### 端到端验证（测试构建 pid 11868，同一份代码；用户配置先备份）

- 初始 C1=`dsh`（绑定 dsh、任务管理器），C2=`weixin`（绑定 msedge、weixin、desktop-pet），C3=explorer，C4=Doubao，C5/C6 空。
- **目标卡已满**：C2 有 3 个应用时，打开其“添加应用”选择器并尝试选择属于 C1 的 `dsh`：选择器不接受，设置不变（C2 仍为 msedge/weixin/desktop-pet，C1 仍为 dsh/任务管理器），没有 `MoveApp:` 日志。
- **桌宠固定**：在 C5 的添加选择器尝试选择 `desktop-pet`：不接受，C5 仍空，C2 绑定不变，没有移动。
- **C2 → C5 移动 Edge**：在 C5 的添加选择器中筛选 `edge`，截图确认行内容为“浏览器 / 从卡片 2 移入”；通过选择器验证钩子提交后日志：
  - `PickerResult: kind=add sourceSlot=4 highlighted=4 picked=edge`
  - `MoveApp: key=msedge from=1 to=4 origin=add-picker sourceTop={…weixin…} destinationTop=msedge`
  - `ApplyConfig: handles=0x8A0572,0x2B0ACA,0x6E0D8A,0x6E0780,0x2C0EF8,missing`（Edge 窗口 0x2C0EF8 出现在 C5）
  - `ApplyConfig: completed 应用已移动 elapsedMs=40 launched=[] waited=[]`；`ApplyConfig: activated slot=4 app=msedge hwnd=0x2C0EF8`
  - 设置：C2 bound=[weixin, desktop-pet]，top 仍为 weixin；C5 top=msedge、bound=[msedge]；C1/C3/C4 不变。
  - 截图确认 page 2 显示 Doubao 和 Edge，窗口已跟到目标卡片。
- **C5 → C2 移回**：在 C2 的添加选择器中筛选 `edge`，截图确认“浏览器 / 从卡片 5 移入”；提交后：
  - `MoveApp: key=msedge from=4 to=1 origin=add-picker sourceTop= destinationTop=msedge`
  - `ApplyConfig: completed 应用已移动 elapsedMs=38`；`activated slot=1 app=msedge hwnd=0x2C0EF8`
  - 设置：C2 bound=[weixin, desktop-pet, msedge]、top=msedge；C5 恢复为空。
- 测试期间一次真实鼠标点击尝试因用户已把 CardDesk 切到豆包详情卡、选择器未打开而落在豆包窗口的空白区域，未输入或发送任何消息；之后未再使用系统鼠标测试。选择器行的点击处理与验证钩子使用同一 `MoveAllowed` 条件，UI 截图确认了移动标注。

### 最终安装与发布链

- 测试结束后退出 CardDesk，恢复 19:03 备份的用户设置；升级安装 1.3.3 后核对设置与备份一致：C1=dsh（绑定 dsh、任务管理器），C2=weixin（绑定 msedge、weixin、desktop-pet，顶部 weixin），C3=explorer，C4=Doubao，C5/C6 为空，CurrentPage=0、CurrentMode=custom、11 项默认热键、RunAsAdministrator=false、排除/静音为空。
- 发布包：`artifacts/CardDesk-1.3.3-win-x64.zip`，**14,612,553 字节**，SHA-256 `E70C88D6BF4171BCCA9146D309DC6B140ED559855974D6D5C4C3D2B7EBFE4773`。
- 升级安装 1.3.3 成功：pid **25480**，普通权限，启动日志 `Main: CardDesk v1.3.3`，11 项热键注册成功。
- 负载 / 安装版 / `dist` 的 `CardDesk.dll` 哈希一致：`82860AE2042E686C2C12084D65D707CA7B8C777BE7FF3B59477D9CF358636C5C`。
- 健康检查：`carddesk-health-check.ps1` **HC-01..12 ALL PASS**（含规则测试）。

## 说明与限制

- 这是“显式移动”：需要在目标卡片点 + 再选择来源卡片的应用；不是拖拽，也不会因为从应用目录/最近应用重新打开就改变归属。
- 每张卡片仍最多 3 个应用；要移入已满的卡片，需要先把该卡片的应用移走或移除。桌宠固定在中央卡。
- 移动会改变自定义情景中该应用所在卡片的位置；当前情景会被切到“自定义”（与手工调整卡片归属的其他操作一致），不会自动改写已保存的自定义情景预设。
- 真正移动窗口的耗时取自 `ApplyConfig` 日志（本次为 40ms / 38ms）；如果被移动应用尚未运行，会按目标卡正常启动，启动耗时另计。
