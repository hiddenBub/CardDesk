param(
    [switch]$SkipBuild
)
# CardDesk 非破坏性健康回归：构建、规则测试、部署一致性、运行实例自检。
# 不会关闭/重启用户应用，不修改 settings.json；仅在 CardDesk 运行时写入 selfcheck 命令。
$ErrorActionPreference = 'Stop'
$tests = $PSScriptRoot
$desktop = Split-Path $tests -Parent
$repo = Split-Path $desktop -Parent
$failures = New-Object System.Collections.Generic.List[string]
function Check([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { Write-Host ("PASS " + $name) }
    else { Write-Host ("FAIL " + $name + " :: " + $detail); $failures.Add($name) | Out-Null }
}

if (-not $SkipBuild) {
    $out = & dotnet build (Join-Path $desktop 'CardDesk.csproj') -c Release --nologo 2>&1
    $ok = $LASTEXITCODE -eq 0
    Check 'HC-01 Release build succeeds' $ok (($out | Select-Object -Last 5) -join ' | ')
    $warns = @($out | Select-String -Pattern 'warning CS').Count
    Check 'HC-02 Release build has no compiler warns' ($warns -eq 0) ("warnings=" + $warns)
}

$rt = & dotnet run --project (Join-Path $tests 'CardDeskRuleTests\CardDeskRuleTests.csproj') -c Release --no-restore 2>&1
$testLine = ($rt | Select-String -Pattern 'RULE TESTS:' | Select-Object -Last 1)
Check 'HC-03 Rule tests pass' ($LASTEXITCODE -eq 0 -and $testLine -and $testLine.Line -notmatch 'FAILED:') ([string]$testLine)

$installed = Join-Path $env:LOCALAPPDATA 'Programs\CardDesk\CardDesk.dll'
$dist = Join-Path $desktop 'dist\CardDesk.dll'
if ((Test-Path $installed) -and (Test-Path $dist)) {
    $h1 = (Get-FileHash -LiteralPath $installed).Hash
    $h2 = (Get-FileHash -LiteralPath $dist).Hash
    Check 'HC-04 Installed CardDesk matches latest dist build' ($h1 -eq $h2) ("installed=" + $h1 + " dist=" + $h2)
} else {
    Check 'HC-04 Installed CardDesk matches latest dist build' $false 'installed or dist missing'
}

$proc = Get-Process CardDesk -ErrorAction SilentlyContinue | Select-Object -First 1
Check 'HC-05 CardDesk is running' ($null -ne $proc) 'no CardDesk process'
if ($proc) {
    $dataDir = Join-Path $env:LOCALAPPDATA 'CardDesk'
    $report = Join-Path $dataDir 'selfcheck.txt'
    $cmd = Join-Path $dataDir 'command.txt'
    $before = if (Test-Path $report) { (Get-Item $report).LastWriteTimeUtc } else { [datetime]::MinValue }
    Set-Content -LiteralPath $cmd -Value 'selfcheck' -Encoding ASCII
    for ($i = 0; $i -lt 25; $i++) {
        Start-Sleep -Milliseconds 200
        if ((Test-Path $report) -and ((Get-Item $report).LastWriteTimeUtc -gt $before)) { break }
    }
    $fresh = (Test-Path $report) -and ((Get-Item $report).LastWriteTimeUtc -gt $before)
    Check 'HC-06 In-app selfcheck report refreshed' $fresh 'selfcheck.txt not updated; is the UI thread responsive?'
    if ($fresh) {
        $text = Get-Content -LiteralPath $report -Raw -Encoding UTF8
        Check 'HC-07 Selfcheck has version and runtime fields' ($text -match '版本: ' -and $text -match '进程: pid=' -and $text -match '触摸板边缘手势: 已启动=是')
        Check 'HC-08 Selfcheck has settings backup fields' ($text -match '上次保存备份=是' -and $text -match '启动备份=是')
        Check 'HC-09 Selfcheck has display diagnostics' ($text -match '显示器: .*屏.*DPI缩放=')
        Check 'HC-12 Selfcheck has message center fields' ($text -match '消息中心: 共 \d+ 条 未读=\d+ 静音消息=\d+ 静音来源=')
    }
    $snap = Join-Path $dataDir 'recovery.json'
    Check 'HC-10 Crash-recovery snapshot exists while running' (Test-Path $snap) 'recovery.json missing'
    $log = Join-Path $dataDir 'carddesk.log'
    if (Test-Path $log) {
        $tail = Get-Content -LiteralPath $log -Encoding UTF8 -Tail 200
        Check 'HC-11 Log uses leveled format' ([bool]($tail | Select-String -Pattern '\[INFO\]' -Quiet))
    } else { Check 'HC-11 Log uses leveled format' $false 'log missing' }
}

Write-Host ("HEALTH CHECK: " + ($(if ($failures.Count -eq 0) { 'ALL PASS' } else { ($failures.Count.ToString() + ' failed: ' + ($failures -join ', ')) })))
if ($failures.Count -gt 0) { exit 1 }
exit 0
