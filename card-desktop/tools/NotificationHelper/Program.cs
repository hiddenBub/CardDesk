using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace CardDesk.NotificationHelper;

internal static class Program
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    [STAThread]
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var parentPid = 0;
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--parent-pid"
                && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                parentPid = parsed;
            }
        }
        var listener = UserNotificationListener.Current;
        var requested = false;
        string? lastPayload = null;
        while (!ParentExited(parentPid))
        {
            try
            {
                var status = listener.GetAccessStatus();
                if (status == UserNotificationListenerAccessStatus.Unspecified && !requested)
                {
                    requested = true;
                    try
                    {
                        await listener.RequestAccessAsync();
                    }
                    catch
                    {
                    }
                    status = listener.GetAccessStatus();
                }
                var notifications = new List<object>();
                if (status == UserNotificationListenerAccessStatus.Allowed)
                {
                    var result = await listener.GetNotificationsAsync(NotificationKinds.Toast);
                    foreach (var notification in result)
                    {
                        var title = "";
                        var body = "";
                        try
                        {
                            var binding = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                            if (binding is not null)
                            {
                                var index = 0;
                                foreach (var textElement in binding.GetTextElements())
                                {
                                    var text = textElement.Text ?? "";
                                    if (index == 0) title = text;
                                    else if (index == 1) body = text;
                                    else if (text.Length > 0) body += (body.Length > 0 ? " " : "") + text;
                                    index++;
                                }
                            }
                        }
                        catch
                        {
                        }
                        notifications.Add(new
                        {
                            id = notification.Id.ToString(),
                            created = notification.CreationTime.ToString("o", CultureInfo.InvariantCulture),
                            appId = notification.AppInfo.AppUserModelId ?? "",
                            displayName = notification.AppInfo.DisplayInfo.DisplayName ?? "",
                            title,
                            body,
                        });
                    }
                }
                var payload = JsonSerializer.Serialize(new
                {
                    status = status.ToString(),
                    notifications,
                });
                // Only emit on change. The parent treats each output line as a
                // new snapshot version, so repeating identical JSON every poll
                // would wake its UI and allocate for no reason.
                if (!string.Equals(payload, lastPayload, StringComparison.Ordinal))
                {
                    lastPayload = payload;
                    Console.WriteLine(payload);
                    Console.Out.Flush();
                }
            }
            catch (Exception error)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    status = "Error",
                    error = error.Message,
                    notifications = Array.Empty<object>(),
                });
                if (!string.Equals(payload, lastPayload, StringComparison.Ordinal))
                {
                    lastPayload = payload;
                    Console.WriteLine(payload);
                    Console.Out.Flush();
                }
            }
            await Task.Delay(PollInterval);
        }
        return 0;
    }

    private static bool ParentExited(int parentPid)
    {
        if (parentPid <= 0) return false;
        try
        {
            using var parent = Process.GetProcessById(parentPid);
            return parent.HasExited;
        }
        catch
        {
            return true;
        }
    }
}
