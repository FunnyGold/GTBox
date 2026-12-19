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

# 安装包必须由同一提交的干净构建派生：核对 build-info.json 与当前 HEAD，防止拿旧绿色版目录重新封装。
$buildInfoPath = Join-Path $appDir 'build-info.json'
if (-not (Test-Path -LiteralPath $buildInfoPath -PathType Leaf)) {
    throw "发布目录缺少 build-info.json（旧构建产物不可用于发布）；请先提交源码，再从干净 HEAD 运行 publish.ps1。"
}
$buildInfo = Get-Content -LiteralPath $buildInfoPath -Raw -Encoding UTF8 | ConvertFrom-Json
$commit = [string](& git -C $root rev-parse --verify 'HEAD^{commit}' 2>$null | Select-Object -First 1)
if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') { throw "无法取得合法 HEAD 提交 SHA：'$commit'" }
$dirty = @(& git -C $root status --porcelain --untracked-files=normal 2>$null | Where-Object { $_ -and ([string]$_).Trim() })
if ($dirty.Count -gt 0) {
    throw ("工作区不干净，禁止封装可发布安装包。请先提交所有源码/脚本/发布说明再构建；`n" + (($dirty | Select-Object -First 8) -join "`n"))
}
if ([string]$buildInfo.version -ne $version) { throw "build-info.json version=$($buildInfo.version) 与 GTBox.iss AppVersion=$version 不一致" }
if ([string]$buildInfo.sourceCommit -ne $commit) {
    throw "build-info.json sourceCommit=$($buildInfo.sourceCommit) 与当前 HEAD $commit 不一致；请从当前 HEAD 重新运行 publish.ps1"
}
if ($buildInfo.sourceTreeClean -ne $true) { throw "build-info.json sourceTreeClean 不是 true；脏构建产物不能封装成发布安装包" }
foreach ($exeName in @('GTBox.exe', 'gtbox-cli.exe')) {
    $exePath = Join-Path $appDir $exeName
    if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) { throw "发布目录缺少 $exeName：$appDir" }
    $pv = ([string]([Diagnostics.FileVersionInfo]::GetVersionInfo($exePath).ProductVersion)).Trim()
    if ($pv -ne "$version+$commit") { throw "$exeName ProductVersion='$pv'，期望 '$version+$commit'；拒绝用旧提交产物封装安装包" }
}
Write-Host ("已核对干净构建来源：commit={0}，version={1}" -f $commit, $version)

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
