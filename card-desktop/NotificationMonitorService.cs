using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace CardDesk;

public enum NotificationAppKind
{
    Other,
    WeChat,
    WeCom,
    DingTalk,
}

public sealed class DesktopNotification
{
    public string Key { get; init; } = "";
    public NotificationAppKind Kind { get; init; }
    public string AppId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
}

public sealed class NotificationSnapshot
{
    public string Status { get; init; } = "Starting";
    public IReadOnlyList<DesktopNotification> Items { get; init; } = Array.Empty<DesktopNotification>();
    public long Version { get; init; }
}

public sealed class NotificationMonitorService : IDisposable
{
    private const string HelperScript = """
param([int]$ParentPid = 0)
$ErrorActionPreference = 'Stop'
try {
  [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
  $OutputEncoding = [System.Text.Encoding]::UTF8
} catch {}
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.UI.Notifications.NotificationKinds, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.UserNotification, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.KnownNotificationBindings, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.Management.UserNotificationListener, Windows.UI.Notifications, ContentType=WindowsRuntime]
$null = [Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus, Windows.UI.Notifications, ContentType=WindowsRuntime]
function Await-WinRt($WinRtTask, $ResultType) {
  $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
  $netTask = $asTask.MakeGenericMethod($ResultType).Invoke($null, @($WinRtTask))
  $netTask.Wait(-1) | Out-Null
  return $netTask.Result
}
$listener = $null
$requested = $false
while ($true) {
  if ($ParentPid -gt 0) {
    $parent = Get-Process -Id $ParentPid -ErrorAction SilentlyContinue
    if ($null -eq $parent) { break }
  }
  try {
    if ($null -eq $listener) {
      $listener = [Windows.UI.Notifications.Management.UserNotificationListener]::Current
    }
    $status = $listener.GetAccessStatus().ToString()
    if ($status -eq 'Unspecified' -and -not $requested) {
      $requested = $true
      try {
        $null = Await-WinRt ($listener.RequestAccessAsync()) ([Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus])
      } catch {}
      $status = $listener.GetAccessStatus().ToString()
    }
    $notifications = @()
    if ($status -eq 'Allowed') {
      $op = $listener.GetNotificationsAsync([Windows.UI.Notifications.NotificationKinds]::Toast)
      $result = Await-WinRt $op ([System.Collections.Generic.IReadOnlyList[Windows.UI.Notifications.UserNotification]])
      $list = @()
      foreach ($n in $result) {
        $title = ''
        $body = ''
        try {
          $binding = $n.Notification.Visual.GetBinding([Windows.UI.Notifications.KnownNotificationBindings]::ToastGeneric)
          if ($null -ne $binding) {
            $idx = 0
            foreach ($t in $binding.GetTextElements()) {
              if ($idx -eq 0) { $title = [string]$t.Text }
              elseif ($idx -eq 1) { $body = [string]$t.Text }
              elseif ($idx -gt 1) {
                if ($body.Length -gt 0) { $body += ' ' }
                $body += [string]$t.Text
              }
              $idx++
            }
          }
        } catch {}
        $list += [pscustomobject]@{
          id = [string]$n.Id
          created = $n.CreationTime.ToString('o')
          appId = [string]$n.AppInfo.AppUserModelId
          displayName = [string]$n.AppInfo.DisplayInfo.DisplayName
          title = $title
          body = $body
        }
      }
      $notifications = $list
    }
    $payload = [pscustomobject]@{ status = $status; notifications = $notifications; time = (Get-Date).ToString('o') }
    Write-Output ($payload | ConvertTo-Json -Compress -Depth 5)
  } catch {
    $payload = [pscustomobject]@{ status = 'Error'; error = $_.Exception.Message; notifications = @(); time = (Get-Date).ToString('o') }
    Write-Output ($payload | ConvertTo-Json -Compress -Depth 5)
    $listener = $null
  }
  Start-Sleep -Milliseconds 2000
}
""";

    private readonly object _sync = new();
    private Process? _process;
    private DateTime _nextStartAttemptUtc = DateTime.MinValue;
    private string _status = "Starting";
    private List<DesktopNotification> _items = new();
    private long _version;
    private long _lastDeliveredVersion;
    private bool _disposed;
    private string _lastError = "";

    public NotificationSnapshot? Poll()
    {
        EnsureHelper();
        lock (_sync)
        {
            if (_disposed || _version == _lastDeliveredVersion) return null;
            _lastDeliveredVersion = _version;
            return new NotificationSnapshot
            {
                Status = _status,
                Items = _items.ToArray(),
                Version = _version,
            };
        }
    }

    private void EnsureHelper()
    {
        Process? current;
        lock (_sync)
        {
            if (_disposed) return;
            current = _process;
        }
        if (current is not null)
        {
            try
            {
                if (!current.HasExited) return;
            }
            catch
            {
            }
        }
        var now = DateTime.UtcNow;
        lock (_sync)
        {
            if (now < _nextStartAttemptUtc) return;
            _nextStartAttemptUtc = now.AddSeconds(15);
        }
        try
        {
            StartHelper();
        }
        catch (Exception error)
        {
            AppLog.Write("Notification: helper start failed: " + error.Message);
            lock (_sync)
            {
                _lastError = error.Message;
            }
        }
    }

    private void StartHelper()
    {
        var compiledHelper = Path.Combine(AppContext.BaseDirectory, "CardDesk.NotificationHelper.exe");
        var usingCompiledHelper = File.Exists(compiledHelper);
        ProcessStartInfo startInfo;
        if (usingCompiledHelper)
        {
            // This is a small native .NET/WinRT listener: ~45MB working set
            // and <1% CPU, versus ~95MB and 2-7% for long-running PowerShell.
            startInfo = new ProcessStartInfo
            {
                FileName = compiledHelper,
                Arguments = "--parent-pid " + Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
        }
        else
        {
            // Development/unpackaged fallback when the helper was not copied.
            var scriptPath = Path.Combine(AppPaths.DataDirectory, "notification-helper.ps1");
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(scriptPath, HelperScript, new UTF8Encoding(false));
            startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -Sta -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath
                    + "\" -ParentPid " + Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
        }
        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, eventArgs) => OnOutputDataReceived(eventArgs.Data);
        process.ErrorDataReceived += (_, eventArgs) => OnErrorDataReceived(eventArgs.Data);
        process.Exited += (_, _) => OnHelperExited(process);
        lock (_sync)
        {
            _process = process;
            _status = "Starting";
            _lastError = "";
        }
        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch
        {
            lock (_sync)
            {
                if (ReferenceEquals(_process, process)) _process = null;
            }
            process.Dispose();
            throw;
        }
        AppLog.Write("Notification: helper started pid=" + process.Id.ToString(CultureInfo.InvariantCulture)
            + " kind=" + (usingCompiledHelper ? "compiled" : "powershell-fallback"));
    }

    private void OnHelperExited(Process process)
    {
        lock (_sync)
        {
            if (ReferenceEquals(_process, process))
            {
                _process = null;
                _items = new List<DesktopNotification>();
                _status = "Stopped";
                _version++;
            }
        }
    }

    private void OnOutputDataReceived(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var status = GetString(root, "status");
            if (string.IsNullOrWhiteSpace(status)) status = "Unknown";
            var items = new List<DesktopNotification>();
            if (root.TryGetProperty("notifications", out var array) && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in array.EnumerateArray())
                {
                    var appId = GetString(element, "appId");
                    var displayName = GetString(element, "displayName");
                    var title = GetString(element, "title");
                    var body = GetString(element, "body");
                    var id = element.TryGetProperty("id", out var idElement)
                        ? (idElement.ValueKind == JsonValueKind.String ? idElement.GetString() ?? "" : idElement.ToString())
                        : "";
                    var created = GetString(element, "created");
                    items.Add(new DesktopNotification
                    {
                        Key = appId + "|" + id + "|" + created,
                        Kind = ClassifyApp(appId, displayName),
                        AppId = appId,
                        DisplayName = displayName,
                        Title = title,
                        Body = body,
                    });
                }
            }
            lock (_sync)
            {
                _status = status;
                _items = items;
                _version++;
                _lastError = "";
            }
        }
        catch (Exception error)
        {
            lock (_sync)
            {
                _lastError = error.Message;
            }
        }
    }

    private void OnErrorDataReceived(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_sync)
        {
            _lastError = line.Trim();
        }
    }

    private static string GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    public static NotificationAppKind ClassifyApp(string? appId, string? displayName)
    {
        var text = ((appId ?? "") + " " + (displayName ?? "")).ToLowerInvariant();
        if (text.Contains("wxwork", StringComparison.Ordinal)
            || text.Contains("wecom", StringComparison.Ordinal)
            || text.Contains("企业微信", StringComparison.Ordinal))
        {
            return NotificationAppKind.WeCom;
        }
        if (text.Contains("dingtalk", StringComparison.Ordinal)
            || text.Contains("dingding", StringComparison.Ordinal)
            || text.Contains("钉钉", StringComparison.Ordinal))
        {
            return NotificationAppKind.DingTalk;
        }
        if (text.Contains("wechat", StringComparison.Ordinal)
            || text.Contains("weixin", StringComparison.Ordinal)
            || text.Contains("微信", StringComparison.Ordinal))
        {
            return NotificationAppKind.WeChat;
        }
        return NotificationAppKind.Other;
    }

    public static NotificationAppKind ClassifyTarget(ModeTarget? target)
    {
        if (target is null) return NotificationAppKind.Other;
        var text = (target.Label ?? "") + " " + (target.Key ?? "") + " "
            + string.Join(" ", target.ProcessPatterns ?? Array.Empty<string>());
        return ClassifyApp(text, target.Label);
    }

    public static string Label(NotificationAppKind kind)
    {
        return kind switch
        {
            NotificationAppKind.WeChat => "微信",
            NotificationAppKind.WeCom => "企业微信",
            NotificationAppKind.DingTalk => "钉钉",
            _ => "通知",
        };
    }

    public void Dispose()
    {
        Process? process;
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            process = _process;
            _process = null;
        }
        if (process is null) return;
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
        }
        try
        {
            process.Dispose();
        }
        catch
        {
        }
    }
}
