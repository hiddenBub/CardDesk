[CmdletBinding()]
param(
    [string]$InstallDir = '',
    [switch]$RemoveUserData,
    [switch]$Quiet,
    [switch]$NoRegistry
)

# Per-user uninstaller for CardDesk. Stops the installed instance through its
# normal exit path (restoring every window and the taskbar), removes autostart,
# the "Apps & Features" entry and the Start Menu shortcut, then deletes the
# program files. User data in %LOCALAPPDATA%\CardDesk is kept unless
# -RemoveUserData is supplied. No administrator rights are required for a
# normal (non-elevated) CardDesk installation.

$ErrorActionPreference = 'Stop'
function Note([string]$message) {
    if (-not $Quiet) { Write-Host $message }
}
function Test-UnderDir([string]$path, [string]$dir) {
    if ([string]::IsNullOrWhiteSpace($path)) { return $false }
    return $path.StartsWith($dir, [System.StringComparison]::OrdinalIgnoreCase)
}

$dataDir = Join-Path $env:LOCALAPPDATA 'CardDesk'
if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    if ($PSScriptRoot -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'CardDesk.exe'))) {
        $InstallDir = $PSScriptRoot
    } else {
        $InstallDir = ''
    }
}
if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\CardDesk'
}
$InstallDir = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
if ($InstallDir.Length -le 3) {
    throw "安装目录不合法：$InstallDir"
}
$prefix = $InstallDir + '\'
$exePath = Join-Path $InstallDir 'CardDesk.exe'
Note "卸载 CardDesk：$InstallDir"

$procs = @(Get-Process -Name CardDesk -ErrorAction SilentlyContinue | Where-Object {
    try {
        $path = $_.Path
        return (Test-UnderDir $path $prefix)
    } catch {
        return $false
    }
})
if ($procs.Count -eq 0 -and -not $NoRegistry) {
    # An elevated instance may hide its path; for a registered installation
    # fall back to the running instance so the normal exit path can restore it.
    $any = @(Get-Process -Name CardDesk -ErrorAction SilentlyContinue)
    if ($any.Count -gt 0) {
        $fallback = @()
        foreach ($p in $any) {
            $path = $null
            try { $path = $p.Path } catch { $path = $null }
            if ($null -eq $path -or (Test-UnderDir $path $prefix)) { $fallback += $p }
        }
        $procs = $fallback
    }
}

$stoppedAny = $false
$forcedStop = $false
if ($procs.Count -gt 0) {
    Note '正在请求 CardDesk 退出并还原窗口/任务栏…'
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $dataDir 'command.txt'), 'exit', (New-Object System.Text.UTF8Encoding($false)))
    $deadline = (Get-Date).AddSeconds(25)
    while ((Get-Date) -lt $deadline) {
        $alive = @($procs | Where-Object { Get-Process -Id $_.Id -ErrorAction SilentlyContinue })
        if ($alive.Count -eq 0) { break }
        Start-Sleep -Milliseconds 300
    }
    $alive = @($procs | Where-Object { Get-Process -Id $_.Id -ErrorAction SilentlyContinue })
    if ($alive.Count -gt 0) {
        Note 'CardDesk 未响应退出请求，强制结束进程…'
        foreach ($p in $alive) {
            try { Stop-Process -Id $p.Id -Force -ErrorAction Stop } catch {
                Write-Warning ("无法结束进程 pid={0}: {1}" -f $p.Id, $_.Exception.Message)
            }
        }
        Start-Sleep -Seconds 2
        $forcedStop = $true
    }
    $stillAlive = @($procs | Where-Object { Get-Process -Id $_.Id -ErrorAction SilentlyContinue })
    if ($stillAlive.Count -gt 0) {
        throw 'CardDesk 正在运行且无法结束（可能是以管理员身份启动）。请先手动退出 CardDesk，再重新运行卸载。'
    }
    $stoppedAny = $true
}

$snapshotPath = Join-Path $dataDir 'recovery.json'
$shouldRestore = (Test-Path -LiteralPath $snapshotPath) -and (Test-Path -LiteralPath $exePath) -and
    ((-not $NoRegistry) -or $stoppedAny)
if ($shouldRestore) {
    Note '发现未清理的恢复快照，执行 --restore-recovery 还原窗口/任务栏…'
    try {
        Start-Process -FilePath $exePath -ArgumentList '--restore-recovery' -Wait -WindowStyle Hidden | Out-Null
    } catch {
        Write-Warning ("恢复命令失败：" + $_.Exception.Message)
    }
    if (Test-Path -LiteralPath $snapshotPath) {
        Write-Warning '恢复快照仍然存在；请检查桌面/任务栏，必要时手动运行 CardDesk --restore-recovery。'
    }
}

if (-not $NoRegistry) {
    $runKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    try {
        $runValue = (Get-ItemProperty -Path $runKeyPath -Name CardDesk -ErrorAction Stop).CardDesk
        $target = ([string]$runValue).Trim('"')
        if ($target -ieq $exePath -or (Test-UnderDir $target $prefix)) {
            Remove-ItemProperty -Path $runKeyPath -Name CardDesk -ErrorAction Stop
            Note '已移除开机自启动项'
        } elseif (-not [string]::IsNullOrWhiteSpace($runValue)) {
            Write-Warning "自启动项指向其他位置，未移除：$runValue"
        }
    } catch {
    }
    $uninstallKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CardDesk'
    if (Test-Path -LiteralPath $uninstallKeyPath) {
        Remove-Item -Path $uninstallKeyPath -Recurse -Force
        Note '已移除“应用和功能”中的卸载登记'
    }
    $programsDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    foreach ($shortcutName in @('CardDesk.lnk', '车机桌面.lnk')) {
        $startMenu = Join-Path $programsDir $shortcutName
        if (-not (Test-Path -LiteralPath $startMenu)) { continue }
        $removeShortcut = $true
        try {
            $shell = New-Object -ComObject WScript.Shell
            $shortcut = $shell.CreateShortcut($startMenu)
            if (-not [string]::IsNullOrWhiteSpace($shortcut.TargetPath) -and
                ($shortcut.TargetPath -ine $exePath) -and
                (-not (Test-UnderDir $shortcut.TargetPath $prefix))) {
                $removeShortcut = $false
            }
        } catch {
        }
        if ($removeShortcut) {
            Remove-Item -LiteralPath $startMenu -Force -ErrorAction SilentlyContinue
            Note "已移除开始菜单快捷方式 $shortcutName"
        } else {
            Write-Warning "开始菜单中的 $shortcutName 指向其他位置，未移除。"
        }
    }
}

if ($RemoveUserData) {
    if (Test-Path -LiteralPath $dataDir) {
        Remove-Item -LiteralPath $dataDir -Recurse -Force -ErrorAction SilentlyContinue
        Note "已删除用户数据：$dataDir"
    }
} else {
    Note "已保留用户数据：$dataDir"
}

Note '删除程序文件…'
if (Test-Path -LiteralPath $InstallDir) {
    foreach ($item in (Get-ChildItem -LiteralPath $InstallDir -Force)) {
        try { Remove-Item -LiteralPath $item.FullName -Recurse -Force -ErrorAction Stop } catch { }
    }
}
if (Test-Path -LiteralPath $InstallDir) {
    # The running script (or its .cmd wrapper) may keep a handle on the folder
    # for a moment; finish removing the folder from a detached helper.
    $escaped = $InstallDir.Replace("'", "''")
    $cleanup = "Start-Sleep -Milliseconds 1200; Remove-Item -LiteralPath '$escaped' -Recurse -Force -ErrorAction SilentlyContinue"
    try {
        Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') `
            -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-Command', $cleanup `
            -WindowStyle Hidden | Out-Null
    } catch {
        Write-Warning ("无法安排清理残留文件：" + $_.Exception.Message)
    }
}

if (-not $Quiet) {
    Write-Host 'CardDesk 已卸载。'
}
exit 0
