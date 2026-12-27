$ErrorActionPreference = 'Stop'
$exe = Join-Path $env:LOCALAPPDATA 'Programs\CardDesk\CardDesk.exe'
$dataDir = Join-Path $env:LOCALAPPDATA 'CardDesk'
$settingsPath = Join-Path $dataDir 'settings.json'
$logPath = Join-Path $dataDir 'carddesk.log'
$commandFile = Join-Path $dataDir 'command.txt'
$testWallpaper = Join-Path $PSScriptRoot 'test-wallpaper.png'
$script:failures = New-Object System.Collections.Generic.List[string]
$script:appProcessNames = @('DeepSeek Harness', 'msedge', 'clash-verge', 'Code', 'powershell', 'notepad')

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public sealed class WinInfo {
    public long Hwnd; public uint Pid; public string Title = ""; public string Class = "";
    public int Left, Top, Right, Bottom; public bool Visible; public bool Minimized; public long Style, ExStyle;
    public int Width { get { return Right - Left; } }
    public int Height { get { return Bottom - Top; } }
}
public static class WinProbe {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    public static WinInfo[] All() {
        var list = new List<WinInfo>();
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            var info = new WinInfo(); info.Hwnd = h.ToInt64(); info.Visible = IsWindowVisible(h); info.Minimized = IsIconic(h);
            var cls = new StringBuilder(256); var title = new StringBuilder(512);
            GetClassName(h, cls, cls.Capacity); GetWindowText(h, title, title.Capacity);
            info.Class = cls.ToString(); info.Title = title.ToString();
            RECT rect; if (GetWindowRect(h, out rect)) { info.Left = rect.Left; info.Top = rect.Top; info.Right = rect.Right; info.Bottom = rect.Bottom; }
            uint pid; GetWindowThreadProcessId(h, out pid); info.Pid = pid;
            info.Style = GetWindowLongPtr(h, -16).ToInt64(); info.ExStyle = GetWindowLongPtr(h, -20).ToInt64();
            list.Add(info); return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
}
'@

function Assert-True([string]$name, $condition, [string]$detail = '') {
    if ($condition) { Write-Host ("PASS {0}" -f $name) -ForegroundColor Green }
    else { Write-Host ("FAIL {0} {1}" -f $name, $detail) -ForegroundColor Red; $script:failures.Add($name) }
}
function Wait-Until([scriptblock]$block, [int]$timeoutMs = 10000, [int]$intervalMs = 250) {
    $deadline = (Get-Date).AddMilliseconds($timeoutMs)
    do { try { $r = & $block; if ($r) { return $r } } catch { }; Start-Sleep -Milliseconds $intervalMs } while ((Get-Date) -lt $deadline)
    return $null
}
function Send-Command([string]$command) {
    & $exe --command $command | Out-Null
    $deadline = (Get-Date).AddMilliseconds(6000)
    while ((Test-Path -LiteralPath $commandFile) -and ((Get-Date) -lt $deadline)) { Start-Sleep -Milliseconds 80 }
    Start-Sleep -Milliseconds 120
}
function Get-Settings { for ($attempt = 0; $attempt -lt 8; $attempt++) { try { return (Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { Start-Sleep -Milliseconds 80 } }; throw "Unable to read settings after retries" }
function Get-CardApps {
    $s = Get-Settings
    return @($s.Cards | ForEach-Object { if ($_.AppKey) { $_.AppKey } else { '_' } })
}
function Get-ShellTray { return ([WinProbe]::All() | Where-Object { $_.Class -eq 'Shell_TrayWnd' } | Select-Object -First 1) }
function Get-MainWindow {
    $p = Get-Process CardDesk -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $p) { return $null }
    $items = [WinProbe]::All() | Where-Object { $_.Pid -eq [uint32]$p.Id -and $_.Visible -and $_.Class -like 'HwndWrapper*' } | Sort-Object { $_.Width * $_.Height } -Descending
    return ($items | Select-Object -First 1)
}
function Get-TiledWindows {
    $processNames = @{}
    foreach ($p in Get-Process) { $processNames[[int]$p.Id] = $p.ProcessName }
    $items = [WinProbe]::All() | Where-Object {
        $_.Visible -and -not $_.Minimized -and $_.Class -notmatch 'WorkerW|Progman|Shell_TrayWnd|SysShadow|IME|Hidden|Cicero|Notification|MSCTFIME|ToolTip' -and
        $_.Title.Length -gt 0 -and
        (($_.Style -eq 2516582400L -or $_.Style -eq 2518679552L) `
            -or ($_.Class -eq 'ConsoleWindowClass' -and $_.Top -ge 50 -and $_.Top -le 130) `
            -or (($_.Style -band 0x00C00000) -eq 0x00C00000 -and $_.Width -ge 300 -and $_.Height -ge 200))
    }
    foreach ($w in $items) {
        $name = $processNames[[int]$w.Pid]
        if ($script:appProcessNames -notcontains $name) { continue }
        [pscustomobject]@{ Hwnd = $w.Hwnd; Pid = [int]$w.Pid; Process = $name; Width = $w.Width; Height = $w.Height; Left = $w.Left; Top = $w.Top }
    }
}
function Get-TiledProcesses { return @((Get-TiledWindows) | ForEach-Object { $_.Process } | Sort-Object) }
function Test-Tiled([string]$name, [string[]]$expected) {
    $actual = @(Get-TiledProcesses)
    $diff = Compare-Object ($expected | Sort-Object) ($actual | Sort-Object)
    Assert-True $name (-not $diff) ("expected=" + ($expected -join ',') + " actual=" + ($actual -join ','))
}
function Test-Cards([string]$name, [string[]]$expected) {
    $actual = @(Get-CardApps)
    Assert-True $name (($actual -join ',') -eq ($expected -join ',')) ("expected=" + ($expected -join ',') + " actual=" + ($actual -join ','))
}
function Test-Layout([string]$name, [string]$layout) {
    $s = Get-Settings
    Assert-True $name ($s.Layout -eq $layout) ("layout=" + $s.Layout)
}
function Test-Page([string]$name, [int]$page) {
    $s = Get-Settings
    Assert-True $name ([int]$s.CurrentPage -eq $page) ("page=" + $s.CurrentPage)
}

$before = @{}
foreach ($n in @('Code', 'notepad', 'powershell')) { $before[$n] = @(Get-Process -Name $n -ErrorAction SilentlyContinue | ForEach-Object { $_.Id }) }
$desk = Get-Process CardDesk -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $desk) { throw 'CardDesk is not running.' }

try {
    $tray = Get-ShellTray
    Assert-True 'taskbar-hidden' ($tray -and -not $tray.Visible)
    $main = Get-MainWindow
    Assert-True 'main-window-visible-nonlayered' ($main -and $main.Visible -and (($main.ExStyle -band 0x80000) -eq 0)) ("ex=0x" + $(if ($main) { '{0:X}' -f $main.ExStyle } else { 'none' }))
    Test-Cards 'start-cards' @('dsh', 'edge', 'clash')
    Test-Layout 'start-three-layout' 'three'
    Test-Tiled 'start-three-windows' @('DeepSeek Harness', 'msedge', 'clash-verge')

    # Click a card: first click fills the middle card area, second click enters full-screen detail.
    Send-Command 'clickcard:0'
    # WindowManager now expands the window rect by client insets so the app's client area fills the card body.
    $focused = Wait-Until { $w = @(Get-TiledWindows); return ($w.Count -eq 1 -and $w[0].Process -eq 'DeepSeek Harness' -and $w[0].Width -ge 1600) } 6000
    Assert-True 'card-click-focus-fills-middle' ($null -ne $focused) ("tiled=" + ((Get-TiledProcesses) -join ','))
    Send-Command 'clickcard:0'
    Send-Command 'detail:0'
    $detail = Wait-Until { $w = @(Get-TiledWindows | Where-Object { $_.Process -eq 'DeepSeek Harness' }); return ($w.Count -eq 1 -and $w[0].Width -ge 1650 -and $w[0].Height -ge 1000) } 6000
    Assert-True 'card-click-detail-full-screen' ($null -ne $detail) ("windows=" + ((Get-TiledWindows | ForEach-Object { $_.Process + ':' + $_.Width + 'x' + $_.Height }) -join ','))
    Send-Command 'return'
    $returned = Wait-Until { @(Get-TiledProcesses) -join ',' -eq 'clash-verge,DeepSeek Harness,msedge' } 6000
    Assert-True 'return-desktop-three-split' ($null -ne $returned) ("tiled=" + ((Get-TiledProcesses) -join ','))

    # Top layout cycle: three -> two -> one -> three.
    # Layouts center on the selected card; foreground-follow may have selected an app
    # after the previous detail return, so pin card 0 for this deterministic check.
    Send-Command 'selectcard:0'
    Send-Command 'cyclelayout'
    Test-Layout 'top-layout-cycle-two' 'two'
    $two = Wait-Until {
        $w = @(Get-TiledWindows)
        $dsh = @($w | Where-Object { $_.Process -eq 'DeepSeek Harness' -and $_.Width -ge 800 })
        return ($w.Count -eq 2 -and $dsh.Count -eq 1)
    } 6000
    Assert-True 'two-split-windows' ($null -ne $two) ("tiled=" + ((Get-TiledProcesses) -join ','))
    Send-Command 'cyclelayout'
    Test-Layout 'top-layout-cycle-one' 'one'
    $one = Wait-Until { $w = @(Get-TiledWindows); return ($w.Count -eq 1 -and $w[0].Process -eq 'DeepSeek Harness' -and $w[0].Width -ge 1600) } 6000
    Assert-True 'one-card-layout-has-card-width' ($null -ne $one) ("tiled=" + ((Get-TiledProcesses) -join ','))
    Send-Command 'cyclelayout'
    Test-Layout 'top-layout-cycle-three' 'three'
    $three = Wait-Until { @(Get-TiledProcesses).Count -eq 3 } 6000
    Assert-True 'three-split-restored' ($null -ne $three)

    # Use test apps for close/add. Closing the second card shifts third left and leaves slot 3 empty.
    Send-Command 'selectcard:1'
    Send-Command 'switchapp:notepad'
    $notepad = Wait-Until { @(Get-TiledProcesses) -contains 'notepad' } 10000
    Assert-True 'switch-card1-to-notepad' ($null -ne $notepad)
    Send-Command 'selectcard:2'
    Send-Command 'switchapp:code'
    $code = Wait-Until { @(Get-TiledProcesses) -contains 'Code' } 14000
    Assert-True 'switch-card2-to-code' ($null -ne $code)
    Test-Cards 'test-apps-before-close' @('dsh', 'notepad', 'code')

    Send-Command 'selectcard:1'
    Send-Command 'closecard'
    $closed = Wait-Until { @(Get-CardApps) -join ',' -eq 'dsh,code,_' } 6000
    Assert-True 'close-second-card-shifts-left-and-empties-third' ($null -ne $closed) ("cards=" + ((Get-CardApps) -join ','))
    $notepadGone = Wait-Until { $null -eq (Get-Process notepad -ErrorAction SilentlyContinue) } 8000
    Assert-True 'close-card-really-closes-app' ($null -ne $notepadGone)
    Test-Tiled 'after-close-windows' @('DeepSeek Harness', 'Code')

    Send-Command 'addcard:terminal'
    $filled = Wait-Until { @(Get-CardApps) -join ',' -eq 'dsh,code,terminal' } 6000
    Assert-True 'new-card-fills-empty-slot' ($null -ne $filled) ("cards=" + ((Get-CardApps) -join ','))
    $terminal = Wait-Until { @(Get-TiledProcesses) -contains 'powershell' -and @(Get-TiledProcesses).Count -eq 3 } 12000
    Assert-True 'terminal-created-in-third-slot' ($null -ne $terminal) ("tiled=" + ((Get-TiledProcesses) -join ','))

    Send-Command 'selectcard:1'
    Send-Command 'closecard'
    $closed2 = Wait-Until { @(Get-CardApps) -join ',' -eq 'dsh,terminal,_' } 6000
    Assert-True 'close-code-shifts-terminal-left' ($null -ne $closed2) ("cards=" + ((Get-CardApps) -join ','))
    $codeGone = Wait-Until { $null -eq (Get-Process Code -ErrorAction SilentlyContinue) } 8000
    Assert-True 'close-code-really-closes-app' ($null -ne $codeGone)
    Test-Tiled 'after-second-close-windows' @('DeepSeek Harness', 'powershell')

    # Rule 1: fewer than three occupied cards on the page => adding from any
    # context (including focus) creates a new card in the empty slot on THIS page.
    Send-Command 'focus:1'
    $focus2 = Wait-Until { $w = @(Get-TiledWindows); return ($w.Count -eq 1 -and $w[0].Process -eq 'powershell' -and [math]::Abs($w[0].Width - 1651) -le 3) } 6000
    Assert-True 'focus-terminal-before-new-page' ($null -ne $focus2) ("tiled=" + ((Get-TiledProcesses) -join ','))
    Send-Command 'addcard:notepad'
    $samePage = Wait-Until { $s = Get-Settings; return (@($s.Cards).Count -eq 3 -and [int]$s.CurrentPage -eq 0 -and @($s.Cards | ForEach-Object { if ($_.AppKey) { $_.AppKey } else { '_' } }) -join ',' -eq 'dsh,terminal,notepad') } 6000
    Assert-True 'rule1-add-from-focus-fills-new-card-same-page' ($null -ne $samePage) ("page=" + (Get-Settings).CurrentPage + " cards=" + ((Get-CardApps) -join ','))
    $gridReturned = Wait-Until { @(Get-TiledProcesses) -join ',' -eq 'DeepSeek Harness,notepad,powershell' } 8000
    Assert-True 'rule1-new-card-visible-in-three-grid-not-fullscreen' ($null -ne $gridReturned) ("tiled=" + ((Get-TiledProcesses) -join ','))
    Send-Command 'nextpage'
    Start-Sleep -Milliseconds 500
    Assert-True 'rule1-only-three-cards-no-second-screen-yet' (@((Get-Settings).Cards).Count -eq 3 -and [int](Get-Settings).CurrentPage -eq 0)

    # Restore default workspace and clean test apps.
    Send-Command 'mode:default'
    $restored = Wait-Until { $s = Get-Settings; return (@($s.Cards).Count -eq 3 -and [int]$s.CurrentPage -eq 0 -and @($s.Cards | ForEach-Object { $_.AppKey }) -join ',' -eq 'dsh,edge,clash') } 8000
    Assert-True 'mode-default-restores-desktop' ($null -ne $restored) ("cards=" + ((Get-CardApps) -join ',') + " page=" + (Get-Settings).CurrentPage)
    $restoredTiled = Wait-Until { @(Get-TiledProcesses) -join ',' -eq 'clash-verge,DeepSeek Harness,msedge' } 12000
    Assert-True 'default-three-windows-restored' ($null -ne $restoredTiled) ("tiled=" + ((Get-TiledProcesses) -join ','))

    # Wallpaper set and clear.
    Send-Command ("wallpaper:" + $testWallpaper)
    $wp = Wait-Until { (Get-Settings).WallpaperPath -eq $testWallpaper } 5000
    Assert-True 'wallpaper-set-saved' ($null -ne $wp) ("path=" + (Get-Settings).WallpaperPath)
    Send-Command 'wallpaper:'
    $wpc = Wait-Until { [string]::IsNullOrEmpty((Get-Settings).WallpaperPath) } 5000
    Assert-True 'wallpaper-clear-saved' ($null -ne $wpc)
    Test-Layout 'final-three-layout' 'three'
} catch {
    Assert-True 'layout-test-run' $false ("exception=" + $_.Exception.Message)
} finally {
    try { Send-Command 'mode:default'; Start-Sleep -Milliseconds 800 } catch { }
    foreach ($name in @('Code', 'notepad', 'powershell')) {
        foreach ($p in @(Get-Process -Name $name -ErrorAction SilentlyContinue)) {
            if (@($before[$name]) -contains $p.Id) { continue }
            try { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
    try { Send-Command 'layout:three' } catch { }
    try { Send-Command 'wallpaper:' } catch { }
}

if ($script:failures.Count -eq 0) {
    Write-Host 'ALL LAYOUT/PAGE/DETAIL/WALLPAPER CHECKS PASSED' -ForegroundColor Green
    exit 0
} else {
    Write-Host ("FAILED CHECKS ({0}): {1}" -f $script:failures.Count, ($script:failures -join ', ')) -ForegroundColor Red
    exit 1
}

