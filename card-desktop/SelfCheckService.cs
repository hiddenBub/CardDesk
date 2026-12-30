using System;
using System.IO;
using System.Text;

namespace CardDesk;

public sealed class SelfCheckInput
{
    public DateTime Now { get; set; } = DateTime.Now;
    public string Version { get; set; } = "";
    public int ProcessId { get; set; }
    public bool Elevated { get; set; }
    public string Layout { get; set; } = "";
    public int CardCount { get; set; }
    public int ManagedWindows { get; set; }
    public int ParkedWindows { get; set; }
    public int ViewHiddenWindows { get; set; }
    public bool GesturesStarted { get; set; }
    public bool PointerFreeze { get; set; }
    public string GestureLastState { get; set; } = "";
    public bool TaskbarHidden { get; set; }
    public bool RecoverySnapshotPresent { get; set; }
    public int RecoveryWindowCount { get; set; }
    public string NotificationStatus { get; set; } = "";
    public string DshStatus { get; set; } = "";
    public bool SettingsFileExists { get; set; }
    public bool SettingsBackupExists { get; set; }
    public bool StartupBackupExists { get; set; }
    public string SettingsHash { get; set; } = "";
    public long LogBytes { get; set; }
    public int LogArchives { get; set; }
    public string PetSource { get; set; } = "";
    public string PetState { get; set; } = "";
    public string SelectedCard { get; set; } = "";
    public string Display { get; set; } = "";
    public string ExcludedProcesses { get; set; } = "";
    public int MessageCount { get; set; }
    public int MutedMessageCount { get; set; }
    public string MutedSources { get; set; } = "";
    public int UnreadMessages { get; set; }
}

/// <summary>
/// Local health snapshot for support and self-diagnostics. Contains no window
/// contents or user credentials; written to %LOCALAPPDATA%\CardDesk\selfcheck.txt.
/// </summary>
public static class SelfCheckService
{
    public static string FilePath => Path.Combine(AppPaths.DataDirectory, "selfcheck.txt");

    public static string BuildReport(SelfCheckInput input)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CardDesk 自检报告");
        sb.AppendLine("==================");
        sb.AppendLine("时间: " + input.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("版本: " + (string.IsNullOrWhiteSpace(input.Version) ? "unknown" : input.Version));
        sb.AppendLine("进程: pid=" + input.ProcessId + " 管理员=" + (input.Elevated ? "是" : "否"));
        sb.AppendLine("当前高亮卡: " + (string.IsNullOrWhiteSpace(input.SelectedCard) ? "-" : input.SelectedCard));
        sb.AppendLine("显示器: " + (string.IsNullOrWhiteSpace(input.Display) ? "-" : input.Display));
        sb.AppendLine("排除托管的进程: " + (string.IsNullOrWhiteSpace(input.ExcludedProcesses) ? "(无)" : input.ExcludedProcesses));
        sb.AppendLine("布局: " + input.Layout + " 卡片数=" + input.CardCount + " 托管窗口=" + input.ManagedWindows
            + " 后台停放=" + input.ParkedWindows + " 视图隐藏=" + input.ViewHiddenWindows);
        sb.AppendLine("触摸板边缘手势: 已启动=" + (input.GesturesStarted ? "是" : "否")
            + " 指针冻结=" + (input.PointerFreeze ? "是" : "否")
            + " 最后状态=" + (string.IsNullOrWhiteSpace(input.GestureLastState) ? "-" : input.GestureLastState));
        sb.AppendLine("任务栏: " + (input.TaskbarHidden ? "已隐藏(由 CardDesk 管理)" : "可见"));
        sb.AppendLine("异常恢复快照: " + (input.RecoverySnapshotPresent
            ? "已写入 " + input.RecoveryWindowCount + " 个窗口"
            : "不存在(若 CardDesk 正常运行建议检查恢复快照)"));
        sb.AppendLine("通知监听: " + (string.IsNullOrWhiteSpace(input.NotificationStatus) ? "尚未初始化" : input.NotificationStatus));
        sb.AppendLine("消息中心: 共 " + input.MessageCount + " 条 未读=" + input.UnreadMessages
            + " 静音消息=" + input.MutedMessageCount
            + " 静音来源=" + (string.IsNullOrWhiteSpace(input.MutedSources) ? "(无)" : input.MutedSources));
        sb.AppendLine("DSH 本地状态: " + (string.IsNullOrWhiteSpace(input.DshStatus) ? "未连接" : input.DshStatus));
        sb.AppendLine("桌宠: 来源=" + (string.IsNullOrWhiteSpace(input.PetSource) ? "-" : input.PetSource) + " 状态=" + input.PetState);
        sb.AppendLine("设置: 文件存在=" + (input.SettingsFileExists ? "是" : "否")
            + " 上次保存备份=" + (input.SettingsBackupExists ? "是" : "否")
            + " 启动备份=" + (input.StartupBackupExists ? "是" : "否")
            + " 摘要=" + input.SettingsHash);
        var logMb = input.LogBytes / (1024.0 * 1024.0);
        sb.AppendLine("日志: " + logMb.ToString("0.0") + "MB 归档数=" + input.LogArchives + " 路径=" + AppPaths.LogFile);
        sb.AppendLine("报告文件: " + FilePath);
        sb.AppendLine();
        sb.AppendLine("说明: 报告仅包含本机运行状态，不包含模型请求，不上传网络。");
        return sb.ToString();
    }

    public static string WriteReport(SelfCheckInput input)
    {
        var report = BuildReport(input);
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(FilePath, report, new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            AppLog.Warn("SelfCheck: write failed " + error.Message);
        }
        return report;
    }

    public static int CountLogArchives()
    {
        var count = 0;
        for (var i = 1; i <= 3; i++)
        {
            try { if (File.Exists(AppPaths.LogFile + "." + i)) count++; } catch { }
        }
        return count;
    }

    public static long CurrentLogBytes()
    {
        try { return File.Exists(AppPaths.LogFile) ? new FileInfo(AppPaths.LogFile).Length : 0; }
        catch { return 0; }
    }
}
