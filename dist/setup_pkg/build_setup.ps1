# 打包安装包：把发布的绿色版目录打成 Inno Setup 安装程序
# 用法： powershell -NoProfile -ExecutionPolicy Bypass -File .\build_setup.ps1
$ErrorActionPreference = 'Stop'

$here  = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist  = Split-Path -Parent $here
$root  = Split-Path -Parent $dist
$issText = Get-Content (Join-Path $here 'GTBox.iss') -Raw -Encoding UTF8
if ($issText -match '#define AppVersion "([^"]+)"') { $version = $Matches[1] } else { throw '读不到 GTBox.iss 的 AppVersion' }
$appDir = Join-Path $dist "GTBox-$version-win-x64"
$isccSrc = 'E:\LinShi\AI\DSH\软件\DMaster\.tools\toolsinno\tools'
$isccTools = Join-Path $env:TEMP 'gtbox-iscc-tools'
if (Test-Path $isccTools) { Remove-Item $isccTools -Recurse -Force }
if (Test-Path $isccSrc) { Copy-Item $isccSrc $isccTools -Recurse -Force }
$iscc = Join-Path $isccTools 'ISCC.exe'
$payload = Join-Path $here 'payload'

if (-not (Test-Path $appDir)) { throw "找不到发布目录：$appDir（先跑 publish.ps1）" }
if (-not (Test-Path $iscc))   { throw "找不到 Inno Setup：$iscc" }

# 1. 攒一份干净 payload（不带 data / 日志 / 自测临时目录）
if (Test-Path $payload) { Remove-Item $payload -Recurse -Force }
New-Item -ItemType Directory -Path $payload | Out-Null
Get-ChildItem $appDir -Force | Where-Object { $_.Name -notin @('data', 'selftest-work') } | ForEach-Object {
    if ($_.Name -like '*.log') { return }
    Copy-Item $_.FullName -Destination $payload -Recurse -Force
}

# 2. 编译
& $iscc /Qp "/O$dist" (Join-Path $here 'GTBox.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC 编译失败，退出码 $LASTEXITCODE" }

$setup = Join-Path $dist "GTBox-$version-Setup.exe"
Write-Host ("安装包： {0}  ({1:N1} MB)" -f $setup, ((Get-Item $setup).Length / 1MB))

# 3. 清掉中间产物（下次还能重新生成）
Remove-Item $payload -Recurse -Force
if (Test-Path $isccTools) { Remove-Item $isccTools -Recurse -Force }
