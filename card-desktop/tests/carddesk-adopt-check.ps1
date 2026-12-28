param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$App,
    [int]$TimeoutSeconds = 25
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $env:LOCALAPPDATA 'Programs\CardDesk\CardDesk.exe'
$log = Join-Path $env:LOCALAPPDATA 'CardDesk\carddesk.log'
if (-not (Test-Path -LiteralPath $exe)) { throw "CardDesk install not found: $exe" }
if (-not (Test-Path -LiteralPath $log)) { throw "CardDesk log not found: $log" }

$before = @(Get-Content -LiteralPath $log -Encoding UTF8).Count
& $exe --command "adoptcheck:$App"

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$result = $null
$newLines = @()
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 300
    $newLines = @(Get-Content -LiteralPath $log -Encoding UTF8 | Select-Object -Skip $before)
    $result = $newLines | Where-Object { $_ -match 'AdoptCheck: result=' } | Select-Object -Last 1
    if ($result) { break }
}

$newLines | Where-Object { $_ -match 'AdoptCheck:' } | ForEach-Object { Write-Output $_ }
if (-not $result) {
    Write-Error "Timed out waiting for AdoptCheck result (${TimeoutSeconds}s)"
    exit 2
}
if ($result -match 'result=ADOPTED') { exit 0 }
exit 1
