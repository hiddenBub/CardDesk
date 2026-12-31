using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;

namespace CardDesk;

public static class NetworkService
{
    public static string GetSummary()
    {
        try
        {
            if (!SystemMetrics.NetworkOnline())
            {
                return Loc.T("离线");
            }
            var text = RunNetsh("wlan show interfaces");
            var ssid = FindValue(text, "SSID");
            if (!string.IsNullOrWhiteSpace(ssid))
            {
                var signal = FindValue(text, "Signal");
                if (string.IsNullOrWhiteSpace(signal))
                {
                    signal = FindValue(text, "信号");
                }
        return Loc.T("Wi-Fi：") + ssid + (string.IsNullOrWhiteSpace(signal) ? "" : Loc.F(" · 信号 {0}", signal));
            }
            var active = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(item => item.OperationalStatus == OperationalStatus.Up
                                        && item.NetworkInterfaceType != NetworkInterfaceType.Loopback);
            return active is null ? Loc.T("在线") : Loc.T("在线：") + active.Name;
        }
        catch
        {
            return SystemMetrics.NetworkOnline() ? Loc.T("在线") : Loc.T("离线");
        }
    }

    public static List<string> GetSavedProfiles()
    {
        var result = new List<string>();
        var text = RunNetsh("wlan show profiles");
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }
            var colon = trimmed.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }
            var name = trimmed.Substring(colon + 1).Trim();
            if (name.Length > 0 && !result.Contains(name))
            {
                result.Add(name);
            }
        }
        return result;
    }

    public static string Connect(string profile)
    {
        if (string.IsNullOrWhiteSpace(profile))
        {
        return Loc.T("未选择 Wi-Fi 配置");
        }
        var safe = profile.Replace("\"", "");
        var output = RunNetsh($"wlan connect name=\"{safe}\"");
        return string.IsNullOrWhiteSpace(output) ? Loc.T("已发送连接请求：") + safe : output.Trim();
    }

    private static string RunNetsh(string arguments)
    {
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(start);
            if (process is null)
            {
                return "";
            }
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return output;
        }
        catch
        {
            return "";
        }
    }

    private static string FindValue(string text, string key)
    {
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var colon = trimmed.IndexOf(':');
            if (colon >= 0)
            {
                return trimmed.Substring(colon + 1).Trim();
            }
        }
        return "";
    }
}
