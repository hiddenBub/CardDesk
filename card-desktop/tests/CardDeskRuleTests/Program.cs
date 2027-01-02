using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Text.Json;
using CardDesk;

if (args.Contains("--list-targets"))
{
    AppCatalog.RefreshInstalledTargets();
    foreach (var target in AppCatalog.GetCardPickerTargets())
        Console.WriteLine($"{target.Key} || {target.Label} || {target.LaunchPath}");
    return 0;
}
if (args.Contains("--list-apps"))
{
    foreach (var app in InstalledAppService.GetAll())
        Console.WriteLine($"{app.Name} || {app.AppId} || {app.ShortcutPath}");
    return 0;
}

var failures = new List<string>();
var passed = 0;
void Check(string name, bool ok, string? detail = null)
{
    if (ok) { passed++; Console.WriteLine("PASS " + name); }
    else { failures.Add(name); Console.WriteLine("FAIL " + name + (detail is null ? "" : " :: " + detail)); }
}

List<CardConfig> Cards(params int[] counts)
{
    var list = new List<CardConfig>();
    for (var i = 0; i < counts.Length; i++)
    {
        var card = new CardConfig();
        for (var j = 0; j < counts[i]; j++) card.TryAddBoundApp($"app-{i + 1}-{j + 1}");
        list.Add(card);
    }
    return list;
}

void ExpectPlan(string name, CardPlacement? actual, int page, int slot, bool newPage, string reason, int? pageAfter = null)
{
    var ok = actual is not null && actual.Page == page && actual.Slot == slot && actual.NeedsNewPage == newPage && actual.Reason == reason
        && (pageAfter is null || actual.PageCountAfter == pageAfter);
    Check(name, ok, actual?.ToString() ?? "null");
}

// Rule 1: fewer than three occupied card slots on the page => fill a new card slot.
ExpectPlan("R1-01 empty page recent -> new card C1", CardPlacementPlanner.Plan(Cards(0, 0, 0), 0, 1, null), 0, 0, false, "new-card-under-3");
ExpectPlan("R1-02 one card recent -> new card C2 not add to C1", CardPlacementPlanner.Plan(Cards(1, 0, 0), 0, 0, null), 0, 1, false, "new-card-under-3");
ExpectPlan("R1-03 one card add from C2 -> new card C1", CardPlacementPlanner.Plan(Cards(0, 2, 0), 0, 1, 1), 0, 0, false, "new-card-under-3");
ExpectPlan("R1-04 two cards add from nonhighlight C3 -> remaining C2", CardPlacementPlanner.Plan(Cards(2, 0, 1), 0, 0, 2), 0, 1, false, "new-card-under-3");
ExpectPlan("R1-05 one card with one app even if highlighted full possible -> new card", CardPlacementPlanner.Plan(Cards(0, 3, 0), 0, 1, null), 0, 0, false, "new-card-under-3");

// Rule 2: three occupied cards, highlighted has capacity (<3 stored apps).
ExpectPlan("R2-01 recent -> highlighted C2", CardPlacementPlanner.Plan(Cards(1, 1, 1), 0, 1, null), 0, 1, false, "highlighted-or-recent");
ExpectPlan("R2-02 add on highlighted C2 -> C2", CardPlacementPlanner.Plan(Cards(1, 1, 1), 0, 1, 1), 0, 1, false, "highlighted-or-recent");
ExpectPlan("R2-03 add on nonhighlight C3 -> button C3", CardPlacementPlanner.Plan(Cards(1, 1, 1), 0, 1, 2), 0, 2, false, "button-card");
ExpectPlan("R2-04 recent while highlighted C2 has 2 -> C2", CardPlacementPlanner.Plan(Cards(3, 2, 3), 0, 1, null), 0, 1, false, "highlighted-or-recent");
ExpectPlan("R2-05 add C3 room -> C3 even though C1/C2 full", CardPlacementPlanner.Plan(Cards(3, 3, 2), 0, 0, 2), 0, 2, false, "button-card");
ExpectPlan("R2-06 add on full nonhighlight C3 -> highlighted C2 if room", CardPlacementPlanner.Plan(Cards(3, 2, 3), 0, 1, 2), 0, 1, false, "fallback-highlighted");
ExpectPlan("R2-07 add nonhighlight C2 full, C1 highlighted room -> C1", CardPlacementPlanner.Plan(Cards(1, 3, 3), 0, 0, 1), 0, 0, false, "fallback-highlighted");

// Rule 3: highlighted full while another card not full (capacity 3).
ExpectPlan("R3-01 recent highlighted C1 full -> first available C2", CardPlacementPlanner.Plan(Cards(3, 1, 2), 0, 0, null), 0, 1, false, "first-available-card");
ExpectPlan("R3-02 recent highlighted C1 full -> first available C2 though C3 less loaded", CardPlacementPlanner.Plan(Cards(3, 2, 1), 0, 0, null), 0, 1, false, "first-available-card");
ExpectPlan("R3-03 add on highlighted C1 full -> first available C2", CardPlacementPlanner.Plan(Cards(3, 1, 2), 0, 0, 0), 0, 1, false, "first-available-card");
ExpectPlan("R3-04 add nonhighlight C2 with room despite highlighted C1 full -> C2", CardPlacementPlanner.Plan(Cards(3, 2, 3), 0, 0, 1), 0, 1, false, "button-card");
ExpectPlan("R3-05 add nonhighlight C2 full while C1 highlighted full -> first available C3", CardPlacementPlanner.Plan(Cards(3, 3, 1), 0, 0, 1), 0, 2, false, "first-available-card");
ExpectPlan("R3-06 add nonhighlight C3 full with highlighted C2 full -> first available C1", CardPlacementPlanner.Plan(Cards(2, 3, 3), 0, 1, 2), 0, 0, false, "first-available-card");
ExpectPlan("R3-07 recent highlighted C2 full -> first available C1", CardPlacementPlanner.Plan(Cards(2, 3, 3), 0, 1, null), 0, 0, false, "first-available-card");

// Rule 4: all three cards full => advance to next screen; existing next with room is reused; else new page.
ExpectPlan("R4-01 all 9 full no screen2 -> append screen2 first card", CardPlacementPlanner.Plan(Cards(3, 3, 3), 0, 1, null), 1, 3, true, "next-screen-new-page", 2);
ExpectPlan("R4-02 all full add button -> append screen2", CardPlacementPlanner.Plan(Cards(3, 3, 3), 0, 2, 1), 1, 3, true, "next-screen-new-page", 2);
ExpectPlan("R4-03 existing screen2 empty -> switch existing, do not append", CardPlacementPlanner.Plan(Cards(3, 3, 3, 0, 0, 0), 0, 0, 0), 1, 3, false, "next-screen-new-card", 2);
ExpectPlan("R4-04 existing screen2 occupied3 with C4 room -> first available C4", CardPlacementPlanner.Plan(Cards(3, 3, 3, 2, 3, 3), 0, 1, null), 1, 3, false, "next-screen-available-card", 2);
ExpectPlan("R4-05 existing screen2 fewer than3 cards -> new empty card C6", CardPlacementPlanner.Plan(Cards(3, 3, 3, 3, 3, 0), 0, 0, null), 1, 5, false, "next-screen-new-card", 2);
ExpectPlan("R4-06 existing screen2 full but screen3 room -> skip to first available screen3", CardPlacementPlanner.Plan(Cards(3, 3, 3, 3, 3, 3, 1, 3, 3), 0, 0, null), 2, 6, false, "next-screen-available-card", 3);
Check("R4-07 all 4 screens full -> no placement", CardPlacementPlanner.Plan(Enumerable.Repeat(3, 12).Aggregate(new List<CardConfig>(), (list, count) => { list.AddRange(Cards(count)); return list; }), 3, 0, null) is null);
Check("R4-08 screen2 full no later before max2 -> no new screen when max reached", CardPlacementPlanner.Plan(Cards(3, 3, 3, 3, 3, 3), 1, 0, null, maxPages: 2) is null);

// Card ownership and migration safety.
var ownership = new CardConfig();
Check("OWN-01 add first app is top", ownership.TryAddBoundApp("Dsh") && ownership.AppKey == "dsh" && ownership.BoundCount() == 1);
Check("OWN-02 add second app keeps first bound and new top", ownership.TryAddBoundApp("EDGE") && ownership.AppKey == "edge" && ownership.HasBoundApp("dsh") && ownership.BoundCount() == 2);
Check("OWN-03 duplicate add rejected", !ownership.TryAddBoundApp("dsh") && ownership.BoundCount() == 2);
Check("OWN-04 add third and fourth rejected", ownership.TryAddBoundApp("clash") && !ownership.TryAddBoundApp("notepad") && ownership.BoundCount() == 3 && ownership.AppKey == "clash");
Check("OWN-05 activate stored app only changes top", ownership.ActivateBoundApp("dsh") && ownership.AppKey == "dsh" && ownership.BoundCount() == 3 && ownership.HasBoundApp("edge") && ownership.HasBoundApp("clash"));
Check("OWN-06 activate unbound rejected", !ownership.ActivateBoundApp("notepad") && ownership.AppKey == "dsh");
var clone = ownership.CloneFromTest();
clone.BoundApps.Remove("edge");
Check("OWN-07 clone deep copies BoundApps", ownership.BoundCount() == 3 && clone.BoundCount() == 2);

var legacyJson = "{\"CurrentMode\":\"custom\",\"Cards\":[{\"Id\":\"c1\",\"AppKey\":\"DSH\",\"Span\":4},{\"Id\":\"c2\",\"AppKey\":\"edge\",\"Span\":4},{\"Id\":\"c3\",\"AppKey\":\"clash\",\"Span\":4}]}";
var legacy = JsonSerializer.Deserialize<DeskSettings>(legacyJson)!;
legacy.Normalize();
Check("MIG-01 legacy single AppKey -> BoundApps one each", legacy.Cards.Count == 3 && legacy.Cards.All(c => c.BoundCount() == 1) && legacy.Cards[0].HasBoundApp("dsh") && legacy.Cards[1].HasBoundApp("edge") && legacy.Cards[2].HasBoundApp("clash"), string.Join("|", legacy.Cards.Select(c => string.Join(",", c.BoundApps))));

var multi = new DeskSettings
{
    CurrentMode = "custom",
    Cards = new List<CardConfig>
    {
        new() { AppKey = "edge", BoundApps = new List<string> { "dsh", "edge", "clash", "overflow" } },
        new() { AppKey = "edge", BoundApps = new List<string> { "edge", "notepad" } },
        new() { AppKey = "code", BoundApps = new List<string> { "code", "code", "terminal" } },
    }
};
multi.Normalize();
Check("MIG-02 max3 + duplicate removal preserves active top", multi.Cards[0].BoundCount() == 3 && multi.Cards[0].AppKey == "edge" && multi.Cards[1].BoundCount() == 1 && multi.Cards[1].HasBoundApp("notepad") && multi.Cards[1].AppKey == "notepad" && multi.Cards[2].BoundCount() == 2 && multi.Cards[2].AppKey == "code", string.Join(" | ", multi.Cards.Select(c => c.AppKey + ":" + string.Join(",", c.BoundApps))));
var roundTrip = JsonSerializer.Deserialize<DeskSettings>(JsonSerializer.Serialize(multi))!;
roundTrip.Normalize();
Check("MIG-03 BoundApps and active top JSON round-trip", roundTrip.Cards.Zip(multi.Cards).All(p => p.First.AppKey == p.Second.AppKey && p.First.BoundApps.SequenceEqual(p.Second.BoundApps)));

// Installed-app identity regressions (2026-12-27): dotted shell AppIDs must not
// degrade into broad process-name substrings, and Git Bash must resolve to mintty.
AppCatalog.AddInstalledTarget(new InstalledAppInfo { Name = "Visual Studio Code", AppId = "Microsoft.VisualStudioCode" });
var vscodeDynamic = AppCatalog.Get("Microsoft.VisualStudioCode")!;
Check("IDENT-01 dotted shell AppID keeps its complete process pattern",
    vscodeDynamic.ProcessPatterns.Contains("microsoft.visualstudiocode", StringComparer.OrdinalIgnoreCase)
    && !vscodeDynamic.ProcessPatterns.Contains("microsoft", StringComparer.OrdinalIgnoreCase),
    string.Join("|", vscodeDynamic.ProcessPatterns));
var defenderCandidate = new WindowCandidate
{
    Handle = new IntPtr(1),
    ProcessId = 1,
    ProcessName = "MicrosoftSecurityApp",
    ImagePath = @"C:\Windows\System32\SecurityHealth\MicrosoftSecurityApp.exe",
    ClassName = "HwndWrapper[MicrosoftSecurityApp.exe;;test]",
    Title = "Microsoft Defender",
    AppUserModelId = "",
};
Check("IDENT-02 VS Code identity rejects hidden Microsoft Defender window",
    !ApplicationWindowResolver.IsMatch(vscodeDynamic, defenderCandidate),
    $"score={ApplicationWindowResolver.Score(vscodeDynamic, defenderCandidate)} patterns={string.Join("|", vscodeDynamic.ProcessPatterns)}");
var realVscodeCandidate = new WindowCandidate
{
    Handle = new IntPtr(2),
    ProcessId = 2,
    ProcessName = "Code",
    ImagePath = "",
    ClassName = "Chrome_WidgetWin_1",
    Title = "CardDesk - Visual Studio Code",
    AppUserModelId = "",
};
Check("IDENT-03 VS Code identity still accepts real Code.exe window",
    ApplicationWindowResolver.IsMatch(vscodeDynamic, realVscodeCandidate),
    $"score={ApplicationWindowResolver.Score(vscodeDynamic, realVscodeCandidate)} patterns={string.Join("|", vscodeDynamic.ProcessPatterns)}");
AppCatalog.AddInstalledTarget(new InstalledAppInfo { Name = "Git Bash", AppId = "Probe.GitBash.{TEST}" });
var gitBashTarget = AppCatalog.Get("Probe.GitBash.{TEST}")!;
var minttyCandidate = new WindowCandidate
{
    Handle = new IntPtr(3),
    ProcessId = 3,
    ProcessName = "mintty",
    ImagePath = @"C:\Program Files\Git\usr\bin\mintty.exe",
    ClassName = "mintty",
    Title = "MINGW64:/c/Users/test",
    AppUserModelId = "",
};
Check("IDENT-04 Git Bash maps its launcher to the real mintty window",
    gitBashTarget.ProcessPatterns.Contains("mintty", StringComparer.OrdinalIgnoreCase)
    && ApplicationWindowResolver.IsMatch(gitBashTarget, minttyCandidate),
    string.Join("|", gitBashTarget.ProcessPatterns));

// R23 chrome classification: ordinary framed windows use CardDesk chrome;
// only shared native hosts keep their system titlebar.
Check("CHROME-01 classic Win32/WPF/WinForms frames use CardDesk chrome",
    !WindowManager.IsNativeFramedWindow("Notepad", 0x14CF0000)
    && !WindowManager.IsNativeFramedWindow("CabinetWClass", 0x14CF0000)
    && !WindowManager.IsNativeFramedWindow("HwndWrapper[WpfApp;;test]", 0x16CF0000)
    && !WindowManager.IsNativeFramedWindow("WindowsForms10.Window.8.app.0.test", 0x16CF0000));
Check("CHROME-02 Windows Terminal remains native; UWP ApplicationFrameWindow uses custom chrome",
    WindowManager.IsNativeFramedWindow("CASCADIA_HOSTING_WINDOW_CLASS", 0x16CF0000)
    && !WindowManager.IsNativeFramedWindow("ApplicationFrameWindow", 0x94CF0000));
Check("CHROME-03 self-drawn shells still use custom chrome",
    !WindowManager.IsNativeFramedWindow("Chrome_WidgetWin_1", 0x36CF0000)
    && !WindowManager.IsNativeFramedWindow("Qt51514QWindowIcon", 0x14CF0000)
    && !WindowManager.IsNativeFramedWindow("mintty", 0x14CF0000)
    && !WindowManager.IsNativeFramedWindow("ConsoleWindowClass", 0x14CF0000));

AppCatalog.AddInstalledTarget(new InstalledAppInfo { Name = "此电脑", AppId = "Microsoft.Windows.Computer" });
var thisPcTarget = AppCatalog.Get("Microsoft.Windows.Computer")!;
var thisPcWindow = new WindowCandidate
{
    Handle = new IntPtr(5),
    ProcessId = 5,
    ProcessName = "explorer",
    ImagePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
    ClassName = "CabinetWClass",
    Title = "This PC",
    AppUserModelId = "",
};
Check("IDENT-05 This PC shell entry matches Explorer window by executable identity",
    (AppCatalog.ResolveExecutableHint(thisPcTarget) ?? "").EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)
    && ApplicationWindowResolver.IsMatch(thisPcTarget, thisPcWindow),
    $"hint={AppCatalog.ResolveExecutableHint(thisPcTarget)} score={ApplicationWindowResolver.Score(thisPcTarget, thisPcWindow)}");

// Desktop pet layout and persistence rules (2026-12-30).
var petColumns = new[]
{
    new PetRect(20, 68, 544, 905),
    new PetRect(582, 68, 544, 905),
    new PetRect(1144, 68, 544, 905),
};
var petCenter = PetLayoutEngine.Compute(petColumns, 1, petCardSelected: true);
Check("PET-01 pet card highlighted renders centered inside itself", petCenter.Visible && petCenter.Peek == PetPeekSide.Inside && petCenter.Animating == false && petCenter.Card.Left == petColumns[1].Left && petCenter.Rect.Left > petCenter.Card.Left && petCenter.Rect.Right < petCenter.Card.Right && petCenter.Rect.Top > petCenter.Card.Top && petCenter.Rect.Bottom < petCenter.Card.Bottom, petCenter.ToString());
var peekLeft = PetLayoutEngine.Compute(petColumns, 0, petCardSelected: false);
var peekRight = PetLayoutEngine.Compute(petColumns, 2, petCardSelected: false);
var peekTop = PetLayoutEngine.Compute(petColumns, 1, petCardSelected: false);
Check("PET-02 left highlighted card peeks outside its right border", peekLeft.Peek == PetPeekSide.Right && peekLeft.Rect.Left >= peekLeft.Card.Right, peekLeft.ToString());
Check("PET-03 right highlighted card peeks outside its left border", peekRight.Peek == PetPeekSide.Left && peekRight.Rect.Right <= peekRight.Card.Left, peekRight.ToString());
Check("PET-04 center highlighted non-pet card peeks outside its top border", peekTop.Peek == PetPeekSide.Top && peekTop.Rect.Bottom <= peekTop.Card.Top, peekTop.ToString());
var leaving = PetLayoutEngine.Compute(petColumns, 0, petCardSelected: false, animatingOut: true);
Check("PET-05 walking out phase shifts peek further outside its edge", leaving.Animating && leaving.Rect.Left > peekLeft.Rect.Left, $"{peekLeft.Rect} -> {leaving.Rect}");
Check("PET-06 peek size stays small relative to card", peekLeft.Rect.Width <= 88 && peekLeft.Rect.Height <= 88 && peekTop.Rect.Width <= 88, peekLeft.Rect.ToString());
Check("PET-07 local pet is a first-class non-process app target", AppCatalog.Get("desktop-pet") is { IsLocalPet: true, Icon: IconKind.DesktopPet } && AppCatalog.GetCardPickerTargets().Any(target => target.IsLocalPet));
Check("PET-08 local pet has no process patterns or launch path", AppCatalog.Get("desktop-pet") is { ProcessPatterns.Length: 0, LaunchPath: "" });
Check("PET-12 startup migration preserves a user-selected top app on the pet centre card",
    PetCardMigrationPolicy.ShouldPreserveUserTop(new CardConfig
    {
        AppKey = "weixin",
        BoundApps = new List<string> { "msedge", "weixin", "desktop-pet" },
    })
    && !PetCardMigrationPolicy.ShouldPreserveUserTop(new CardConfig
    {
        AppKey = "desktop-pet",
        BoundApps = new List<string> { "msedge", "weixin", "desktop-pet" },
    })
    && !PetCardMigrationPolicy.ShouldPreserveUserTop(new CardConfig
    {
        AppKey = "weixin",
        BoundApps = new List<string> { "msedge", "weixin" },
    })
    && !PetCardMigrationPolicy.ShouldPreserveUserTop(new CardConfig
    {
        AppKey = "weixin",
        BoundApps = new List<string> { "desktop-pet" },
    }));
Check("PET-09 peeks never enter the target card boundary",
    peekLeft.Rect.Left >= peekLeft.Card.Right && peekRight.Rect.Right <= peekRight.Card.Left && peekTop.Rect.Bottom <= peekTop.Card.Top);
Check("PET-10 left peek shifts outward while walking away", leaving.Rect.Left > peekLeft.Rect.Left && leaving.Animating);
Check("PET-11 center pet remains inside C2 rather than peeking at edge", petCenter.Rect.Left >= petCenter.Card.Left && petCenter.Rect.Right <= petCenter.Card.Right && petCenter.Peek == PetPeekSide.Inside);
var focusPetColumns = new[] { new PetRect(20, 68, 1667, 905) };
var focusNonPet = PetLayoutEngine.Compute(focusPetColumns, 0, petCardSelected: false);
Check("PET-13 expanded C1/C3 card peeks from the top centre like C2",
    focusNonPet.Visible && focusNonPet.Peek == PetPeekSide.Top
    && focusNonPet.Rect.Bottom <= focusNonPet.Card.Top
    && Math.Abs((focusNonPet.Rect.Left + focusNonPet.Rect.Width / 2) - (focusNonPet.Card.Left + focusNonPet.Card.Width / 2)) < 0.01,
    focusNonPet.ToString());
var focusPet = PetLayoutEngine.Compute(focusPetColumns, 0, petCardSelected: true);
Check("PET-14 expanded pet card still centers the pet inside itself",
    focusPet.Visible && focusPet.Peek == PetPeekSide.Inside
    && focusPet.Rect.Left > focusPet.Card.Left && focusPet.Rect.Right < focusPet.Card.Right
    && focusPet.Rect.Top > focusPet.Card.Top && focusPet.Rect.Bottom < focusPet.Card.Bottom,
    focusPet.ToString());

// Milestone 1 reliability: crash-recovery snapshot DTOs and placement round-trip.
var recoveryPlacement = new Native.WINDOWPLACEMENT
{
    length = Marshal.SizeOf<Native.WINDOWPLACEMENT>(),
    flags = 0,
    showCmd = 3,
    ptMinPosition = new Native.POINT { X = 11, Y = 12 },
    ptMaxPosition = new Native.POINT { X = -1, Y = -1 },
    rcNormalPosition = new Native.RECT { Left = 10, Top = 20, Right = 910, Bottom = 720 },
};
var recoveryPlacementDto = RecoveryPlacement.From(recoveryPlacement);
var recoveryPlacementBack = recoveryPlacementDto.ToNative();
Check("REC-01 placement round-trip preserves showCmd/points/rect/length",
    recoveryPlacementBack.showCmd == 3
    && recoveryPlacementBack.ptMinPosition.X == 11 && recoveryPlacementBack.ptMinPosition.Y == 12
    && recoveryPlacementBack.rcNormalPosition.Left == 10 && recoveryPlacementBack.rcNormalPosition.Top == 20
    && recoveryPlacementBack.rcNormalPosition.Right == 910 && recoveryPlacementBack.rcNormalPosition.Bottom == 720
    && recoveryPlacementBack.length == Marshal.SizeOf<Native.WINDOWPLACEMENT>());
var recoverySnapshot = new RecoverySnapshot
{
    OwnerProcessId = 4242,
    SavedAtUtc = "2026-12-30T00:00:00Z",
    TaskbarHidden = true,
    Windows = new List<RecoveryWindow>
    {
        new()
        {
            Handle = 0x1234,
            ProcessId = 56,
            Style = 0x14CF0000,
            ExStyle = 0,
            Placement = recoveryPlacementDto,
            ProcessName = "explorer",
            Title = "test",
        },
    },
};
var recoveryJson = JsonSerializer.Serialize(recoverySnapshot);
var recoveryRestored = JsonSerializer.Deserialize<RecoverySnapshot>(recoveryJson)!;
Check("REC-02 crash-recovery snapshot JSON round-trip",
    recoveryRestored.OwnerProcessId == 4242 && recoveryRestored.TaskbarHidden
    && recoveryRestored.Windows.Count == 1
    && recoveryRestored.Windows[0].Handle == 0x1234
    && recoveryRestored.Windows[0].ProcessId == 56
    && recoveryRestored.Windows[0].Style == 0x14CF0000
    && recoveryRestored.Windows[0].Placement is { ShowCmd: 3, Left: 10, Top: 20, Right: 910, Bottom: 720 });

// Milestone 2 operability: local self-check report content.
var selfCheckReport = SelfCheckService.BuildReport(new SelfCheckInput
{
    Version = "1.1.0",
    ProcessId = 1234,
    Elevated = true,
    Layout = "three",
    CardCount = 3,
    ManagedWindows = 2,
    ParkedWindows = 4,
    GesturesStarted = true,
    TaskbarHidden = true,
    RecoverySnapshotPresent = true,
    RecoveryWindowCount = 7,
    DshStatus = "待命",
    PetSource = "本机 whale-girl",
    PetState = "idle",
    SettingsFileExists = true,
    SettingsBackupExists = true,
    SettingsHash = "ABCDEF1234567890",
    LogBytes = 2 * 1024 * 1024,
    LogArchives = 1,
    MessageCount = 5,
    MutedMessageCount = 2,
    MutedSources = "微信",
    UnreadMessages = 3,
});
Check("OPS-01 self-check report includes version/runtime/windows/recovery/settings/log",
    selfCheckReport.Contains("版本: 1.1.0") && selfCheckReport.Contains("pid=1234 管理员=是")
    && selfCheckReport.Contains("托管窗口=2 后台停放=4")
    && selfCheckReport.Contains("已写入 7 个窗口")
    && selfCheckReport.Contains("摘要=ABCDEF1234567890")
    && selfCheckReport.Contains("2.0MB 归档数=1")
    && selfCheckReport.Contains("消息中心: 共 5 条 未读=3 静音消息=2 静音来源=微信")
    && selfCheckReport.Contains("桌宠: 来源=本机 whale-girl"));

// Milestone 3: configurable adoption exclusions.
WindowManager.SetUserExcludedProcesses(new[] { "notepad", "task*", " Task* ", "" });
Check("EXCL-01 exclusion list normalizes and supports prefix wildcard",
    WindowManager.IsUserExcludedProcess("notepad")
    && WindowManager.IsUserExcludedProcess("TaskMgr")
    && !WindowManager.IsUserExcludedProcess("msedge"));
WindowManager.SetUserExcludedProcesses(Array.Empty<string>());
Check("EXCL-02 clearing exclusions restores normal adoption", !WindowManager.IsUserExcludedProcess("notepad"));
var exclusionSettings = new DeskSettings { ExcludedProcesses = new List<string> { " Notepad ", "notepad", "task*", "" } };
exclusionSettings.Normalize();
Check("EXCL-03 settings normalize trims/dedupes exclusions",
    exclusionSettings.ExcludedProcesses.SequenceEqual(new[] { "notepad", "task*" }),
    string.Join("|", exclusionSettings.ExcludedProcesses));
var exclusionClone = exclusionSettings.Clone();
exclusionClone.ExcludedProcesses.Add("other");
Check("EXCL-04 settings clone deep-copies exclusions", exclusionSettings.ExcludedProcesses.Count == 2);

// Milestone 4: persistent local message history and per-source mute.
var msgNow = new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Local);
var history = MessageStore.Normalize(new[]
{
    new DeskMessage { Time = msgNow.AddMinutes(-5), Source = " 微信 ", Text = " 旧消息 " },
    new DeskMessage { Time = msgNow, Source = "QQ", Text = "新消息", Muted = true },
    new DeskMessage { Time = msgNow, Source = "空", Text = "   " },
}, max: 200);
Check("MSG-01 history normalizes newest-first, trims and drops blanks",
    history.Count == 2 && history[0].Source == "QQ" && history[0].Muted
    && history[1].Source == "微信" && history[1].Text == "旧消息");
var historyPath = Path.Combine(AppContext.BaseDirectory, "carddesk-msgtest-" + Guid.NewGuid().ToString("N") + ".json");
MessageStore.Save(historyPath, history);
var reloaded = MessageStore.Load(historyPath);
Check("MSG-02 history round-trips through disk including muted flag",
    reloaded.Count == 2 && reloaded[0].Text == "新消息" && reloaded[0].Muted && !reloaded[1].Muted);
Check("MSG-03 history cap is enforced",
    MessageStore.Normalize(Enumerable.Range(0, 260).Select(i => new DeskMessage
        { Time = msgNow.AddSeconds(i), Source = "s", Text = "m" + i })).Count == MessageStore.MaxMessages);
File.WriteAllText(historyPath, "{ this is not json");
Check("MSG-04 corrupt history falls back to empty", MessageStore.Load(historyPath).Count == 0);
if (File.Exists(historyPath)) File.Delete(historyPath);
Check("MSG-05 mute matching is case-insensitive, trimmed and supports prefix wildcard",
    MessageStore.IsMuted(new[] { " WeChat ", "qq*" }, "wechat")
    && MessageStore.IsMuted(new[] { "qq*" }, "QQ")
    && !MessageStore.IsMuted(new[] { "微信" }, "QQ"));
var muteSettings = new DeskSettings { MutedMessageSources = new List<string> { " 微信 ", "微信", "QQ*", "" } };
muteSettings.Normalize();
var muteClone = muteSettings.Clone();
muteClone.MutedMessageSources.Add("other");
Check("MSG-06 settings normalize and deep-copy muted sources",
    muteSettings.MutedMessageSources.SequenceEqual(new[] { "微信", "qq*" })
    && muteSettings.MutedMessageSources.Count == 2);

// Milestone 4: desktop-pet asset providers (custom directory first, fallback chain).
var providerTempRoot = Path.Combine(AppContext.BaseDirectory, "petprov-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(providerTempRoot);
var goodAssets = Path.Combine(providerTempRoot, "good-assets");
Directory.CreateDirectory(goodAssets);
File.WriteAllText(Path.Combine(goodAssets, "idle.png"), "dummy");
var emptyDir = Path.Combine(providerTempRoot, "empty");
Directory.CreateDirectory(emptyDir);
var goodPeeks = Path.Combine(providerTempRoot, "good-peeks");
Directory.CreateDirectory(goodPeeks);
File.WriteAllText(Path.Combine(goodPeeks, "left.png"), "dummy");
var assetRoots = PetProviders.BuildAssetRoots("  " + goodAssets + "  ", @"C:\dsh-root", @"C:\bundled-root");
Check("PETPROV-01 asset roots put custom directory first and keep fallback chain",
    assetRoots.Count == 3 && assetRoots[0].Directory == goodAssets && assetRoots[0].Label == PetProviders.CustomLabel
    && assetRoots[1].Directory == @"C:\dsh-root" && assetRoots[1].Label == PetProviders.DshLabel
    && assetRoots[2].Label == PetProviders.BundledLabel);
Check("PETPROV-02 asset root requires a directory with idle.png",
    PetProviders.IsUsableAssetRoot(goodAssets) && !PetProviders.IsUsableAssetRoot(emptyDir)
    && !PetProviders.IsUsableAssetRoot(Path.Combine(providerTempRoot, "missing")));
var peekRoots = PetProviders.BuildPeekRoots(goodPeeks, @"C:\bundled-clean", @"C:\downloads-pet");
Check("PETPROV-03 configured peek directory replaces the default chain",
    peekRoots.Count == 1 && peekRoots[0] == goodPeeks
    && PetProviders.BuildPeekRoots(" ", @"C:\bundled-clean", @"C:\downloads-pet")
        .SequenceEqual(new[] { @"C:\bundled-clean", @"C:\downloads-pet" }));
Check("PETPROV-04 peek root requires at least one side image",
    PetProviders.IsUsablePeekRoot(goodPeeks) && !PetProviders.IsUsablePeekRoot(emptyDir));
var petProviderSettings = new DeskSettings
{
    PetAssetDirectory = "  " + goodAssets + " ",
    PetPeekDirectory = "  " + goodPeeks + " ",
};
petProviderSettings.Normalize();
var petProviderClone = petProviderSettings.Clone();
petProviderClone.PetAssetDirectory = "changed";
Check("PETPROV-05 settings trim and deep-copy pet provider directories",
    petProviderSettings.PetAssetDirectory == goodAssets && petProviderSettings.PetPeekDirectory == goodPeeks
    && petProviderClone.PetAssetDirectory == "changed");
try { Directory.Delete(providerTempRoot, recursive: true); } catch { }

// Milestone 4: custom scenario modes.
var customSettings = new DeskSettings
{
    CurrentMode = "custom-abc",
    Cards = new List<CardConfig>
    {
        new() { Id = "a", AppKey = "dsh", BoundApps = new List<string> { "dsh" } },
        new() { Id = "b", AppKey = "edge", BoundApps = new List<string> { "edge" } },
        new() { Id = "c", AppKey = "notepad", BoundApps = new List<string> { "notepad" } },
    },
    CustomModes = new List<CustomScenarioMode>
    {
        new() { Id = "custom-abc", Label = " 直播 ", AppKeys = new List<string> { "DSH", "edge", "notepad" } },
    },
};
customSettings.Normalize();
Check("CUSTMODE-01 settings normalize custom mode and keep matching CurrentMode",
    customSettings.CustomModes.Count == 1
    && customSettings.CustomModes[0].Id == "custom-abc"
    && customSettings.CustomModes[0].Label == "直播"
    && customSettings.CustomModes[0].AppKeys.SequenceEqual(new[] { "dsh", "edge", "notepad" })
    && customSettings.CurrentMode == "custom-abc");
customSettings.Cards[2].SetSingleApp("code");
customSettings.Normalize();
Check("CUSTMODE-02 CurrentMode falls back to custom when cards no longer match", customSettings.CurrentMode == "custom");
customSettings.Cards[2].SetSingleApp("notepad");
customSettings.CurrentMode = "custom-abc";
customSettings.Normalize();
Check("CUSTMODE-03 matching custom mode is recognized again", customSettings.CurrentMode == "custom-abc");
var clonedCustom = customSettings.Clone();
clonedCustom.CustomModes[0].Label = "changed";
clonedCustom.CustomModes[0].AppKeys.Add("other");
Check("CUSTMODE-04 settings clone deep-copies custom modes",
    customSettings.CustomModes[0].Label == "直播" && customSettings.CustomModes[0].AppKeys.Count == 3);
var normalizedModes = CustomScenarioModes.Normalize(new[]
{
    new CustomScenarioMode { Id = "default", Label = "保留字", AppKeys = new List<string> { "DSH", "code", "terminal" } },
    new CustomScenarioMode { Id = "bad-id!", Label = "重复应用", AppKeys = new List<string> { "dsh", "dsh", "edge" } },
    new CustomScenarioMode { Id = "custom-y", Label = "一二三四五六七八", AppKeys = new List<string> { "dsh", "edge", "notepad" } },
    new CustomScenarioMode { Id = "custom-z", Label = "第三个", AppKeys = new List<string> { "dsh", "edge", "clash" } },
});
Check("CUSTMODE-05 normalization regenerates reserved ids, drops invalid modes, truncates labels and caps count",
    normalizedModes.Count == 2
    && normalizedModes[0].Id != "default" && normalizedModes[0].Id.StartsWith("custom-", StringComparison.Ordinal)
    && normalizedModes[0].Label == "保留字"
    && normalizedModes[0].AppKeys.SequenceEqual(new[] { "dsh", "code", "terminal" })
    && normalizedModes[1].Id == "custom-y" && normalizedModes[1].Label == "一二三四五六",
    string.Join(" | ", normalizedModes.Select(mode => mode.Id + ":" + mode.Label + ":" + string.Join("/", mode.AppKeys))));
var resolvedModes = CustomScenarioModes.Resolve(normalizedModes);
Check("CUSTMODE-06 resolved modes expose three targets and register after built-ins",
    resolvedModes.Count == 2 && resolvedModes.All(mode => mode.Targets.Length == 3));
ScenarioModes.SetCustomModes(resolvedModes);
Check("CUSTMODE-07 registry exposes three built-ins plus customs and resets cleanly",
    ScenarioModes.All.Length == 5
    && ScenarioModes.Get("default").Label == "常规"
    && ScenarioModes.Get(normalizedModes[0].Id).Label == "保留字"
    && ScenarioModes.Get(normalizedModes[1].Id).Targets.Select(target => target.Key)
        .SequenceEqual(new[] { "dsh", "edge", "notepad" }));
ScenarioModes.SetCustomModes(Array.Empty<ScenarioMode>());
Check("CUSTMODE-08 clearing customs restores the built-in rail", ScenarioModes.All.Length == 3);

// Milestone 4: DSH session log parsing from raw UTF-8 lines.
var dshLines = Encoding.UTF8.GetBytes(
    "\uFEFF{\"type\":\"session\",\"cwd\":\"C:\\\\work\",\"id\":\"sess-1\"}\r\n"
    + "{\"type\":\"turn/start\",\"seq\":1}\n"
    + "not json at all\n"
    + "{\"seq\":2}\n"
    + "{\"type\":\"assistant/message\",\"seq\":3,\"data\":{\"usage\":{\"totalTokens\":120,\"inputTokens\":100,\"outputTokens\":20,\"cacheReadTokens\":80}}}\n"
    + "{\"type\":\"assistant/message\",\"seq\":4,\"data\":{\"usage\":{\"totalTokens\":30,\"inputTokens\":25,\"outputTokens\":5,\"cacheReadTokens\":10}}}\n");
var dshWorking = DshMetricsService.ParseJsonl(dshLines);
Check("DSH-01 parses session/usage and reports working during an open turn",
    dshWorking.AgentStatus == "工作中" && dshWorking.Workspace == "C:\\work" && dshWorking.SessionId == "sess-1"
    && dshWorking.TotalTokens == 150 && dshWorking.InputTokens == 125 && dshWorking.OutputTokens == 25
    && dshWorking.CacheReadTokens == 90 && dshWorking.AssistantMessages == 2,
    $"{dshWorking.AgentStatus} tokens={dshWorking.TotalTokens} msgs={dshWorking.AssistantMessages} ws={dshWorking.Workspace}");
var dshApproval = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"turn/start\",\"seq\":1}\n{\"type\":\"approval/asked\",\"seq\":2}\n"));
Check("DSH-02 reports waiting approval", dshApproval.AgentStatus == "等待授权");
var dshIdle = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"turn/start\",\"seq\":1}\n{\"type\":\"turn/end\",\"seq\":2}\n"
    + "{\"type\":\"approval/asked\",\"seq\":3}\n{\"type\":\"approval/decided\",\"seq\":4}\n"));
Check("DSH-03 reports idle after turn end and skips lines without type/seq", dshIdle.AgentStatus == "待命" && dshIdle.TotalTokens == 0);
var dshEmpty = DshMetricsService.ParseJsonl(Array.Empty<byte>());
Check("DSH-04 empty log is idle with zero usage", dshEmpty.AgentStatus == "待命" && dshEmpty.TotalTokens == 0);
var dshOrderShuffled = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"data\":{\"usage\":{\"cacheReadTokens\":7,\"outputTokens\":2,\"inputTokens\":3,\"totalTokens\":5}},\"seq\":9,\"type\":\"assistant/message\"}\n"
    + "{\"id\":\"sess-shuffled\",\"cwd\":\"C:\\\\shuffled\",\"type\":\"session\"}\r\n"
    + "{\"seq\":1,\"type\":\"turn/start\"}\n"));
Check("DSH-05 parses fields regardless of order (usage before type, id before cwd, usage keys shuffled)",
    dshOrderShuffled.AgentStatus == "工作中" && dshOrderShuffled.Workspace == "C:\\shuffled"
    && dshOrderShuffled.SessionId == "sess-shuffled" && dshOrderShuffled.AssistantMessages == 1
    && dshOrderShuffled.TotalTokens == 5 && dshOrderShuffled.InputTokens == 3
    && dshOrderShuffled.OutputTokens == 2 && dshOrderShuffled.CacheReadTokens == 7,
    $"{dshOrderShuffled.AgentStatus} tokens={dshOrderShuffled.TotalTokens} msgs={dshOrderShuffled.AssistantMessages} ws={dshOrderShuffled.Workspace} id={dshOrderShuffled.SessionId}");
var dshBadLineRecovered = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"turn/start\",\"seq\":1}\n"
    + "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":50,\n"
    + "{\"type\":\"assistant/message\",\"seq\":2,\"data\":{\"usage\":{\"totalTokens\":10,\"inputTokens\":6,\"outputTokens\":4,\"cacheReadTokens\":8}}}\n"
    + "{\"type\":\"assistant/message\",\"seq\":3} trailing junk\n"
    + "{\"type\":\"assistant/message\",\"seq\":4,\"data\":{\"usage\":\"nope\"}}\n"
    + "{\"type\":\"assistant/message\",\"seq\":5,\"data\":{\"usage\":{\"totalTokens\":5}}}\n"));
Check("DSH-06 skips truncated and trailing-junk lines and recovers on later lines",
    dshBadLineRecovered.AgentStatus == "工作中" && dshBadLineRecovered.AssistantMessages == 3
    && dshBadLineRecovered.TotalTokens == 15 && dshBadLineRecovered.InputTokens == 6
    && dshBadLineRecovered.OutputTokens == 4 && dshBadLineRecovered.CacheReadTokens == 8,
    $"{dshBadLineRecovered.AgentStatus} tokens={dshBadLineRecovered.TotalTokens} msgs={dshBadLineRecovered.AssistantMessages}");
var dshCrlfBomBytes = Encoding.UTF8.GetBytes(
    "\uFEFF{\"type\":\"session\",\"cwd\":\"C:\\\\crlf\",\"id\":\"sess-crlf\"}\r\n\r\n"
    + "{\"type\":\"turn/start\",\"seq\":1}\r\n"
    + "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":9}}}\r\n"
    + "{\"type\":\"turn/end\",\"seq\":2}");
var dshCrlfBom = DshMetricsService.ParseJsonl(dshCrlfBomBytes.AsSpan());
Check("DSH-07 span overload handles BOM, CRLF, blank lines and a final line without newline",
    dshCrlfBom.AgentStatus == "待命" && dshCrlfBom.Workspace == "C:\\crlf" && dshCrlfBom.SessionId == "sess-crlf"
    && dshCrlfBom.TotalTokens == 9 && dshCrlfBom.AssistantMessages == 1,
    $"{dshCrlfBom.AgentStatus} tokens={dshCrlfBom.TotalTokens} ws={dshCrlfBom.Workspace} id={dshCrlfBom.SessionId}");
var dshUsageSums = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":10,\"inputTokens\":4,\"outputTokens\":6,\"cacheReadTokens\":1}}}\n"
    + "{\"type\":\"assistant/message\"}\n"
    + "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":20,\"inputTokens\":9}}}\n"
    + "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":\"bad\",\"inputTokens\":3}}}\n"
    + "{\"type\":\"turn/start\",\"seq\":1,\"data\":{\"usage\":{\"totalTokens\":1000}}}\n"
    + "{\"type\":\"user/message\",\"data\":{\"usage\":{\"totalTokens\":500}}}\n"));
Check("DSH-08 sums usage only for assistant messages and treats missing or non-numeric fields as zero",
    dshUsageSums.AssistantMessages == 4 && dshUsageSums.TotalTokens == 30 && dshUsageSums.InputTokens == 16
    && dshUsageSums.OutputTokens == 6 && dshUsageSums.CacheReadTokens == 1 && dshUsageSums.AgentStatus == "工作中",
    $"{dshUsageSums.AgentStatus} tokens={dshUsageSums.TotalTokens} in={dshUsageSums.InputTokens} out={dshUsageSums.OutputTokens} cache={dshUsageSums.CacheReadTokens} msgs={dshUsageSums.AssistantMessages}");
var dshTurnOnly = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes("{\"type\":\"turn/start\",\"seq\":5}\n"));
var dshApprovalDecided = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"turn/start\",\"seq\":1}\n{\"type\":\"approval/asked\",\"seq\":2}\n{\"type\":\"approval/decided\",\"seq\":3}\n"));
var dshStaleApproval = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"type\":\"turn/start\",\"seq\":1}\n{\"type\":\"turn/end\",\"seq\":2}\n{\"type\":\"approval/asked\",\"seq\":3}\n"));
Check("DSH-09 tracks turn and approval seq transitions across asked/decided/end",
    dshTurnOnly.AgentStatus == "工作中" && dshApproval.AgentStatus == "等待授权"
    && dshApprovalDecided.AgentStatus == "工作中" && dshStaleApproval.AgentStatus == "待命",
    $"{dshTurnOnly.AgentStatus}/{dshApproval.AgentStatus}/{dshApprovalDecided.AgentStatus}/{dshStaleApproval.AgentStatus}");
var dshNested = DshMetricsService.ParseJsonl(Encoding.UTF8.GetBytes(
    "{\"meta\":{\"type\":\"turn/start\",\"seq\":99,\"inner\":{\"a\":[1,2,{\"b\":\"}\"}]}},\"type\":\"assistant/message\",\"seq\":2,"
    + "\"data\":{\"meta\":{\"usage\":{\"totalTokens\":999}},\"usage\":{\"totalTokens\":12,\"inputTokens\":7,\"outputTokens\":5,\"cacheReadTokens\":3},\"tail\":[true,null]}}\n"
    + "{\"type\":\"assistant/message\",\"data\":{\"usage\":{\"totalTokens\":8,\"totalTokens\":9}}}\n"));
Check("DSH-10 ignores nested lookalike fields and keeps the last duplicate property",
    dshNested.AgentStatus == "待命" && dshNested.AssistantMessages == 2
    && dshNested.TotalTokens == 21 && dshNested.InputTokens == 7
    && dshNested.OutputTokens == 5 && dshNested.CacheReadTokens == 3,
    $"{dshNested.AgentStatus} tokens={dshNested.TotalTokens} in={dshNested.InputTokens} out={dshNested.OutputTokens} cache={dshNested.CacheReadTokens} msgs={dshNested.AssistantMessages}");

// Milestone 5 audit: CardDesk must never appear in its own app catalog or pickers.
Check("SELF-01 installed-app filter drops CardDesk/车机桌面 shortcuts and exe-path identities",
    AppCatalog.IsSelfApp(new InstalledAppInfo
    {
        Name = "CardDesk",
        AppId = @"C:\Users\demo\AppData\Local\Programs\CardDesk\CardDesk.exe",
        ShortcutPath = @"C:\Users\demo\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\CardDesk.lnk",
    })
    && AppCatalog.IsSelfApp(new InstalledAppInfo { Name = "车机桌面", AppId = "some-id" })
    && AppCatalog.IsSelfApp(new InstalledAppInfo { Name = "Renamed", AppId = @"C:\Programs\CardDesk\CardDesk.exe" })
    && !AppCatalog.IsSelfApp(new InstalledAppInfo { Name = "Notepad", AppId = @"C:\Windows\System32\notepad.exe" }));
Check("SELF-02 target filter and app lookup refuse CardDesk aliases",
    AppCatalog.IsSelfTarget(new ModeTarget("carddesk-any", "CardDesk", Array.Empty<string>(), "", null, false, IconKind.App))
    && AppCatalog.IsSelfTarget(new ModeTarget("any", "车机桌面", Array.Empty<string>(), "", null, false, IconKind.App))
    && !AppCatalog.IsSelfTarget(new ModeTarget("notepad", "草稿", new[] { "notepad" }, "", null, false, IconKind.Pen))
    && AppCatalog.Get("carddesk") is null
    && AppCatalog.Get("CardDesk") is null);

// Configurable global hotkeys.
Check("HOTKEY-01 catalog defaults are unique and parse to canonical gestures",
    HotkeyCatalog.All.Length == 11
    && HotkeyCatalog.All.Select(action => action.DefaultGesture).Distinct(StringComparer.OrdinalIgnoreCase).Count() == HotkeyCatalog.All.Length
    && HotkeyCatalog.All.All(action => HotkeyGesture.TryParse(action.DefaultGesture, out var parsedDefault, out _)
        && parsedDefault is not null && parsedDefault.Canonical == action.DefaultGesture));
Check("HOTKEY-02 parsing is case/space tolerant and canonicalizes modifier order",
    HotkeyGesture.TryParse(" alt + ctrl + left ", out var parsedLeft, out _)
    && parsedLeft is not null
    && parsedLeft.Canonical == "Ctrl+Alt+Left"
    && parsedLeft.Modifiers == (HotkeyGesture.ModControl | HotkeyGesture.ModAlt)
    && parsedLeft.VirtualKey == 0x25);
Check("HOTKEY-03 parser rejects unsafe or unsupported combos",
    !HotkeyGesture.TryParse("A", out _, out _)
    && !HotkeyGesture.TryParse("Shift+A", out _, out _)
    && !HotkeyGesture.TryParse("Ctrl+Alt+Win+Left", out _, out _)
    && !HotkeyGesture.TryParse("Ctrl+Alt+NoSuchKey", out _, out _)
    && !HotkeyGesture.TryParse("Ctrl+Ctrl+A", out _, out _));
var hotkeyMap = HotkeyCatalog.NormalizeMap(new Dictionary<string, string>
{
    ["card:prev"] = "ctrl+alt+right",
    ["card:next"] = " right + alt + ctrl ",
    ["switchapp"] = "",
    ["reset"] = "Shift+R",
    ["settings"] = "alt+ctrl+s",
    ["unknown:key"] = "Ctrl+Alt+K",
});
Check("HOTKEY-04 normalize fills defaults, canonicalizes, preserves disabled, disables invalid/duplicate and drops unknown",
    hotkeyMap["card:prev"] == "Ctrl+Alt+Right" && hotkeyMap["card:next"] == ""
    && hotkeyMap["switchapp"] == "" && hotkeyMap["reset"] == "" && hotkeyMap["settings"] == "Ctrl+Alt+S"
    && hotkeyMap["exit"] == "Ctrl+Alt+Q" && hotkeyMap["mode:default"] == "Ctrl+Alt+1"
    && !hotkeyMap.ContainsKey("unknown:key"));
var hotkeySettings = new DeskSettings();
hotkeySettings.Hotkeys["card:next"] = "alt+ctrl+right";
hotkeySettings.Normalize();
var hotkeyClone = hotkeySettings.Clone();
hotkeyClone.Hotkeys["card:next"] = "Ctrl+Alt+Down";
Check("HOTKEY-05 settings normalize and deep-copy hotkey bindings",
    hotkeySettings.Hotkeys["card:next"] == "Ctrl+Alt+Right" && hotkeyClone.Hotkeys["card:next"] == "Ctrl+Alt+Down"
    && new DeskSettings().Hotkeys["exit"] == "Ctrl+Alt+Q");
Check("HOTKEY-06 TryFormat formats supported keys and rejects missing Ctrl/Alt or unknown keys",
    HotkeyGesture.TryFormat(true, true, false, 0x25, out var formatted, out _) && formatted?.Canonical == "Ctrl+Alt+Left"
    && !HotkeyGesture.TryFormat(false, false, true, 0x41, out _, out _)
    && !HotkeyGesture.TryFormat(true, false, false, 0xFF, out _, out _));

// App-switch wait policy: only apps launched by the current pass may delay it.
Check("APPLY-01 no launches means no wait even when other cards have missing windows",
    LaunchWaitPolicy.PendingLaunches(Array.Empty<int>(), new[] { IntPtr.Zero, IntPtr.Zero }).Length == 0);
Check("APPLY-02 only unresolved launched slots are waited for",
    LaunchWaitPolicy.PendingLaunches(new[] { 4 }, new[] { IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero })
        .SequenceEqual(new[] { 4 }));
Check("APPLY-03 a resolved launch clears the wait while unrelated cards stay missing",
    LaunchWaitPolicy.PendingLaunches(new[] { 1 }, new[] { IntPtr.Zero, new IntPtr(0x1234), IntPtr.Zero }).Length == 0);
Check("APPLY-04 invalid and duplicate slots are ignored and pending slots are ordered",
    LaunchWaitPolicy.PendingLaunches(new[] { 3, -1, 9, 1, 3 }, new[] { IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero })
        .SequenceEqual(new[] { 1, 3 }));

// Moving a bound application between cards.
CardConfig MoveCard(string top, params string[] bound) => new() { AppKey = top, BoundApps = bound.ToList() };
var moveCards = new List<CardConfig> { MoveCard("a", "a", "b"), MoveCard("c", "c"), MoveCard("", Array.Empty<string>()) };
var move1 = CardAppMovePolicy.Move(moveCards, 0, "b", 1);
Check("MOVE-01 moving a non-active app keeps the source top and activates the destination",
    move1.Moved && move1.SourceTop == "a" && move1.DestinationTop == "b"
    && moveCards[0].AppKey == "a" && moveCards[0].BoundApps.SequenceEqual(new[] { "a" })
    && moveCards[1].AppKey == "b" && moveCards[1].BoundApps.SequenceEqual(new[] { "c", "b" }));
var moveTopCards = new List<CardConfig> { MoveCard("b", "a", "b"), MoveCard("", Array.Empty<string>()) };
var move2 = CardAppMovePolicy.Move(moveTopCards, 0, "b", 1);
Check("MOVE-02 moving the active app falls back to the last remaining bound app",
    move2.Moved && moveTopCards[0].AppKey == "a" && moveTopCards[0].BoundApps.SequenceEqual(new[] { "a" })
    && moveTopCards[1].AppKey == "b" && moveTopCards[1].BoundApps.SequenceEqual(new[] { "b" }));
var moveFullCards = new List<CardConfig> { MoveCard("a", "a", "b"), MoveCard("x", "x", "y", "z") };
var move3 = CardAppMovePolicy.Move(moveFullCards, 0, "b", 1);
Check("MOVE-03 a full destination rejects the move atomically",
    !move3.Moved && move3.Message.Contains("已满")
    && moveFullCards[0].AppKey == "a" && moveFullCards[0].BoundApps.SequenceEqual(new[] { "a", "b" })
    && moveFullCards[1].AppKey == "x" && moveFullCards[1].BoundApps.SequenceEqual(new[] { "x", "y", "z" }));
var moveInvalidCards = new List<CardConfig> { MoveCard("a", "a"), MoveCard("", Array.Empty<string>()) };
var moveSame = CardAppMovePolicy.Move(moveInvalidCards, 0, "a", 0);
var moveMissing = CardAppMovePolicy.Move(moveInvalidCards, 0, "nope", 1);
var moveBadTarget = CardAppMovePolicy.Move(moveInvalidCards, 0, "a", 2);
Check("MOVE-04 same-card, missing-app and invalid-target moves are rejected without mutation",
    !moveSame.Moved && !moveMissing.Moved && !moveBadTarget.Moved
    && moveInvalidCards[0].AppKey == "a" && moveInvalidCards[0].BoundApps.SequenceEqual(new[] { "a" })
    && moveInvalidCards[1].AppKey == "" && moveInvalidCards[1].BoundApps.Count == 0);
var movePetCards = new List<CardConfig> { MoveCard("desktop-pet", "desktop-pet", "a"), MoveCard("", Array.Empty<string>()) };
var movePet = CardAppMovePolicy.Move(movePetCards, 0, "desktop-pet", 1);
Check("MOVE-05 the resident desktop pet stays pinned to its centre card",
    !movePet.Moved && movePet.Message.Contains("桌宠")
    && movePetCards[0].BoundApps.SequenceEqual(new[] { "desktop-pet", "a" }) && movePetCards[1].BoundApps.Count == 0);
var moveLastCards = new List<CardConfig> { MoveCard("a", "a"), MoveCard("", Array.Empty<string>()) };
var moveLast = CardAppMovePolicy.Move(moveLastCards, 0, "a", 1);
var movedLastEmptiedSource = moveLastCards[0].AppKey == "" && moveLastCards[0].BoundApps.Count == 0
    && moveLastCards[1].AppKey == "a";
var moveEmptySource = CardAppMovePolicy.Move(moveLastCards, 1, "a", 0);
Check("MOVE-06 moving the last app empties the source and can move back",
    moveLast.Moved && movedLastEmptiedSource && moveEmptySource.Moved
    && moveLastCards[0].AppKey == "a" && moveLastCards[1].AppKey == "");
var moveDupCards = new List<CardConfig> { MoveCard("a", "a", "b"), MoveCard("a", "a", "x", "y") };
var moveDup = CardAppMovePolicy.Move(moveDupCards, 0, "a", 1);
Check("MOVE-07 a duplicate binding repairs ownership into the full destination without overflow",
    moveDup.Moved && moveDupCards[0].BoundApps.SequenceEqual(new[] { "b" }) && moveDupCards[0].AppKey == "b"
    && moveDupCards[1].BoundApps.SequenceEqual(new[] { "a", "x", "y" }) && moveDupCards[1].AppKey == "a");

// WeChat voice-call vs short message-sound classification.
var audioStart = new DateTime(2026, 12, 30, 19, 0, 0, DateTimeKind.Utc);
var shortDetector = new WeChatAudioDetector();
shortDetector.Advance(audioStart, true);
shortDetector.Advance(audioStart.AddMilliseconds(200), true);
shortDetector.Advance(audioStart.AddMilliseconds(300), false);
var shortEarly = shortDetector.Advance(audioStart.AddMilliseconds(850), false);
var shortResult = shortDetector.Advance(audioStart.AddMilliseconds(950), false);
Check("VOICE-01 a short WeChat sound is a message alert, not a voice call",
    shortEarly == WeChatAudioEvent.None && shortResult == WeChatAudioEvent.ShortAlert && !shortDetector.IsVoiceActive);
var voiceDetector = new WeChatAudioDetector();
voiceDetector.LegacyDurationOnly = true;
voiceDetector.VoiceThresholdMs = 2500;
var voiceStarted = WeChatAudioEvent.None;
var shortDuringVoice = WeChatAudioEvent.None;
for (var i = 0; i <= 25; i++)
{
    var evt = voiceDetector.Advance(audioStart.AddMilliseconds(i * 100), true);
    if (evt == WeChatAudioEvent.VoiceStarted) voiceStarted = evt;
    if (evt == WeChatAudioEvent.ShortAlert) shortDuringVoice = evt;
}
var voiceStillActive = voiceDetector.Advance(audioStart.AddMilliseconds(2600), false);
var voiceBeforeGrace = voiceDetector.Advance(audioStart.AddMilliseconds(5400), false);
var voiceEnded = voiceDetector.Advance(audioStart.AddMilliseconds(5500), false);
Check("VOICE-02 sustained WeChat audio becomes voice and ends after the long idle grace",
    voiceStarted == WeChatAudioEvent.VoiceStarted && shortDuringVoice == WeChatAudioEvent.None
    && voiceDetector is not null && voiceStillActive == WeChatAudioEvent.None
    && voiceBeforeGrace == WeChatAudioEvent.None && voiceEnded == WeChatAudioEvent.VoiceEnded
    && !voiceDetector.IsVoiceActive);
var gapDetector = new WeChatAudioDetector();
gapDetector.LegacyDurationOnly = true;
gapDetector.VoiceThresholdMs = 2500;
var gapEvents = new List<WeChatAudioEvent>();
foreach (var ms in new[] { 0, 100, 250, 500, 750, 1000, 1250, 1500, 1750, 2000, 2250, 2500 })
{
    gapEvents.Add(gapDetector.Advance(audioStart.AddMilliseconds(ms), true));
}
Check("VOICE-03 tiny polling gaps do not restart the voice threshold",
    gapEvents.Contains(WeChatAudioEvent.VoiceStarted) && !gapEvents.Contains(WeChatAudioEvent.ShortAlert));
var resetDetector = new WeChatAudioDetector();
resetDetector.Advance(audioStart, true);
for (var i = 1; i <= 25; i++) resetDetector.Advance(audioStart.AddMilliseconds(i * 100), true);
resetDetector.Reset();
Check("VOICE-04 reset clears an active voice episode without a stale end event",
    !resetDetector.IsVoiceActive && !resetDetector.HasEpisode
    && resetDetector.Advance(audioStart.AddMilliseconds(6000), false) == WeChatAudioEvent.None);

// 频谱分析：合成 16 kHz 单声道帧，验证三分频、指纹与动态门限。
float[] MakeTone(double hz, double amplitude = 0.5)
{
    var buffer = new float[4096];
    for (var i = 0; i < buffer.Length; i++)
    {
        buffer[i] = (float)(amplitude * Math.Sin(2.0 * Math.PI * hz * i / 16000.0));
    }
    return buffer;
}
float[] Mix(params float[][] parts)
{
    var buffer = new float[4096];
    foreach (var part in parts)
    {
        for (var i = 0; i < buffer.Length; i++) buffer[i] += part[i];
    }
    return buffer;
}
var lowOnly = WeChatAudioSpectrum.AnalyzeFrame(MakeTone(180), 16000);
var midOnly = WeChatAudioSpectrum.AnalyzeFrame(MakeTone(1000), 16000);
var highOnly = WeChatAudioSpectrum.AnalyzeFrame(MakeTone(6000), 16000);
Check("SPECTRUM-01 三分频把 180 Hz / 1000 Hz / 6000 Hz 分别归到低 / 中 / 高频",
    lowOnly.LowEnergy > lowOnly.MidEnergy * 5 && lowOnly.LowEnergy > lowOnly.HighEnergy * 20
    && midOnly.MidEnergy > midOnly.LowEnergy * 5 && midOnly.MidEnergy > midOnly.HighEnergy * 5
    && highOnly.HighEnergy > highOnly.LowEnergy * 20 && highOnly.HighEnergy > highOnly.MidEnergy * 5);
var broadbandFrame = WeChatAudioSpectrum.AnalyzeFrame(Mix(MakeTone(120), MakeTone(1000), MakeTone(6000)), 16000);
var broadbandRatio = (broadbandFrame.LowEnergy + broadbandFrame.HighEnergy) / broadbandFrame.TotalEnergy;
Check("SPECTRUM-02 低+中+高混合信号表现为宽带候选", broadbandRatio >= 0.35f
    && broadbandFrame.LowEnergy > 1e-4f && broadbandFrame.HighEnergy > 1e-4f);
var sameFingerprintScore = new WeChatFingerprint(lowOnly.Fingerprint).Score(midOnly.Fingerprint);
Check("SPECTRUM-03 不同频率的提示音指纹余弦相似度低于同音", sameFingerprintScore < 0.75);
var sameTone = new WeChatFingerprint(lowOnly.Fingerprint).Score(MakeTone(180).Length > 0
    ? WeChatAudioSpectrum.AnalyzeFrame(MakeTone(180), 16000).Fingerprint : Array.Empty<int>());
Check("SPECTRUM-04 相同频率/幅度提示音指纹稳定匹配", sameTone > 0.95);

var fixedFingerprint = new WeChatFingerprint(WeChatAudioSpectrum.AnalyzeFrame(MakeTone(180), 16000).Fingerprint);
var fixedDetector = new WeChatAudioDetector();
var fixedFrame = WeChatAudioSpectrum.AnalyzeFrame(MakeTone(180), 16000);
var fixedEvent = fixedDetector.Advance(audioStart, true, fixedFrame, new[] { fixedFingerprint });
Check("VOICE-05 固定新消息提示音声纹命中后立即判为新消息，不进入通话",
    fixedEvent == WeChatAudioEvent.ShortAlert && fixedDetector.FixedNotificationAudio
    && !fixedDetector.IsVoiceActive);

var broadbandDetector = new WeChatAudioDetector();
var broadbandStarted = false;
var broadbandActiveAtStart = false;
var broadbandAtStill = false;
for (var ms = 0; ms <= 4600; ms += 100)
{
    var evt = broadbandDetector.Advance(audioStart.AddMilliseconds(ms), true, broadbandFrame);
    if (evt == WeChatAudioEvent.VoiceStarted) broadbandStarted = true;
    if (ms == 4500) broadbandActiveAtStart = broadbandDetector.IsVoiceActive;
}
Check("VOICE-06 持续宽带且有节奏候选超过宽带阈值后升级为语音提示",
    broadbandStarted && broadbandDetector.IsVoiceActive && broadbandDetector.LastDecision.Broadband);
var phonePanic = broadbandDetector.Advance(audioStart.AddMilliseconds(4700), false, broadbandFrame);
var phoneStillOpen = broadbandDetector.Advance(audioStart.AddMilliseconds(7400), false, broadbandFrame);
var phoneActiveAfterStill = broadbandDetector.IsVoiceActive;
var phoneEnded = broadbandDetector.Advance(audioStart.AddMilliseconds(8200), false, broadbandFrame);
Check("VOICE-07 语音中短静音不关闭，较长静音后才结束",
    broadbandActiveAtStart && phonePanic == WeChatAudioEvent.None && phoneActiveAfterStill
    && phoneStillOpen == WeChatAudioEvent.None
    && phoneEnded == WeChatAudioEvent.VoiceEnded && !broadbandDetector.IsVoiceActive);
var voiceOnlyFrame = WeChatAudioSpectrum.AnalyzeFrame(MakeTone(1000), 16000);
var voiceOnlyDetector = new WeChatAudioDetector();
var voiceOnlyStarted = false;
for (var ms = 0; ms <= 7000; ms += 100)
{
    if (voiceOnlyDetector.Advance(audioStart.AddMilliseconds(ms), true, voiceOnlyFrame) == WeChatAudioEvent.VoiceStarted)
    {
        voiceOnlyStarted = true;
    }
}
Check("VOICE-08 纯中频人声持续活跃但不符合宽带/节奏/指纹时不升级为通话", !voiceOnlyStarted
    && !voiceOnlyDetector.IsVoiceActive);
var silenceEnd = new WeChatAudioDetector();
for (var ms = 0; ms <= 4600; ms += 100) silenceEnd.Advance(audioStart.AddMilliseconds(ms), true, broadbandFrame);
Check("VOICE-09 主动会话结束可立即清除活动状态", silenceEnd.EndSession(audioStart.AddMilliseconds(4700))
    && !silenceEnd.IsVoiceActive && !silenceEnd.HasEpisode);

var foregroundSettings = new DeskSettings
{
    CurrentMode = "custom",
    Cards = new List<CardConfig>
    {
        new() { AppKey = "dsh", BoundApps = new List<string> { "dsh", "weixin" } },
        new() { AppKey = "msedge", BoundApps = new List<string> { "msedge", "desktop-pet" } },
        new() { AppKey = "explorer", BoundApps = new List<string> { "explorer" } },
        new() { AppKey = "dsh", BoundApps = new List<string> { "dsh", "notepad" } },
    }
};
var weixinCandidate = new WindowCandidate
{
    Handle = new IntPtr(101),
    ProcessId = 101,
    ProcessName = "Weixin",
    ImagePath = @"C:\Program Files\Tencent\Weixin\Weixin.exe",
    Title = "Weixin",
};
var weixinSlot = ForegroundCardSwitchPolicy.FindHomeSlot(foregroundSettings, weixinCandidate, out var weixinBound);
Check("FG-01 同卡非当前显示的微信窗口按绑定归到所属卡片",
    weixinSlot == 0 && weixinBound == "weixin",
    $"slot={weixinSlot} bound={weixinBound}");
var edgeCandidate = new WindowCandidate
{
    Handle = new IntPtr(102),
    ProcessId = 102,
    ProcessName = "msedge",
    ImagePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    Title = "CardDesk - Edge",
};
var edgeSlot = ForegroundCardSwitchPolicy.FindHomeSlot(foregroundSettings, edgeCandidate, out var edgeBound);
Check("FG-02 当前已显示的 Edge 窗口仍归到其绑定卡片",
    edgeSlot == 1 && edgeBound == "msedge",
    $"slot={edgeSlot} bound={edgeBound}");
var unknownCandidate = new WindowCandidate
{
    Handle = new IntPtr(103),
    ProcessId = 103,
    ProcessName = "calc",
    ImagePath = @"C:\Windows\System32\calc.exe",
    Title = "Calculator",
};
var unknownSlot = ForegroundCardSwitchPolicy.FindHomeSlot(foregroundSettings, unknownCandidate, out _);
Check("FG-03 未绑定的普通应用不会被误拉入卡片", unknownSlot == -1, $"slot={unknownSlot}");
var petCandidate = new WindowCandidate
{
    Handle = new IntPtr(104),
    ProcessId = 104,
    ProcessName = "desktop-pet",
    ImagePath = "",
    Title = "desktop-pet",
};
var petSlot = ForegroundCardSwitchPolicy.FindHomeSlot(foregroundSettings, petCandidate, out _);
Check("FG-04 本地桌宠没有前台窗口，不参与前台窗口归属", petSlot == -1, $"slot={petSlot}");
var pageTwoSettings = new DeskSettings
{
    CurrentMode = "custom",
    Cards = new List<CardConfig>
    {
        new() { AppKey = "dsh", BoundApps = new List<string> { "dsh" } },
        new() { AppKey = "msedge", BoundApps = new List<string> { "msedge" } },
        new() { AppKey = "explorer", BoundApps = new List<string> { "explorer" } },
        new() { AppKey = "dsh", BoundApps = new List<string> { "dsh", "weixin" } },
        new() { AppKey = "msedge", BoundApps = new List<string> { "msedge" } },
        new() { AppKey = "explorer", BoundApps = new List<string> { "explorer" } },
    }
};
var pageTwoSlot = ForegroundCardSwitchPolicy.FindHomeSlot(pageTwoSettings, weixinCandidate, out _);
Check("FG-05 绑定在其它屏幕的微信窗口归到第二屏对应卡片（索引 3）", pageTwoSlot == 3, $"slot={pageTwoSlot}");

Console.WriteLine($"RULE TESTS: {passed} passed, {failures.Count} failed");
if (failures.Count > 0) { Console.WriteLine("FAILED: " + string.Join(", ", failures)); return 1; }
return 0;

internal static class CardConfigTestExtensions
{
    public static CardConfig CloneFromTest(this CardConfig card)
    {
        var settings = new DeskSettings { CurrentMode = "custom", Cards = new List<CardConfig> { card } };
        return settings.Clone().Cards[0];
    }
}
