using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CardDesk;

/// <summary>
/// Small offline UI vocabulary. The Chinese source text is the lookup key, so
/// any missed label falls back to Chinese instead of showing a missing-key
/// placeholder. The language is selected at process start (settings changes
/// take effect after restarting CardDesk), which keeps all windows and the
/// custom-drawn shell consistent.
/// </summary>
public static class Loc
{
    public static string Language { get; private set; } = "zh-CN";
    public static bool IsEnglish => string.Equals(Language, "en-US", StringComparison.OrdinalIgnoreCase);
    private static Dictionary<string, string> BuildReverseMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in English)
        {
            if (!string.IsNullOrEmpty(pair.Value) && !map.ContainsKey(pair.Value)) map[pair.Value] = pair.Key;
        }
        return map;
    }
    /// <summary>窗口登记的热语言回调；保存设置时由控制器统一触发。</summary>
    private static readonly List<Action> ReloadActions = new();

    public static void RegisterReload(Action action)
    {
        if (action is not null) ReloadActions.Add(action);
    }

    public static void UnregisterReload(Action action)
    {
        ReloadActions.Remove(action);
    }

    public static void TriggerReload()
    {
        foreach (var action in ReloadActions.ToArray())
        {
            try { action(); } catch { }
        }
    }

    public static string NormalizeLanguage(string? language)
    {
        return string.Equals((language ?? "").Trim(), "en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
    }

    public static void SetLanguage(string? language)
    {
        Language = NormalizeLanguage(language);
    }

    /// <summary>热切换语言：把当前窗口里已经替换成英文的静态文本恢复为中文来源。</summary>
    public static string RestoreSource(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        return !IsEnglish && ChineseByEnglish.TryGetValue(text, out var source) ? source : text;
    }

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        // WeChat / notification / toast / message center.
        ["微信"] = "WeChat",
        ["微信语音提示"] = "WeChat voice call",
        ["语音提示"] = "Voice call",
        ["微信有新消息"] = "New WeChat message",
        ["您有一条新消息"] = "You have a new message",
        ["消息提示"] = "Message alert",
        ["应用消息"] = "App message",
        ["应用"] = "App",
        ["消息"] = "Messages",
        ["消息中心"] = "Message Center",
        ["清空消息"] = "Clear messages",
        ["关闭"] = "Close",
        ["取消"] = "Cancel",
        ["暂无消息"] = "No messages",
        ["共 {0} 条消息"] = "{0} messages",
        ["（其中 {0} 条为静音到达）"] = " ({0} arrived muted)",
        ["还没有应用消息。点击任意消息可清空该应用提示并打开对应应用。"] = "No app messages yet. Click a message to clear that app's alert and open the app.",
        ["  · 静音到达"] = "  · Arrived muted",
        ["取消静音"] = "Unmute",
        ["静音"] = "Mute",
        ["静音后该来源只记录到消息中心，不再弹出提示或增加未读数"] = "Muted sources are still recorded in Message Center but no longer pop up or increase the unread count.",
        ["从工作台删除"] = "Remove from workspace",
        ["关闭并移除“{0}”？"] = "Close and remove \"{0}\"?",
        ["将关闭该应用的 {0} 个运行实例。全部退出后会同时从工作台移除，并移除卡片中的该应用绑定；空出的卡片会自动收起。"] = "This closes {0} running instance(s) of the app. After all exit, it is removed from the workspace and its card binding is removed; an emptied card collapses automatically.",
        ["将关闭该应用的 1 个运行实例。全部退出后会同时从工作台移除，并移除卡片中的该应用绑定；空出的卡片会自动收起。"] = "This closes 1 running instance of the app. After it exits, it is removed from the workspace and its card binding is removed; an emptied card collapses automatically.",
        ["若应用弹出保存确认或保持窗口可见地拒绝退出，它会保留在工作台和卡片中；若应用只是隐藏/最小化到托盘，CardDesk 会在宽限后结束该应用进程。"] = "If the app asks to save or keeps its window visible, it stays in the workspace and card. If it only hides/minimizes to the tray, CardDesk ends its process after a grace period.",
        ["关闭并移除"] = "Close and remove",

        // App catalog / picker / cards.
        ["应用目录"] = "App catalog",
        ["本机应用 · 共 {0} 个 · 来自 Windows 开始菜单"] = "{0} apps on this PC · from the Windows Start menu",
        ["选择要放入这张卡片的软件"] = "Choose an app for this card",
        ["搜索应用名称"] = "Search apps",
        ["空"] = "Empty",
        ["设为空闲卡片（不启动应用）"] = "Make this card empty (do not launch an app)",
        ["固定在原卡片，不能移入"] = "Pinned to its current card; cannot move here",
        ["从{0}移入"] = "Move from {0}",
        ["已用于其他卡片"] = "Used by another card",
        [" · 当前应用"] = " · Current app",
        ["卡片 {0}"] = "Card {0}",
        ["标有“从卡片 N 移入”的应用会从原卡片移动到本卡并切换为当前应用"] = "Apps marked \"Move from card N\" move from their card to this one and become its current app",
        ["本卡已有 3 个应用：其他卡片应用暂不可移入，新应用会按容量规则放置"] = "This card already has 3 apps: apps from other cards cannot move here; new apps follow the capacity rules",
        ["本卡已有 3 个应用：其他卡片应用暂不可移入"] = "This card already has 3 apps: apps from other cards cannot move here",
        ["添加应用 · 卡片 {0}"] = "Add app · Card {0}",
        ["切换应用 · 卡片 {0}"] = "Switch app · Card {0}",
        ["卡片应用 · 卡片 {0}"] = "Card apps · Card {0}",
        ["当前卡片绑定 {0} 个应用，点击切换；移动应用请点目标卡片右上角 +"] = "This card has {0} bound apps; click to switch. To move an app, click + on the destination card.",
        ["这张卡片没有绑定应用"] = "This card has no bound apps",
        ["空闲卡片"] = "Empty card",
        ["等待应用"] = "Waiting for app",
        ["等待窗口"] = "Waiting for window",
        ["正在启动"] = "Starting",
        ["正在启动…"] = "Starting…",
        ["点击重试或切换应用"] = "Click to retry or switch app",
        ["可切换应用"] = "Choose an app",
        ["点击选择应用"] = "Click to choose an app",
        ["点击卡片恢复窗口"] = "Click the card to restore the window",
        ["已最小化"] = "Minimized",
        ["应用已切换"] = "App switched",
        ["应用已打开"] = "App opened",
        ["应用已启动"] = "App started",
        ["应用已移动"] = "App moved",
        ["应用原本"] = "App",
        ["卡片已满"] = "Card is full",

        // Main shell / top bar / dock.
        ["情景模式"] = "Modes",
        ["工作台"] = "Workspace",
        ["壁纸"] = "Wallpaper",
        ["设置壁纸"] = "Set wallpaper",
        ["返回桌面"] = "Back to desktop",
        ["返回桌面（三分屏）"] = "Back to desktop (three cards)",
        ["返回主页（三分屏）"] = "Back to home (three cards)",
        ["返回三屏卡片布局"] = "Back to three-card layout",
        ["设置"] = "Settings",
        ["重置当前网格"] = "Reset current grid",
        ["切换分屏布局"] = "Change split layout",
        ["切换情景模式"] = "Switch mode",
        ["聚焦卡片"] = "Focus card",
        ["点击卡片聚焦"] = "Click card to focus",
        ["切换页面（第 {0}/{1} 屏）"] = "Switch page ({0}/{1})",
        ["切换到屏幕 {0}"] = "Switch to screen {0}",
        ["屏幕一"] = "Screen 1",
        ["屏幕二"] = "Screen 2",
        ["屏幕三"] = "Screen 3",
        ["屏幕四"] = "Screen 4",
        ["三屏"] = "Three",
        ["两屏"] = "Two",
        ["单屏"] = "One",
        ["三屏卡片"] = "Three-card layout",
        ["两分屏"] = "Two-column layout",
        ["三分屏"] = "Three-column layout",
        ["单卡一屏"] = "Single card",
        ["拖动调整卡片宽度（12 列网格）"] = "Drag to resize cards (12-column grid)",
        ["拖动应用：{0}"] = "Drag app: {0}",
        ["移动到卡片 {0}：{1}"] = "Move to card {0}: {1}",
        ["关闭并移除“{0}”"] = "Close and remove \"{0}\"",
        ["关闭"] = "Close",
        ["添加应用（可选择其他卡片的应用移入）"] = "Add app (can move in an app from another card)",
        ["查看卡片应用"] = "View card apps",
        ["按住拖动到其他卡片可移动应用；单击可聚焦卡片"] = "Drag to another card to move this app; click to focus the card",
        ["切换到屏幕 {0}"] = "Switch to screen {0}",
        ["{0} · 点击空白处退出编辑"] = "{0} · Click empty space to leave edit mode",
        ["{0} · 右键新建实例 · 长按 2 秒可删除"] = "{0} · Right-click: new instance · Hold 2 s to remove",
        ["关闭并移除“{0}”（关闭所有实例）"] = "Close and remove \"{0}\" (all instances)",
        ["{0} 条未读 · {1}"] = "{0} unread · {1}",
        ["切换应用"] = "Switch app",
        ["正在启动应用…"] = "Starting app…",
        ["已关闭"] = "Closed",
        ["正在切换或关闭应用，请稍后再试"] = "Switching or closing an app; please try again shortly",
        ["正在关闭“{0}”…"] = "Closing \"{0}\"…",
        ["系统托盘"] = "System tray",
        ["消息中心"] = "Message Center",
        ["固定"] = "Pin",
        ["已固定"] = "Pinned",
        ["固定后显示在顶部右侧，点击即可打开"] = "Pinned items appear at the top right and open on click",
        ["还原桌面并退出"] = "Restore desktop and exit",
        ["未发现系统托盘项"] = "No system tray items found",
        ["系统托盘项"] = "System tray items",
        ["更新"] = "Update",
        ["Windows 更新"] = "Windows Update",
        ["电池"] = "Battery",
        ["网络"] = "Network",
        ["扬声器"] = "Speaker",
        ["音量"] = "Volume",
        ["NVIDIA 设置"] = "NVIDIA settings",
        ["蓝牙"] = "Bluetooth",
        ["Windows 安全"] = "Windows Security",
        ["Windows 安全中心"] = "Windows Security",
        ["车机桌面"] = "CardDesk",
        ["点击卡片恢复窗口"] = "Click the card to restore the window",

        // Status items / model labels.
        ["常规"] = "Default",
        ["编程"] = "Programming",
        ["文案"] = "Copywriting",
        ["自定义"] = "Custom",
        ["电量"] = "Battery",
        ["当前电量与供电状态（Windows 电源信息）"] = "Current battery level and power status (Windows power information)",
        ["CPU 占用"] = "CPU usage",
        ["系统 CPU 占用率"] = "System CPU usage",
        ["内存占用"] = "Memory usage",
        ["内存"] = "Memory",
        ["系统内存占用率"] = "System memory usage",
        ["Agent 状态"] = "Agent status",
        ["DeepSeek Harness 当前会话的 Agent 状态"] = "Agent status of the current DeepSeek Harness session",
        ["Token 用量"] = "Token usage",
        ["当前会话累计消耗的 Token"] = "Tokens consumed by the current session",
        ["时钟"] = "Clock",
        ["时间"] = "Time",
        ["当前系统时间"] = "Current system time",
        ["网络"] = "Network",
        ["网络是否在线"] = "Whether the network is online",
        ["内置回退"] = "Built-in fallback",
        ["自定义素材"] = "Custom assets",
        ["本机 whale-girl"] = "Local whale-girl",
        ["内置素材"] = "Bundled assets",
        [" + 自定义偷看图"] = " + custom peek images",
        ["本机状态 · 0 token"] = "Local status · 0 token",
        ["鲸鱼娘"] = "Whale Girl",
        ["AI 对话"] = "AI Chat",
        ["豆包"] = "Doubao",
        ["浏览器"] = "Browser",
        ["终端"] = "Terminal",
        ["草稿"] = "Draft",
        ["文件"] = "Files",
        ["文件资源管理器"] = "File Explorer",
        ["任务管理器"] = "Task Manager",
        ["编辑器"] = "Editor",
        ["计算器"] = "Calculator",
        ["资料"] = "Documents",
        ["资料浏览器"] = "Documents",
        ["记事本草稿"] = "Notepad draft",
        ["VS Code 工作区"] = "VS Code workspace",
        ["PowerShell 终端"] = "PowerShell terminal",
        ["AI 对话、浏览器、网络"] = "AI Chat, Browser, Network",
        ["AI 对话、VS Code 工作区、PowerShell 终端"] = "AI Chat, VS Code workspace, PowerShell terminal",
        ["AI 对话、资料浏览器、记事本草稿"] = "AI Chat, Documents, Notepad draft",
        ["未连接"] = "Disconnected",
        ["工作中"] = "Working",
        ["待命"] = "Idle",
        ["等待授权"] = "Waiting for approval",
        ["本地陪伴中"] = "Local companion",
        ["DeepSeek 本地桌面宠物"] = "DeepSeek local desktop pet",
        ["DeepSeek Harness · 本地桌宠"] = "DeepSeek Harness · local desktop pet",
        ["常驻本地 · 0 token · 点击陪伴"] = "Local · 0 tokens · click to interact",
        ["正常陪伴"] = "Companion",
        ["边缘偷看"] = "Peeking",
        ["顶部偷看"] = "Top peek",
        ["底部偷看"] = "Bottom peek",
        ["左偷看"] = "Left peek",
        ["右偷看"] = "Right peek",
        ["左"] = "Left",
        ["右"] = "Right",
        ["左侧"] = "Left",
        ["右侧"] = "Right",
        ["全局快捷键"] = "Global hotkeys",
        ["常规模式"] = "Default mode",
        ["切换到常规情景（AI 对话 / 浏览器 / 网络）"] = "Switch to the default mode (AI Chat / Browser / Network)",
        ["编程模式"] = "Programming mode",
        ["切换到编程情景"] = "Switch to the programming mode",
        ["文案模式"] = "Copywriting mode",
        ["切换到文案情景"] = "Switch to the copywriting mode",
        ["上一张卡片"] = "Previous card",
        ["选中并聚焦上一张卡片（跨页循环）"] = "Select and focus the previous card (wraps across pages)",
        ["下一张卡片"] = "Next card",
        ["选中并聚焦下一张卡片（跨页循环）"] = "Select and focus the next card (wraps across pages)",
        ["上一页"] = "Previous page",
        ["切换到上一页卡片"] = "Switch to the previous page",
        ["下一页"] = "Next page",
        ["切换到下一页卡片"] = "Switch to the next page",
        ["应用切换"] = "App switcher",
        ["打开当前卡片的“切换应用”弹窗"] = "Open the app picker for the current card",
        ["重置网格比例"] = "Reset grid ratios",
        ["把当前布局的卡片宽度恢复为均分"] = "Reset the current card widths to equal",
        ["打开设置"] = "Open settings",
        ["打开车机桌面设置"] = "Open CardDesk settings",
        ["还原桌面并退出"] = "Restore desktop and exit",
        ["还原所有被接管窗口和任务栏并退出 CardDesk"] = "Restore all managed windows and the taskbar, then exit CardDesk",
        ["快捷键为空"] = "Hotkey is empty",
        ["快捷键需要至少一个修饰键（Ctrl 或 Alt）和一个主键"] = "A hotkey needs Ctrl or Alt plus a main key",
        ["修饰键重复：Ctrl"] = "Duplicate modifier: Ctrl",
        ["修饰键重复：Alt"] = "Duplicate modifier: Alt",
        ["修饰键重复：Shift"] = "Duplicate modifier: Shift",
        ["不支持 Win 键作为全局快捷键修饰键"] = "The Win key is not supported as a global hotkey modifier",
        ["无法识别的修饰键："] = "Unknown modifier: ",
        ["快捷键必须包含 Ctrl 或 Alt（不能只用 Shift）"] = "A hotkey must include Ctrl or Alt (Shift alone is not enough)",
        ["不支持的按键："] = "Unsupported key: ",
        ["不支持的按键"] = "Unsupported key",

        // Settings window.
        ["车机桌面设置"] = "CardDesk Settings",
        ["外观与语言"] = "Appearance & language",
        ["主题"] = "Theme",
        ["语言"] = "Language",
        ["深色"] = "Dark",
        ["浅色"] = "Light",
        ["简体中文"] = "Simplified Chinese",
        ["English"] = "English",
        ["重启 CardDesk 后生效"] = "Takes effect after restarting CardDesk",
        ["保存并应用后立即生效，无需重启"] = "Applies immediately when Save and apply is clicked",
        ["外观/语言设置已保存，重启 CardDesk 后生效"] = "Appearance/language saved. Restart CardDesk to apply.",
        ["系统控制"] = "System controls",
        ["声音和网络由车机桌面直接接管；Wi-Fi 仅列出本机已保存的配置。"] = "Sound and network are controlled directly by CardDesk; Wi-Fi only lists saved profiles on this PC.",
        ["音量"] = "Volume",
        ["静音"] = "Mute",
        ["连接"] = "Connect",
        ["刷新"] = "Refresh",
        ["顶部状态监控"] = "Top status items",
        ["顶部状态监控可自行选择显示内容，并决定放在左侧还是右侧。"] = "Choose which status items are shown at the top and whether they sit on the left or right.",
        ["12 列网格与卡片"] = "12-column grid and cards",
        ["卡片宽度按网页 12 列网格计算，拖动分隔条时只会吸附到整数列，不会任意拉伸。默认三张卡片为 4 / 4 / 4 列。卡片标题栏提供切换应用、添加卡片、关闭；顶部只保留卡片选择和页面切换。"] = "Card widths use a 12-column web-style grid; dragging a splitter snaps to whole columns. The default three cards are 4 / 4 / 4 columns. The card header provides app switching, adding apps and closing; the top bar keeps only card selection and page switching.",
        ["分屏布局"] = "Split layout",
        ["三屏"] = "Three",
        ["两屏"] = "Two",
        ["单屏"] = "One",
        ["三屏 / 两屏 / 单屏改变当前屏显示的卡片数量；顶部不再显示布局按钮。单屏仍保留卡片外框，点击卡片进入详情后才全屏。"] = "Three / Two / One changes how many cards are shown on the current screen; layout buttons are no longer in the top bar. One still keeps the card frame; click a card to enter detail and go full screen.",
        ["自定义情景模式"] = "Custom modes",
        ["把当前桌面前三张卡片的应用保存为情景（最多 2 个，名称最多 6 个字）。保存设置后出现在底部情景栏，也参与长期循环轮换；切换情景会把每张卡片设为单个应用。"] = "Save the apps on the first three cards as a mode (up to 2 modes, names up to 6 characters). It appears in the bottom mode rail after saving and joins the auto-cycle; switching a mode sets each card to a single app.",
        ["情景名称，例如：直播、剪辑、晚间"] = "Mode name, e.g. Live, Edit, Evening",
        ["添加当前桌面"] = "Add current desktop",
        ["长期循环模式"] = "Auto-cycle",
        ["启用自动循环（按情景栏顺序轮换）"] = "Enable auto-cycle (rotate in rail order)",
        ["间隔（分钟）："] = "Interval (minutes):",
        ["开启后按间隔在常规、编程、文案及自定义情景之间轮换；在桌面/聚焦/详情状态都会先返回桌面再切换，间隔范围 1–240 分钟。"] = "Rotate through Default, Programming, Copywriting and custom modes by interval; returns to the desktop before switching from focus/detail. Interval range: 1–240 minutes.",
        ["全局快捷键"] = "Global hotkeys",
        ["点击右侧输入框后按下新的组合键（必须包含 Ctrl 或 Alt）；Esc、Delete 或 Backspace 可禁用该项。保存设置后立即生效，无需重启。被系统或其他程序占用的组合会注册失败并写入日志。"] = "Click an input box and press a new combination (must include Ctrl or Alt); Esc, Delete or Backspace disables it. Changes take effect immediately after saving, without restarting. Combinations reserved by Windows or another app fail to register and are logged.",
        ["点击后按下新的组合键；Esc/Delete 禁用；需包含 Ctrl 或 Alt"] = "Click and press a new combination; Esc/Delete disables; must include Ctrl or Alt",
        ["恢复默认快捷键"] = "Restore default hotkeys",
        ["补充：在 CardDesk 或被托管窗口处于前台时，Win+←/→ 仍为固定的上一页/下一页，Win+1…9 为跳到指定页，F11 在托管窗口内被屏蔽。"] = "Note: while CardDesk or a managed window is in front, Win+←/→ still switches pages, Win+1…9 still jumps to a page, and F11 is blocked inside managed windows.",
        ["启动方式"] = "Startup",
        ["以管理员身份启动"] = "Run as administrator",
        ["立即以管理员身份重启"] = "Restart as administrator now",
        ["当前已以管理员身份运行"] = "Already running as administrator",
        ["保存后下次启动生效：开启会弹 UAC 请求管理员权限，可直接接管管理员任务管理器；关闭则普通启动。开机自启同样遵循。需要立即生效可点“立即以管理员身份重启”。"] = "Applies on next start: enabling asks for administrator rights via UAC and allows managing elevated task-manager windows; disabling starts normally. Auto-start follows the same setting. Click \"Restart as administrator now\" to apply immediately.",
        ["排除托管的进程"] = "Processes to exclude",
        ["进程名，逗号或空格分隔；末尾 * 表示前缀匹配。例：notepad, task*"] = "Process names separated by commas or spaces; a trailing * matches a prefix. Example: notepad, task*",
        ["这些进程的窗口不会被 CardDesk 自动接管、停放或隐藏（例：notepad, msedge*）。显式绑定也需先从该列表移除；保存后立即生效。"] = "Windows of these processes are not automatically managed, parked or hidden (e.g. notepad, msedge*). Explicit bindings require removing them from this list first; takes effect immediately after saving.",
        ["消息与免打扰"] = "Messages & do-not-disturb",
        ["消息来源名，逗号或空格分隔；末尾 * 表示前缀匹配。例：微信, qq"] = "Source names separated by commas or spaces; a trailing * matches a prefix. Example: WeChat, qq",
        ["静音来源的消息仍会记录到消息中心，但不再弹出提示、不播放提醒、不增加未读数。也可在消息中心对单条消息点“静音”。保存后立即生效。"] = "Messages from muted sources are still recorded in Message Center, but no longer pop up, play alerts or increase unread counts. You can also click \"Mute\" on a source in Message Center. Takes effect immediately after saving.",
        ["桌面宠物"] = "Desktop pet",
        ["桌宠素材目录"] = "Pet sprite directory",
        ["包含 idle.png 及其他状态图（如 walk.png、think.png、sleep.png）的文件夹。留空时优先使用本机 whale-girl 素材，其次内置素材；目录无效会自动回退并在日志记录警告。"] = "Folder containing idle.png and other state sheets (walk.png, think.png, sleep.png). When empty, local whale-girl assets are preferred, then bundled assets; an invalid folder falls back with a warning in the log.",
        ["偷看图片目录"] = "Peek image directory",
        ["包含 left.png / right.png / top.png / bottom.png 的文件夹。留空时使用内置透明图与 Downloads\\desktoppet；目录无效会自动回退。"] = "Folder containing left.png / right.png / top.png / bottom.png. When empty, bundled transparent images and Downloads\\desktoppet are used; an invalid folder falls back automatically.",
        ["桌面壁纸"] = "Desktop wallpaper",
        ["选择壁纸图片…"] = "Choose wallpaper image…",
        ["清除壁纸"] = "Clear wallpaper",
        ["在线壁纸（免费，无需 API Key）"] = "Online wallpapers (free, no API key)",
        ["Picsum 随机"] = "Picsum random",
        ["Unsplash 精选"] = "Unsplash picks",
        ["免费壁纸源：Lorem Picsum / Unsplash 精选；下载后点击“保存并应用”"] = "Free wallpaper sources: Lorem Picsum / Unsplash picks; after download click \"Save and apply\"",
        ["设置保存在本机："] = "Settings are stored on this PC: ",
        [" · 配置自动备份已启用"] = " · Automatic config backup enabled",
        ["恢复默认"] = "Restore defaults",
        ["生成自检报告"] = "Generate self-check report",
        ["保存并应用"] = "Save and apply",
        ["显示"] = "Show",
        ["请按下组合键…"] = "Press a key combination…",
        ["未设置（点击后按键）"] = "Unset (click and press keys)",
        ["正在录制「{0}」：按下 Ctrl/Alt 组合键；Esc/Delete 禁用；不支持 Win 键。"] = "Recording \"{0}\": press a Ctrl/Alt combination; Esc/Delete disables; Win is not supported.",
        ["已禁用「{0}」，保存设置后生效"] = "\"{0}\" disabled; applies after saving",
        ["{0} 已被「{1}」使用，未修改本次录制"] = "{0} is already used by \"{1}\"; recording was not changed",
        [" 已被「{0}」使用，未修改本次录制"] = " is already used by \"{0}\"; recording was not changed",
        ["已将「{0}」设置为 {1}（保存设置后生效）"] = "Set \"{0}\" to {1} (applies after saving)",
        ["已恢复默认快捷键，保存设置后生效"] = "Default hotkeys restored; applies after saving",
        ["暂无自定义情景。当前桌面三张卡片都绑定不同应用后即可添加。"] = "No custom modes yet. Bind different apps to the first three cards to add one.",
        ["删除"] = "Delete",
        ["请先输入情景名称"] = "Enter a mode name first",
        ["最多保存 {0} 个自定义情景，请先删除不用的情景"] = "At most {0} custom modes; delete one first",
        ["已有同名情景："] = "A mode with this name already exists: ",
        ["当前桌面的三张卡片需要都已绑定不同应用"] = "The first three cards must each have different apps bound",
        ["已添加「{0}」：保存设置后出现在底部情景栏"] = "Added \"{0}\"; it appears in the bottom mode rail after saving",
        ["已删除情景：保存设置后生效"] = "Mode deleted; applies after saving",
        ["选择壁纸"] = "Choose wallpaper",
        ["图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif|所有文件|*.*"] = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif|All files|*.*",
        ["选择…"] = "Choose…",
        ["清除"] = "Clear",
        ["选择桌宠素材目录"] = "Choose pet sprite directory",
        ["选择偷看图片目录"] = "Choose peek image directory",
        ["未设置壁纸（使用默认深色渐变背景）"] = "No wallpaper set (uses the default gradient background)",
        ["正在从 Lorem Picsum 下载…"] = "Downloading from Lorem Picsum…",
        ["正在从 Unsplash 下载…"] = "Downloading from Unsplash…",
        ["正在从 Wallhaven 下载…"] = "Downloading from Wallhaven…",
        ["在线壁纸已下载并选用，点击“保存并应用”后生效。"] = "Online wallpaper downloaded and selected; click \"Save and apply\" to use it.",
        ["下载失败："] = "Download failed: ",
        ["未选择已保存的 Wi-Fi"] = "No saved Wi-Fi selected",
        ["Wi-Fi："] = "Wi-Fi: ",
        [" · 信号 {0}"] = " · Signal {0}",
        ["未选择 Wi-Fi 配置"] = "No Wi-Fi profile selected",
        ["正在连接："] = "Connecting: ",
        ["左侧"] = "Left side",
        ["右侧"] = "Right side",
        ["只读"] = "Read only",
        ["常规"] = "Default",

        // Controller / status messages.
        ["正在载入卡片…"] = "Loading cards…",
        ["车机桌面已就绪"] = "CardDesk is ready",
        ["显示设置已变化，已重新布局卡片"] = "Display settings changed; cards were re-laid out",
        ["卡片聚焦 · 点击标题返回三屏卡片"] = "Card focus · click the title to return to the three-card desktop",
        ["应用尚未启动，无法进入详情"] = "The app is not running yet, so detail view is unavailable",
        ["应用详情 · 返回桌面恢复三分屏"] = "App detail · return to desktop to restore three cards",
        ["已返回三分屏桌面"] = "Returned to the three-card desktop",
        ["已切换分屏布局"] = "Split layout changed",
        ["三分屏布局"] = "Three-column layout",
        ["两分屏布局"] = "Two-column layout",
        ["单卡一屏布局"] = "Single-card layout",
        ["正在切换应用，请稍后再试"] = "Switching apps; please try again shortly",
        ["所有屏幕的卡片已满（每卡最多 3 个应用）"] = "All cards on every screen are full (at most 3 apps per card)",
        ["该卡片暂时无法添加应用"] = "This card cannot accept another app right now",
        ["正在打开应用…"] = "Opening app…",
        ["正在移动应用…"] = "Moving app…",
        ["正在切换应用…"] = "Switching app…",
        ["正在关闭应用，请稍候再试"] = "Closing an app; please try again shortly",
        ["正在切换或关闭应用，请稍候再试"] = "Switching or closing an app; please try again shortly",
        ["无法移动应用："] = "Cannot move app: ",
        ["正在关闭应用，请稍后"] = "Closing the app; please wait",
        ["正在关闭应用，请稍候"] = "Closing the app; please wait",
        ["已清除壁纸"] = "Wallpaper cleared",
        ["壁纸已更新"] = "Wallpaper updated",
        ["正在下载壁纸…"] = "Downloading wallpaper…",
        ["壁纸下载失败："] = "Wallpaper download failed: ",
        ["已取消静音："] = "Unmuted: ",
        ["已静音："] = "Muted: ",
        ["（仍会记录到消息中心）"] = " (still recorded in Message Center)",
        ["该应用"] = "this app",
        ["的消息提示"] = " message alerts",
        ["正在切换应用实例…"] = "Switching app instance…",
        ["已切换应用实例"] = "App instance switched",
        ["正在打开新实例…"] = "Opening a new instance…",
        ["已创建新实例"] = "New instance created",
        ["设置已保存"] = "Settings saved",
        ["外观/语言设置已立即应用"] = "Appearance and language applied immediately",
        ["设置已保存：下次启动将普通启动"] = "Settings saved: normal startup next time",
        ["设置已保存：下次启动将以管理员身份运行（会弹出 UAC）"] = "Settings saved: will run as administrator next time (UAC prompt)",
        ["打开设置失败"] = "Failed to open settings",
        ["已备份当前配置："] = "Current configuration backed up: ",
        ["性能统计已写入日志"] = "Performance stats written to the log",
        ["已清空排除托管进程"] = "Excluded processes cleared",
        ["已排除托管进程："] = "Excluded processes: ",
        ["已清空消息静音来源"] = "Muted message sources cleared",
        ["消息静音来源："] = "Muted message sources: ",
        ["桌宠素材目录已恢复自动"] = "Pet sprite directory restored to auto",
        ["已切换桌宠素材目录："] = "Pet sprite directory changed: ",
        ["桌宠偷看图目录已恢复自动"] = "Pet peek image directory restored to auto",
        ["已切换桌宠偷看图目录："] = "Pet peek image directory changed: ",
        ["循环模式已关闭"] = "Auto-cycle disabled",
        ["在线"] = "Online",
        ["离线"] = "Offline",
        ["正在下载…"] = "Downloading…",
        ["已完成"] = "Done",

        // Tray / misc.
        ["系统托盘项"] = "System tray items",
        ["提示："] = "Hint: ",
        ["错误："] = "Error: ",
        ["此电脑"] = "This PC",
        ["编辑器"] = "Editor",
        ["资源管理器"] = "Explorer",
        ["源卡片不存在"] = "Source card does not exist",
        ["目标卡片不存在"] = "Destination card does not exist",
        ["应用已经在这张卡片中"] = "The app is already on this card",
        ["应用标识为空"] = "App identifier is empty",
        ["应用不在源卡片中"] = "The app is not on the source card",
        ["桌宠固定在中央卡，不能移动"] = "The desktop pet is pinned to the centre card and cannot move",
        ["目标卡片已满（最多 {0} 个应用）"] = "Destination card is full (at most {0} apps)",
        ["{0}（{1}/{2}）"] = "{0} ({1}/{2})",
        ["已清空 {0} 的消息提示"] = "Cleared message alerts for {0}",
        ["{0} 已在工作台中移除"] = "{0} was removed from the workspace",
        ["{0} 的全部实例已关闭，已从工作台移除"] = "All instances of {0} are closed and removed from the workspace",
        ["未能关闭 {0}：仍有 {1} 个实例在运行，工作台与卡片保留"] = "Could not close {0}: {1} instance(s) still running; workspace and card kept",
        ["无法创建“{0}”新实例"] = "Could not create a new instance of \"{0}\"",
        ["正在创建“{0}”新实例…"] = "Creating a new instance of \"{0}\"…",
        ["已创建“{0}”新实例"] = "Created a new instance of \"{0}\"",
        ["“{0}”未创建新窗口（可能不支持多实例）"] = "\"{0}\" opened no new window (may not support multiple instances)",
        ["接管检查：未找到应用 {0}"] = "Adopt check: app not found: {0}",
        ["接管检查：当前正在切换或关闭应用，请稍后重试"] = "Adopt check: switching or closing an app; try again shortly",
        ["接管检查：无法为 {0} 分配卡片"] = "Adopt check: could not allocate a card for {0}",
        ["接管检查：{0} 已接管（slot {1}）"] = "Adopt check: {0} adopted (slot {1})",
        ["接管检查：{0} 未被接管（详见日志）"] = "Adopt check: {0} was not adopted (see log)",
        ["静态审计：{0} 个应用（UWP {1} / EXE {2} / Shell {3}）"] = "Static audit: {0} apps (UWP {1} / EXE {2} / Shell {3})",
        ["卡片宽度：{0} 列（12 列网格）"] = "Card widths: {0} columns (12-column grid)",
        ["已均分卡片：{0} 列"] = "Cards equalized: {0} columns",
        ["{0}，未找到：{1}"] = "{0}; not found: {1}",
        ["更新卡片失败：{0}"] = "Failed to update cards: {0}",
        ["正在关闭 {0}…"] = "Closing {0}…",
        ["未能关闭卡片：{0} 仍在运行（{1}），卡片已保留"] = "Could not close the card: {0} is still running ({1}); the card was kept",
        ["已关闭：{0}"] = "Closed: {0}",
        [" 等 {0} 个应用"] = " and {0} more apps",
        ["未知快捷键动作："] = "Unknown hotkey action: ",
        ["快捷键无效："] = "Invalid hotkey: ",
        ["{0} 已被「{1}」使用"] = "{0} is already used by \"{1}\"",
        ["循环模式已开启 · {0} 分钟"] = "Auto-cycle enabled · {0} min",
        ["循环模式已关闭"] = "Auto-cycle disabled",
        ["音量："] = "Volume: ",
        ["自检报告已生成："] = "Self-check report written: ",
        ["自检失败："] = "Self-check failed: ",
        ["请提供情景名称"] = "Provide a mode name",
        ["最多保存 {0} 个自定义情景"] = "At most {0} custom modes",
        ["已有同名情景："] = "A mode with this name already exists: ",
        ["需要三张已绑定不同应用的卡片才能保存情景"] = "Three cards bound to different apps are required to save a mode",
        ["已添加情景「{0}」"] = "Added mode \"{0}\"",
        ["未找到自定义情景：{0}"] = "Custom mode not found: {0}",
        ["已移除情景「{0}」"] = "Removed mode \"{0}\"",
        ["鲸鱼娘在等你切换卡片"] = "Whale Girl is waiting for a card switch",
        ["顶部最多固定 4 个托盘项，请先取消一个固定"] = "At most 4 tray items can be pinned; unpin one first",
        ["这个系统托盘项暂未配置动作："] = "No action is configured for this tray item: ",
        ["未找到 OneDrive 客户端"] = "OneDrive client not found",
        ["无法打开："] = "Could not open: ",
        ["正在切换或关闭应用，请稍后再试"] = "Switching or closing an app; please try again shortly",
        ["任务管理器正在以管理员权限运行，无法嵌入卡片；请先关闭它，再由 CardDesk 重新打开"] = "Task Manager is running elevated and cannot be embedded; close it first and let CardDesk reopen it",
        ["正在关闭卡片内应用…"] = "Closing the app in this card…",
        ["管理员启动失败，当前继续普通运行"] = "Administrator startup failed; continuing normally",
        ["已取消管理员启动，当前继续普通运行；下次启动会再次请求 UAC"] = "Administrator startup cancelled; continuing normally. Next start will ask for UAC again.",
        ["桌宠卡片固定常驻，不能移除"] = "The desktop pet card is resident and cannot be removed",
        ["未能启动管理员实例，当前继续普通运行"] = "Could not start the administrator instance; continuing normally",
        ["用法：hotkey:<动作>=<组合键>"] = "Usage: hotkey:<action>=<gesture>",
        ["新通知"] = "New notification",
        ["屏幕{0}"] = "Screen {0}",
        ["正在切换到{0}模式…"] = "Switching to {0} mode…",
        ["已切换到{0}模式"] = "Switched to {0} mode",
        ["（管理员权限，无法嵌入）"] = " (administrator privileges; cannot embed)",
        ["已禁用快捷键：{0}"] = "Hotkey disabled: {0}",
        ["已设置快捷键 {0}：{1}"] = "Hotkey {0} set to {1}",
        ["电量："] = "Battery: ",
        ["CPU 占用："] = "CPU usage: ",
        ["内存占用："] = "Memory usage: ",
        ["Token 用量："] = "Token usage: ",
        ["时间："] = "Time: ",
        ["网络："] = "Network: ",
        ["Agent："] = "Agent: ",
        [" · 正常陪伴"] = " · Normal companion",
        [" · 边缘偷看"] = " · Peeking from the edge",
        ["车机桌面 CardDesk"] = "CardDesk",
        ["重置网格"] = "Reset grid",
        ["点击返回主页"] = "Click to return home",
        ["亮度"] = "Brightness",
        ["在线："] = "Online: ",
        ["已发送连接请求："] = "Connection request sent: ",
        ["外接电源"] = "External power",
        ["{0}% · 供电"] = "{0}% · AC power",
        ["{0}% · 电池"] = "{0}% · Battery",
        ["Wallhaven 未返回可用壁纸"] = "Wallhaven returned no usable wallpaper",
        ["Wallhaven 返回了空图片地址"] = "Wallhaven returned an empty image URL",
        ["未知的壁纸源："] = "Unknown wallpaper source: ",
        ["壁纸图片过小或下载失败"] = "Wallpaper image is too small or download failed",
    };

    private static readonly Dictionary<string, string> ChineseByEnglish = BuildReverseMap();

    public static string T(string? text)
    {
        if (string.IsNullOrEmpty(text) || !IsEnglish) return text ?? "";
        return English.TryGetValue(text, out var english) ? english : text;
    }

    public static string F(string template, params object?[] args)
    {
        var pattern = IsEnglish && English.TryGetValue(template, out var english) ? english : template;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, pattern, args);
    }

    /// <summary>
    /// Translates the static text properties of a constructed WPF tree. Dynamic
    /// strings should use T/F at their update site; this covers labels, buttons,
    /// window titles and tooltips created once.
    /// </summary>
    public static void Apply(DependencyObject root)
    {
        if (root is null) return;
        ApplyCore(root, new HashSet<DependencyObject>(), localize: IsEnglish);
    }

    private static void ApplyCore(DependencyObject node, HashSet<DependencyObject> seen, bool localize)
    {
        if (!seen.Add(node)) return;
        try
        {
            string Rewrite(string text) => localize ? T(text) : RestoreSource(text);
            switch (node)
            {
                case Window window:
                    window.Title = Rewrite(window.Title);
                    break;
                case TextBlock textBlock when !string.IsNullOrEmpty(textBlock.Text):
                    textBlock.Text = Rewrite(textBlock.Text);
                    break;
                case ContentControl contentControl when contentControl.Content is string text:
                    contentControl.Content = Rewrite(text);
                    break;
                case HeaderedContentControl headered when headered.Header is string header:
                    headered.Header = Rewrite(header);
                    break;
            }
            if (node is FrameworkElement element && element.ToolTip is string tooltip)
            {
                element.ToolTip = Rewrite(tooltip);
            }
            foreach (var child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject dependency) ApplyCore(dependency, seen, localize);
            }
            if (node is Visual)
            {
                var count = VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                {
                    var child = VisualTreeHelper.GetChild(node, i);
                    if (child is not null) ApplyCore(child, seen, localize);
                }
            }
        }
        catch
        {
            // Some template/DataContext objects do not have a logical parent;
            // a missed static label simply stays in its source language.
        }
    }
}
