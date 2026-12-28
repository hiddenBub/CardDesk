# Batch audit helper. Requires C3 to have at least one free slot; C3 is used as
# the probe card. Each app is checked with adoptcheck and cleaned with cardclose.
# Usage: powershell.exe -NoProfile -ExecutionPolicy Bypass -File carddesk-adopt-batch.ps1 -ListFile apps.txt -Label batch1
param(
    [Parameter(Mandatory = $true)][string]$ListFile,
    [Parameter(Mandatory = $true)][string]$Label,
    [int]$ResultTimeoutSeconds = 28,
    [int]$CleanupTimeoutSeconds = 18
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $env:LOCALAPPDATA 'Programs\CardDesk\CardDesk.exe'
$data = Join-Path $env:LOCALAPPDATA 'CardDesk'
$log = Join-Path $data 'carddesk.log'
$settings = Join-Path $data 'settings.json'
$resultsFile = Join-Path $data ("adopt-audit-batch-$Label.tsv")
$apps = @(Get-Content -LiteralPath $ListFile -Encoding UTF8 | Where-Object { $_.Trim() -ne '' } | ForEach-Object { $_.Trim() })

function Get-CardsKey {
    $s = Get-Content -LiteralPath $settings -Raw -Encoding UTF8 | ConvertFrom-Json
    return (@($s.Cards | ForEach-Object { "$($_.AppKey)=$($_.BoundApps -join ',')" }) -join '|')
}

$baseline = Get-CardsKey
$s0 = Get-Content -LiteralPath $settings -Raw -Encoding UTF8 | ConvertFrom-Json
if ($s0.Cards.Count -lt 3) { throw 'less than 3 cards' }
if (@($s0.Cards[2].BoundApps).Count -ge 3) { throw 'C3 has no free slot at batch start' }
$batchStart = Get-Date
Write-Output "Baseline=$baseline"

$results = @()
foreach ($app in $apps) {
    $before = Get-CardsKey
    if ($before -ne $baseline) { throw "settings drift before $app baseline=$baseline current=$before" }
    $n = @(Get-Content -LiteralPath $log -Encoding UTF8).Count
    & $exe --command "adoptcheck:$app"
    $deadline = (Get-Date).AddSeconds($ResultTimeoutSeconds)
    $line = $null
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
        $new = @(Get-Content -LiteralPath $log -Encoding UTF8 | Select-Object -Skip $n)
        $line = $new | Where-Object { $_ -match 'AdoptCheck: result=' } | Select-Object -Last 1
        if ($line) { break }
    }
    if (-not $line) {
        Write-Output "TIMEOUT $app"
        break
    }
    $result = 'UNKNOWN'
    if ($line -match 'result=(\w+)') { $result = $Matches[1] }
    $slot = $null
    if ($line -match 'slot=(\d+)') { $slot = [int]$Matches[1] }
    elseif ($line -match 'homeSlot=(\d+)') { $slot = [int]$Matches[1] }
    Write-Output "$result`t$app`tslot=$slot"
    $results += [pscustomobject]@{ AppId = $app; Result = $result; Slot = $slot; Line = $line }
    if ($result -in @('ADOPTED', 'NOT_ADOPTED') -and $slot -ne $null) {
        if ($slot -ne 2) {
            Write-Output "UNEXPECTED_SLOT $app slot=$slot"
            break
        }
        & $exe --command "cardclose:$slot"
        $deadline2 = (Get-Date).AddSeconds($CleanupTimeoutSeconds)
        while ((Get-Date) -lt $deadline2) {
            Start-Sleep -Milliseconds 300
            if ((Get-CardsKey) -eq $baseline) { break }
        }
        Start-Sleep -Milliseconds 600
        if ((Get-CardsKey) -ne $baseline) {
            Start-Sleep -Milliseconds 800
        }
        if ((Get-CardsKey) -ne $baseline) {
            Write-Output "CLEANUP_FAILED $app slot=$slot current=$(Get-CardsKey)"
            break
        }
        if ($line -match 'pid=(\d+)') {
            $leftPid = [int]$Matches[1]
            $left = Get-Process -Id $leftPid -ErrorAction SilentlyContinue
            if ($left) {
                $startedAfter = $false
                try { $startedAfter = $left.StartTime -gt $batchStart.AddSeconds(-5) } catch { $startedAfter = $false }
                if ($startedAfter) {
                    $left | Stop-Process -Force -ErrorAction SilentlyContinue
                    Write-Output "KILLED_LEFTOVER pid=$leftPid $($left.ProcessName)"
                }
            }
        }
    }
    if ((Get-CardsKey) -ne $baseline) {
        Write-Output "SETTINGS_DRIFT after $app baseline=$baseline current=$(Get-CardsKey)"
        break
    }
    Start-Sleep -Milliseconds 300
}

$header = "AppId`tResult`tSlot`tLine"
$lines = @($header) + @($results | ForEach-Object { "$($_.AppId)`t$($_.Result)`t$($_.Slot)`t$($_.Line)" })
Set-Content -LiteralPath $resultsFile -Value $lines -Encoding UTF8
Write-Output "ResultsFile=$resultsFile"
$adopted = @($results | Where-Object Result -eq 'ADOPTED').Count
$notAdopted = @($results | Where-Object Result -eq 'NOT_ADOPTED').Count
$other = @($results | Where-Object { $_.Result -notin @('ADOPTED', 'NOT_ADOPTED') }).Count
Write-Output "Summary total=$($results.Count) adopted=$adopted notAdopted=$notAdopted other=$other"
if ((Get-CardsKey) -ne $baseline) { exit 1 }
exit 0
