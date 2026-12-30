[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$Configuration = 'Release',
    [string]$OutputRoot = ''
)

# Builds a per-user distributable folder and zip:
#   artifacts\CardDesk-<version>-win-x64\
#     Install-CardDesk.ps1/.cmd, Uninstall-CardDesk.ps1/.cmd, INSTALL.txt
#     app\  (published binaries, pet assets, VERSION.txt, SHA256SUMS.txt)
#   artifacts\CardDesk-<version>-win-x64.zip
# The package is framework-dependent: the target machine needs the .NET 8
# Desktop Runtime (already present on machines that can run CardDesk today).

$ErrorActionPreference = 'Stop'
function Fail([string]$message) { throw $message }

$packagingDir = $PSScriptRoot
$projectDir = Split-Path $packagingDir -Parent
$repoRoot = Split-Path $projectDir -Parent
$project = Join-Path $projectDir 'CardDesk.csproj'
if (-not (Test-Path -LiteralPath $project)) { Fail "找不到项目文件：$project" }

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$xml = Get-Content -LiteralPath $project -Raw -Encoding UTF8
    $Version = [string]($xml.Project.PropertyGroup.Version | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($Version)) { $Version = '0.0.0' }
}
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $repoRoot 'artifacts'
}
$packageName = "CardDesk-$Version-win-x64"
$stage = Join-Path $OutputRoot $packageName
$zipPath = Join-Path $OutputRoot ($packageName + '.zip')
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
$payload = Join-Path $stage 'app'
New-Item -ItemType Directory -Path $payload -Force | Out-Null

Write-Host ("[1/5] dotnet publish ({0}, version {1})" -f $Configuration, $Version)
$publishArgs = @(
    'publish', $project, '-c', $Configuration, '-o', $payload, '--nologo',
    "-p:Version=$Version", "-p:AssemblyVersion=$Version.0", "-p:FileVersion=$Version.0"
)
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { Fail "dotnet publish 失败（exit=$LASTEXITCODE）" }
Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb' -ErrorAction SilentlyContinue |
    Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host '[2/5] 复制桌宠素材与安装脚本'
$petSource = Join-Path $projectDir 'pet-assets\clean'
$petTarget = Join-Path $payload 'pet-assets\clean'
New-Item -ItemType Directory -Path $petTarget -Force | Out-Null
Copy-Item -Path (Join-Path $petSource '*.png') -Destination $petTarget -Force
foreach ($name in @('Install-CardDesk.ps1', 'Install-CardDesk.cmd', 'Uninstall-CardDesk.ps1', 'Uninstall-CardDesk.cmd')) {
    $source = Join-Path $packagingDir $name
    if (-not (Test-Path -LiteralPath $source)) { Fail "缺少打包脚本：$name" }
    if ($name.EndsWith('.ps1', [System.StringComparison]::OrdinalIgnoreCase)) {
        $bytes = [System.IO.File]::ReadAllBytes($source)
        if ($bytes.Length -lt 3 -or $bytes[0] -ne 0xEF -or $bytes[1] -ne 0xBB -or $bytes[2] -ne 0xBF) {
            Fail "PowerShell 脚本必须保存为 UTF-8 带 BOM（否则 Windows PowerShell 5.1 会解析中文失败）：$name"
        }
    }
    Copy-Item -LiteralPath $source -Destination (Join-Path $stage $name) -Force
}
[System.IO.File]::WriteAllText((Join-Path $payload 'VERSION.txt'), $Version, (New-Object System.Text.UTF8Encoding($false)))

$installText = @"
CardDesk $Version 安装说明
=========================
1. 将本压缩包完整解压到一个文件夹。
2. 双击 Install-CardDesk.cmd（或运行 powershell -ExecutionPolicy Bypass -File Install-CardDesk.ps1）。
   - 默认安装到 %LOCALAPPDATA%\Programs\CardDesk，仅写入当前用户（HKCU）注册表与开始菜单，不需要管理员权限。
   - 已存在的用户配置与日志位于 %LOCALAPPDATA%\CardDesk，升级/重装/卸载默认保留。
   - 已有开机自启动项时会自动更新为新程序路径；首次安装可用 -Autostart 参数启用自启动。
3. 卸载：在“设置 → 应用 → 已安装的应用”中找到 CardDesk 卸载，或运行安装目录里的 Uninstall-CardDesk.cmd。
   - 卸载会先让 CardDesk 正常退出（还原被接管的窗口与任务栏），再清理程序、自启动项与开始菜单快捷方式。
   - 如只需保留/删除用户数据，可分别使用默认行为或 Uninstall-CardDesk.ps1 -RemoveUserData。
4. 运行要求：Windows 10/11 x64 与 .NET 8 Desktop Runtime（当前开发机已安装）。

命令行参数（安装脚本）：
  -InstallDir <目录>  自定义安装目录
  -NoStart            安装后不启动 CardDesk
  -Autostart          写入当前用户开机自启动
  -NoAutostart        移除已有开机自启动
  -ForceStop          升级时若 CardDesk 25 秒内未退出则强制结束
  -NoRegistry         （测试用）不写注册表与开始菜单快捷方式
"@
[System.IO.File]::WriteAllText((Join-Path $stage 'INSTALL.txt'), $installText, (New-Object System.Text.UTF8Encoding($true)))

Write-Host '[3/5] 生成 SHA256SUMS.txt'
$manifestLines = New-Object System.Collections.Generic.List[string]
$payloadFiles = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName)
foreach ($file in $payloadFiles) {
    $relative = $file.FullName.Substring($payload.Length + 1)
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    $manifestLines.Add($hash + '  ' + $relative)
}
[System.IO.File]::WriteAllLines((Join-Path $payload 'SHA256SUMS.txt'), $manifestLines, (New-Object System.Text.UTF8Encoding($false)))

Write-Host '[4/5] 压缩发布包'
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zipPath -CompressionLevel Optimal -Force
$zipInfo = Get-Item -LiteralPath $zipPath
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash

Write-Host '[5/5] 完成'
Write-Host ("PACKAGE_DIR=" + $stage)
Write-Host ("PACKAGE_ZIP=" + $zipPath)
Write-Host ("PACKAGE_VERSION=" + $Version)
Write-Host ("PACKAGE_BYTES=" + $zipInfo.Length)
Write-Host ("PACKAGE_SHA256=" + $zipHash)
exit 0
