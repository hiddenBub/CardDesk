[CmdletBinding()]
param(
    [string]$PackageDir = '',
    [string]$ZipPath = '',
    [switch]$KeepTemp
)

# Sandbox smoke test for the installer/uninstaller. It installs into a temporary
# directory with -NoStart -NoRegistry (no processes, registry keys, shortcuts or
# user data are touched), verifies the installed tree against the package
# manifest, then uninstalls and verifies the directory is removed while the
# user's real settings file stays untouched. Safe to run next to a live
# CardDesk instance and suitable for CI.

$ErrorActionPreference = 'Stop'
$failures = New-Object System.Collections.Generic.List[string]
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) {
        Write-Host ("PASS " + $name)
    } else {
        Write-Host ("FAIL " + $name + " :: " + $detail)
        $failures.Add($name) | Out-Null
    }
}

$expandRoot = $null
if (-not [string]::IsNullOrWhiteSpace($ZipPath)) {
    if (-not (Test-Path -LiteralPath $ZipPath)) { throw "找不到压缩包：$ZipPath" }
    $expandRoot = Join-Path $env:TEMP ('carddesk-pkg-extract-' + [guid]::NewGuid().ToString('N'))
    Expand-Archive -LiteralPath $ZipPath -DestinationPath $expandRoot -Force
    if (Test-Path -LiteralPath (Join-Path $expandRoot 'Install-CardDesk.ps1')) {
        $PackageDir = $expandRoot
    } else {
        $dirs = @(Get-ChildItem -LiteralPath $expandRoot -Directory)
        if ($dirs.Count -eq 1) { $PackageDir = $dirs[0].FullName }
    }
}
if ([string]::IsNullOrWhiteSpace($PackageDir) -or -not (Test-Path -LiteralPath (Join-Path $PackageDir 'Install-CardDesk.ps1'))) {
    throw '需要 -PackageDir（解压后的包目录）或 -ZipPath'
}

$sandbox = Join-Path $env:TEMP ('carddesk-package-test-' + [guid]::NewGuid().ToString('N'))
$installDir = Join-Path $sandbox 'Install'
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$powershellExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$dataDir = Join-Path $env:LOCALAPPDATA 'CardDesk'
$settingsPath = Join-Path $dataDir 'settings.json'
$settingsBefore = if (Test-Path -LiteralPath $settingsPath) { (Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash } else { '' }

try {
    Write-Host '--- sandbox install (-NoStart -NoRegistry) ---'
    & $powershellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PackageDir 'Install-CardDesk.ps1') -InstallDir $installDir -NoStart -NoRegistry
    $installExit = $LASTEXITCODE
    Check 'PKG-01 sandbox install exits 0' ($installExit -eq 0) "exit=$installExit"
    Check 'PKG-02 installed executables and runtime files exist' (
        (Test-Path -LiteralPath (Join-Path $installDir 'CardDesk.exe')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'CardDesk.dll')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'CardDesk.runtimeconfig.json')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'CardDesk.deps.json'))
    )
    Check 'PKG-03 pet peek assets installed' (
        (Test-Path -LiteralPath (Join-Path $installDir 'pet-assets\clean\left.png')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'pet-assets\clean\right.png')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'pet-assets\clean\top.png')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'pet-assets\clean\bottom.png'))
    )
    Check 'PKG-04 uninstaller copied into install dir' (
        (Test-Path -LiteralPath (Join-Path $installDir 'Uninstall-CardDesk.ps1')) -and
        (Test-Path -LiteralPath (Join-Path $installDir 'Uninstall-CardDesk.cmd'))
    )
    $infoPath = Join-Path $installDir 'install-info.json'
    $infoVersion = ''
    if (Test-Path -LiteralPath $infoPath) {
        $infoVersion = [string]((Get-Content -LiteralPath $infoPath -Raw -Encoding UTF8) | ConvertFrom-Json).version
    }
    $expectedVersion = (Get-Content -LiteralPath (Join-Path $PackageDir 'app\VERSION.txt') -Raw -Encoding UTF8).Trim()
    Check 'PKG-05 install-info.json matches package version' (
        (Test-Path -LiteralPath $infoPath) -and ($infoVersion -eq $expectedVersion)
    ) "info=$infoVersion expected=$expectedVersion"

    $payloadDll = (Get-FileHash -LiteralPath (Join-Path $PackageDir 'app\CardDesk.dll') -Algorithm SHA256).Hash
    $installedDll = (Get-FileHash -LiteralPath (Join-Path $installDir 'CardDesk.dll') -Algorithm SHA256).Hash
    Check 'PKG-06 installed CardDesk.dll matches verified payload' ($payloadDll -eq $installedDll) "payload=$payloadDll installed=$installedDll"

    $manifestOk = $true
    $manifestCount = 0
    foreach ($line in (Get-Content -LiteralPath (Join-Path $PackageDir 'app\SHA256SUMS.txt') -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $parts = $line.Trim() -split '\s+', 2
        $expected = $parts[0].Trim().ToUpperInvariant()
        $relative = $parts[1].Trim()
        $installedFile = Join-Path $installDir $relative
        if (-not (Test-Path -LiteralPath $installedFile -PathType Leaf)) { $manifestOk = $false; break }
        $actual = (Get-FileHash -LiteralPath $installedFile -Algorithm SHA256).Hash
        if ($actual -ne $expected) { $manifestOk = $false; break }
        $manifestCount++
    }
    Check 'PKG-07 installed files match SHA256 manifest' ($manifestOk -and $manifestCount -gt 5) "files=$manifestCount"

    Write-Host '--- sandbox uninstall (-NoRegistry -Quiet) ---'
    & $powershellExe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $installDir 'Uninstall-CardDesk.ps1') -InstallDir $installDir -NoRegistry -Quiet
    $uninstallExit = $LASTEXITCODE
    Check 'PKG-08 sandbox uninstall exits 0' ($uninstallExit -eq 0) "exit=$uninstallExit"
    $gone = $false
    $deadline = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $deadline) {
        if (-not (Test-Path -LiteralPath $installDir)) { $gone = $true; break }
        Start-Sleep -Milliseconds 300
    }
    Check 'PKG-09 install directory removed after uninstall' $gone ("still exists: " + $installDir)
    $settingsAfter = if (Test-Path -LiteralPath $settingsPath) { (Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash } else { '' }
    Check 'PKG-10 user settings untouched by sandbox install/uninstall' ($settingsBefore -eq $settingsAfter) 'settings hash changed'
} finally {
    if (-not $KeepTemp) {
        if (Test-Path -LiteralPath $sandbox) { Remove-Item -LiteralPath $sandbox -Recurse -Force -ErrorAction SilentlyContinue }
        if ($expandRoot -and (Test-Path -LiteralPath $expandRoot)) { Remove-Item -LiteralPath $expandRoot -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

if ($failures.Count -gt 0) {
    Write-Host ("PACKAGE TESTS: " + $failures.Count + " FAILED (" + ($failures -join ', ') + ")")
    exit 1
}
Write-Host 'PACKAGE TESTS: ALL PASS'
exit 0
