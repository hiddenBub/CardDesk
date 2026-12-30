using System;
using System.Collections.Generic;
using System.Linq;

namespace CardDesk;

/// <summary>A configurable global hotkey action shown in the settings window.</summary>
public sealed record HotkeyAction(string Id, string Label, string Description, string DefaultGesture);

public static class HotkeyCatalog
{
    public static readonly HotkeyAction[] All =
    {
        new("mode:default", "常规模式", "切换到常规情景（AI 对话 / 浏览器 / 网络）", "Ctrl+Alt+1"),
        new("mode:programming", "编程模式", "切换到编程情景", "Ctrl+Alt+2"),
        new("mode:copywriting", "文案模式", "切换到文案情景", "Ctrl+Alt+3"),
        new("card:prev", "上一张卡片", "选中并聚焦上一张卡片（跨页循环）", "Ctrl+Alt+Left"),
        new("card:next", "下一张卡片", "选中并聚焦下一张卡片（跨页循环）", "Ctrl+Alt+Right"),
        new("page:prev", "上一页", "切换到上一页卡片", "Ctrl+Alt+PageUp"),
        new("page:next", "下一页", "切换到下一页卡片", "Ctrl+Alt+PageDown"),
        new("switchapp", "应用切换", "打开当前卡片的“切换应用”弹窗", "Ctrl+Alt+F"),
        new("reset", "重置网格比例", "把当前布局的卡片宽度恢复为均分", "Ctrl+Alt+R"),
        new("settings", "打开设置", "打开车机桌面设置", "Ctrl+Alt+S"),
        new("exit", "还原桌面并退出", "还原所有被接管窗口和任务栏并退出 CardDesk", "Ctrl+Alt+Q"),
    };

    public static Dictionary<string, string> CreateDefaults()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in All)
        {
            result[action.Id] = action.DefaultGesture;
        }
        return result;
    }

    public static HotkeyAction? Find(string? id)
    {
        var value = (id ?? "").Trim();
        return All.FirstOrDefault(action => string.Equals(action.Id, value, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Fills missing actions with defaults, canonicalizes gestures, keeps an
    /// explicitly empty value as "disabled", clears invalid gestures and keeps
    /// only the first action for duplicate gestures (catalog order wins).
    /// </summary>
    public static Dictionary<string, string> NormalizeMap(IDictionary<string, string>? source)
    {
        var provided = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (source is not null)
        {
            foreach (var pair in source)
            {
                var key = (pair.Key ?? "").Trim();
                if (key.Length == 0) continue;
                provided[key] = (pair.Value ?? "").Trim();
            }
        }
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in All)
        {
            var raw = provided.TryGetValue(action.Id, out var configured) ? configured : action.DefaultGesture;
            if (raw.Length == 0)
            {
                result[action.Id] = "";
                continue;
            }
            if (!HotkeyGesture.TryParse(raw, out var gesture, out _) || gesture is null)
            {
                result[action.Id] = "";
                continue;
            }
            if (used.Contains(gesture.Canonical))
            {
                result[action.Id] = "";
                continue;
            }
            used.Add(gesture.Canonical);
            result[action.Id] = gesture.Canonical;
        }
        return result;
    }
}

/// <summary>
/// Parsed Ctrl/Alt/Shift + key combination. Win is deliberately rejected:
/// CardDesk's Win+Arrow/page shortcuts are handled by the keyboard guard and
/// mixing RegisterHotKey's Win modifier with them would create conflicts.
/// </summary>
public sealed class HotkeyGesture
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    private static readonly Dictionary<string, uint> NameToVk = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<uint, string> VkToName = new();

    static HotkeyGesture()
    {
        for (var ch = 'A'; ch <= 'Z'; ch++)
        {
            Register(ch.ToString(), (uint)ch);
        }
        for (var digit = 0; digit <= 9; digit++)
        {
            Register(digit.ToString(), (uint)('0' + digit));
        }
        for (var fn = 1; fn <= 12; fn++)
        {
            Register("F" + fn, (uint)(0x70 + fn - 1));
        }
        Register("Left", 0x25);
        Register("Up", 0x26);
        Register("Right", 0x27);
        Register("Down", 0x28);
        Register("Home", 0x24);
        Register("End", 0x23);
        Register("PageUp", 0x21);
        Register("PageDown", 0x22);
        Register("Insert", 0x2D);
        Register("Delete", 0x2E);
        Register("Space", 0x20);
        Register("Tab", 0x09);
        Register("Enter", 0x0D);
        Register("Backspace", 0x08);
    }

    private static void Register(string name, uint vk)
    {
        NameToVk[name] = vk;
        VkToName[vk] = name;
    }

    public bool Ctrl { get; private init; }
    public bool Alt { get; private init; }
    public bool Shift { get; private init; }
    public uint VirtualKey { get; private init; }
    public uint Modifiers => (Ctrl ? ModControl : 0) | (Alt ? ModAlt : 0) | (Shift ? ModShift : 0);
    public string Canonical => Format(Ctrl, Alt, Shift, VirtualKey);

    public static bool TryParse(string? text, out HotkeyGesture? gesture, out string error)
    {
        gesture = null;
        error = "";
        var raw = (text ?? "").Trim();
        if (raw.Length == 0)
        {
            error = "快捷键为空";
            return false;
        }
        var tokens = raw.Split('+').Select(token => token.Trim()).Where(token => token.Length > 0).ToList();
        if (tokens.Count < 2)
        {
            error = "快捷键需要至少一个修饰键（Ctrl 或 Alt）和一个主键";
            return false;
        }
        var ctrl = false;
        var alt = false;
        var shift = false;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var token = tokens[i].ToLowerInvariant();
            if (token is "ctrl" or "control")
            {
                if (ctrl) { error = "修饰键重复：Ctrl"; return false; }
                ctrl = true;
            }
            else if (token == "alt")
            {
                if (alt) { error = "修饰键重复：Alt"; return false; }
                alt = true;
            }
            else if (token == "shift")
            {
                if (shift) { error = "修饰键重复：Shift"; return false; }
                shift = true;
            }
            else if (token is "win" or "windows" or "super" or "cmd")
            {
                error = "不支持 Win 键作为全局快捷键修饰键";
                return false;
            }
            else
            {
                error = "无法识别的修饰键：" + tokens[i];
                return false;
            }
        }
        if (!ctrl && !alt)
        {
            error = "快捷键必须包含 Ctrl 或 Alt（不能只用 Shift）";
            return false;
        }
        if (!NameToVk.TryGetValue(tokens[^1], out var vk))
        {
            error = "不支持的按键：" + tokens[^1];
            return false;
        }
        gesture = new HotkeyGesture { Ctrl = ctrl, Alt = alt, Shift = shift, VirtualKey = vk };
        return true;
    }

    public static bool TryFormat(bool ctrl, bool alt, bool shift, uint virtualKey, out HotkeyGesture? gesture, out string error)
    {
        gesture = null;
        error = "";
        if (!ctrl && !alt)
        {
            error = "快捷键必须包含 Ctrl 或 Alt（不能只用 Shift）";
            return false;
        }
        if (!VkToName.ContainsKey(virtualKey))
        {
            error = "不支持的按键";
            return false;
        }
        gesture = new HotkeyGesture { Ctrl = ctrl, Alt = alt, Shift = shift, VirtualKey = virtualKey };
        return true;
    }

    public static string Format(bool ctrl, bool alt, bool shift, uint virtualKey)
    {
        var parts = new List<string>();
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        var name = VkToName.TryGetValue(virtualKey, out var known) ? known : "Key" + virtualKey.ToString("X2");
        parts.Add(name);
        return string.Join("+", parts);
    }

    public static bool IsSupportedVirtualKey(uint virtualKey) => VkToName.ContainsKey(virtualKey);
}
