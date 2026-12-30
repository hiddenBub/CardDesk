[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\CardDesk'),
    [switch]$NoStart,
    [switch]$Autostart,
    [switch]$NoAutostart,
    [switch]$NoRegistry,
    [switch]$ForceStop
)

# Per-user installer for CardDesk. Writes only to the chosen install folder
# (LOCALAPPDATA by default) and, unless -NoRegistry is given, to HKCU registry
# keys plus the current user's Start Menu. No administrator rights are needed.

$ErrorActionPreference = 'Stop'
$script:step = 0
function Write-Step([string]$message) {
    $script:step++
    Write-Host ("[{0}] {1}" -f $script:step, $message)
}
function Fail([string]$message) {
    throw $message
}
function Test-UnderDir([string]$path, [string]$dir) {
    if ([string]::IsNullOrWhiteSpace($path)) { return $false }
    return $path.StartsWith($dir, [System.StringComparison]::OrdinalIgnoreCase)
}

$scriptDir = $PSScriptRoot
$payload = Join-Path $scriptDir 'app'
if (-not (Test-Path -LiteralPath (Join-Path $payload 'CardDesk.exe'))) {
    Fail "找不到安装负载（app\CardDesk.exe）：$payload"
}

Write-Step '校验安装包完整性'
$versionFile = Join-Path $payload 'VERSION.txt'
if (Test-Path -LiteralPath $versionFile) {
    $version = (Get-Content -LiteralPath $versionFile -Raw -Encoding UTF8).Trim()
} else {
    $version = (Get-Item -LiteralPath (Join-Path $payload 'CardDesk.exe')).VersionInfo.ProductVersion
}
$manifestPath = Join-Path $payload 'SHA256SUMS.txt'
if (-not (Test-Path -LiteralPath $manifestPath)) {
    Fail '缺少 SHA256SUMS.txt，拒绝安装未校验的安装负载'
}
$checked = 0
foreach ($line in (Get-Content -LiteralPath $manifestPath -Encoding UTF8)) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $parts = $line.Trim() -split '\s+', 2
    if ($parts.Count -lt 2) { Fail "校验清单格式错误：$line" }
    $expected = $parts[0].Trim().ToUpperInvariant()
    $relative = $parts[1].Trim()
    $file = Join-Path $payload $relative
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        Fail "安装负载缺少文件：$relative"
    }
    $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    if ($actual -ne $expected) {
        Fail "文件校验失败：$relative"
    }
    $checked++
}
foreach ($required in @('CardDesk.exe', 'CardDesk.dll', 'CardDesk.runtimeconfig.json', 'CardDesk.deps.json')) {
    if (-not (Test-Path -LiteralPath (Join-Path $payload $required))) {
        Fail "安装负载缺少 $required"
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $payload 'pet-assets\clean\left.png'))) {
    Fail '安装负载缺少桌宠偷看素材 pet-assets\clean'
}
Write-Host ("    版本 {0}，已校验 {1} 个文件" -f $version, $checked)

$InstallDir = [System.IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
if ($InstallDir.Length -le 3) {
    Fail "安装目录不合法：$InstallDir"
}
if (-not (Test-Path -LiteralPath $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
} elseif (@(Get-ChildItem -LiteralPath $InstallDir -Force).Count -gt 0) {
    $looksLikeCardDesk = (Test-Path -LiteralPath (Join-Path $InstallDir 'CardDesk.exe')) -or
        (Test-Path -LiteralPath (Join-Path $InstallDir 'CardDesk.dll'))
    if (-not $looksLikeCardDesk) {
        Fail "目标目录已有其他文件且不像 CardDesk 安装目录，拒绝覆盖：$InstallDir"
    }
}

$runKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CardDesk'
$hadAutostart = $false
if (-not $NoRegistry) {
    try {
        $existingRun = (Get-ItemProperty -Path $runKeyPath -Name CardDesk -ErrorAction Stop).CardDesk
        if (-not [string]::IsNullOrWhiteSpace($existingRun)) { $hadAutostart = $true }
    } catch {
    }
}

$prefix = $InstallDir + '\'
Write-Step "停止正在运行的 CardDesk：$InstallDir"
$installedProcesses = @(Get-Process -Name CardDesk -ErrorAction SilentlyContinue | Where-Object {
    try {
        $path = $_.Path
        return (Test-UnderDir $path $prefix)
    } catch {
        return $false
    }
})
if ($installedProcesses.Count -gt 0) {
    $dataDir = Join-Path $env:LOCALAPPDATA 'CardDesk'
    New-Item -ItemType Directory -Path $dataDir -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $dataDir 'command.txt'), 'exit', (New-Object System.Text.UTF8Encoding($false)))
    $deadline = (Get-Date).AddSeconds(25)
    $still = @($installedProcesses)
    while ((Get-Date) -lt $deadline) {
        $still = @(Get-Process -Name CardDesk -ErrorAction SilentlyContinue | Where-Object {
            try {
                $path = $_.Path
                return (Test-UnderDir $path $prefix)
            } catch {
                return $false
            }
        })
        if ($still.Count -eq 0) { break }
        Start-Sleep -Milliseconds 300
    }
    if ($still.Count -gt 0) {
        if ($ForceStop) {
            Write-Warning 'CardDesk 未在 25 秒内退出，使用 -ForceStop 结束进程（可能留下恢复快照，重启后会自动恢复）'
            foreach ($proc in $still) {
                try { Stop-Process -Id $proc.Id -Force -ErrorAction Stop } catch { }
            }
            Start-Sleep -Seconds 2
        } else {
            Fail 'CardDesk 仍在运行。请先退出 CardDesk，或使用 -ForceStop（会强制结束并依赖恢复快照修复桌面）。'
        }
    }
}

Write-Step "复制程序文件到 $InstallDir"
& robocopy.exe $payload $InstallDir /MIR /NFL /NDL /NJH /NJS /NP /R:2 /W:1 | Out-Null
$copyExit = $LASTEXITCODE
if ($copyExit -ge 8) {
    Fail "复制文件失败（robocopy exit=$copyExit）"
}
foreach ($name in @('Uninstall-CardDesk.ps1', 'Uninstall-CardDesk.cmd')) {
    $source = Join-Path $scriptDir $name
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $InstallDir $name) -Force
    }
}
$wantAutostart = $false
if ($Autostart -and -not $NoAutostart) { $wantAutostart = $true }
if ($hadAutostart -and -not $NoAutostart) { $wantAutostart = $true }
$info = [ordered]@{
    version = $version
    installDir = $InstallDir
    installedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    autostart = $wantAutostart
}
$info | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $InstallDir 'install-info.json') -Encoding UTF8

if (-not $NoRegistry) {
    Write-Step '注册开始菜单快捷方式、自启动与卸载入口（仅当前用户，无需管理员）'
    $exePath = Join-Path $InstallDir 'CardDesk.exe'
    $startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\CardDesk.lnk'
    try {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($startMenu)
        $shortcut.TargetPath = $exePath
        $shortcut.WorkingDirectory = $InstallDir
        $shortcut.IconLocation = $exePath + ',0'
        $shortcut.Description = 'CardDesk 车机桌面'
        $shortcut.Save()
        # Earlier manual installs created a "车机桌面.lnk" shortcut. Keep a
        # single canonical CardDesk.lnk entry by removing the legacy duplicate
        # only when it points at this installation.
        $legacyShortcut = Join-Path (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs') '车机桌面.lnk'
        if (Test-Path -LiteralPath $legacyShortcut) {
            try {
                $legacy = $shell.CreateShortcut($legacyShortcut)
                $legacyTarget = [string]$legacy.TargetPath
                if ($legacyTarget -ieq $exePath -or (Test-UnderDir $legacyTarget $prefix)) {
                    Remove-Item -LiteralPath $legacyShortcut -Force -ErrorAction Stop
                    Write-Host '    已合并旧的开始菜单快捷方式：车机桌面.lnk'
                }
            } catch {
                Write-Warning ("清理旧开始菜单快捷方式失败：" + $_.Exception.Message)
            }
        }
    } catch {
        Write-Warning ("创建开始菜单快捷方式失败：" + $_.Exception.Message)
    }
    if ($wantAutostart) {
        if (-not (Test-Path $runKeyPath)) { New-Item -Path $runKeyPath -Force | Out-Null }
        Set-ItemProperty -Path $runKeyPath -Name CardDesk -Value ('"' + $exePath + '"')
    } elseif ($NoAutostart) {
        try { Remove-ItemProperty -Path $runKeyPath -Name CardDesk -ErrorAction Stop } catch { }
    }
    if (-not (Test-Path $uninstallKeyPath)) { New-Item -Path $uninstallKeyPath -Force | Out-Null }
    $totalBytes = (Get-ChildItem -LiteralPath $InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
    $estimatedKb = [int]($totalBytes / 1KB)
    $powershellExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $uninstallScript = Join-Path $InstallDir 'Uninstall-CardDesk.ps1'
    $uninstallString = '"' + $powershellExe + '" -NoProfile -ExecutionPolicy Bypass -File "' + $uninstallScript + '"'
    Set-ItemProperty -Path $uninstallKeyPath -Name DisplayName -Value 'CardDesk 车机桌面'
    Set-ItemProperty -Path $uninstallKeyPath -Name DisplayVersion -Value $version
    Set-ItemProperty -Path $uninstallKeyPath -Name Publisher -Value 'CardDesk'
    Set-ItemProperty -Path $uninstallKeyPath -Name InstallLocation -Value $InstallDir
    Set-ItemProperty -Path $uninstallKeyPath -Name DisplayIcon -Value ($exePath + ',0')
    Set-ItemProperty -Path $uninstallKeyPath -Name UninstallString -Value $uninstallString
    Set-ItemProperty -Path $uninstallKeyPath -Name QuietUninstallString -Value ($uninstallString + ' -Quiet')
    Set-ItemProperty -Path $uninstallKeyPath -Name InstallDate -Value (Get-Date -Format 'yyyyMMdd')
    New-ItemProperty -Path $uninstallKeyPath -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $uninstallKeyPath -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $uninstallKeyPath -Name EstimatedSize -Value $estimatedKb -PropertyType DWord -Force | Out-Null
}

if (-not $NoStart) {
    Write-Step '启动 CardDesk'
    Start-Process -FilePath (Join-Path $InstallDir 'CardDesk.exe') -WorkingDirectory $InstallDir
    Start-Sleep -Seconds 2
    $started = @(Get-Process -Name CardDesk -ErrorAction SilentlyContinue | Where-Object {
        try {
            $path = $_.Path
            return (Test-UnderDir $path $prefix)
        } catch {
            return $false
        }
    })
    if ($started.Count -eq 0) {
        Write-Warning 'CardDesk 进程未在 2 秒内出现，请手动启动后查看日志。'
    } else {
        Write-Host ("    CardDesk 已启动，pid={0}" -f ($started | Select-Object -First 1).Id)
    }
}

Write-Host ("安装完成：CardDesk {0} -> {1}" -f $version, $InstallDir)
exit 0
