param(
    [string]$Version = "1.88.84",
    [switch]$SkipZip,
    # 仅本地实验：允许脏工作树构建；产物会写入 sourceTreeClean=false，发布脚本必然拒绝。
    [switch]$AllowDirtyBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:\.(0|[1-9][0-9]*))?$') {
    throw "非法版本号：$Version（只允许 2–3 段十进制数字，无前导零；与发布/客户端解析一致）"
}
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 可追溯性顺序：先提交 → 从干净的 HEAD 构建（把该 commit 写进程序集 InformationalVersion/
# ProductVersion 与 build-info.json）→ 最后才发布。commit 不包含构建产物本身，无哈希自指死结。
$commit = [string](& git -C $root rev-parse --verify 'HEAD^{commit}' 2>$null | Select-Object -First 1)
if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') {
    throw "无法取得合法 HEAD 提交 SHA：'$commit'"
}
$dirty = @(& git -C $root status --porcelain --untracked-files=normal 2>$null | Where-Object { $_ -and ([string]$_).Trim() })
if ($dirty.Count -gt 0 -and -not $AllowDirtyBuild) {
    throw ("工作区不干净，禁止发布用构建。请先把源码和 docs\release-notes-$Version.md 提交，再运行 publish.ps1；" +
        "仅本地实验可加 -AllowDirtyBuild（其产物会被发布脚本拒绝）。`n" + (($dirty | Select-Object -First 8) -join "`n"))
}
$sourceTreeClean = ($dirty.Count -eq 0)
Write-Host "== 构建提交：$commit（sourceTreeClean=$sourceTreeClean）==" -ForegroundColor Cyan
if (-not $sourceTreeClean) { Write-Warning "使用 -AllowDirtyBuild：build-info.json 将标记 sourceTreeClean=false，不能用于发布。" }

$outName = "GTBox-$Version-win-x64"
$outDir = Join-Path $root "dist\$outName"
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

Write-Host "== 关闭正在运行的 GTBox ==" -ForegroundColor Cyan
Get-Process GTBox, gtbox-cli -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Host "== 构建并发布 GUI（自包含单文件）==" -ForegroundColor Cyan
dotnet publish "src\GTBox.App\GTBox.App.csproj" -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:FileVersion=$Version.0 `
    -p:SourceRevisionId=$commit -p:IncludeSourceRevisionInInformationalVersion=true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -p:EnableCompressionInSingleFile=true -o $outDir | Out-Host
if ($LASTEXITCODE -ne 0) { throw "GUI dotnet publish 失败，退出码 $LASTEXITCODE" }

Write-Host "== 构建并发布 CLI ==" -ForegroundColor Cyan
$cliDir = Join-Path $root "dist\_cli"
dotnet publish "src\GTBox.Cli\GTBox.Cli.csproj" -c Release -r win-x64 --self-contained true -p:Version=$Version `
    -p:FileVersion=$Version.0 -p:SourceRevisionId=$commit -p:IncludeSourceRevisionInInformationalVersion=true `
    -p:PublishSingleFile=true -p:DebugType=none -o $cliDir | Out-Host
if ($LASTEXITCODE -ne 0) { throw "CLI dotnet publish 失败，退出码 $LASTEXITCODE" }
Copy-Item (Join-Path $cliDir "gtbox-cli.exe") $outDir -Force
Remove-Item $cliDir -Recurse -Force

Write-Host "== 写入并核对构建来源信息 ==" -ForegroundColor Cyan
$buildInfo = [ordered]@{
    schemaVersion   = 1
    product         = "GTBox"
    version         = $Version
    sourceCommit    = $commit
    sourceTreeClean = $sourceTreeClean
    builtAtUtc      = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    configuration   = "Release"
    runtime         = "win-x64"
}
$buildInfoJson = ($buildInfo | ConvertTo-Json -Depth 3) + "`n"
[IO.File]::WriteAllText((Join-Path $outDir "build-info.json"), $buildInfoJson, $utf8NoBom)
$expectedProductVersion = "$Version+$commit"
foreach ($exeName in @("GTBox.exe", "gtbox-cli.exe")) {
    $exeInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $outDir $exeName))
    if (([string]$exeInfo.ProductVersion).Trim() -ne $expectedProductVersion) {
        throw ("$exeName 的 ProductVersion 未嵌入目标提交：实际 '$($exeInfo.ProductVersion)'，期望 '$expectedProductVersion'。" +
            " 请检查 SDK 的 SourceRevisionId/IncludeSourceRevisionInInformationalVersion 行为，不能运行发布脚本。")
    }
    Write-Host ("  已核对 {0} ProductVersion={1}" -f $exeName, $expectedProductVersion)
}

Write-Host "== 复制自研日区启动 Hook DLL ==" -ForegroundColor Cyan
# P0-1：自研 GTBox.Locale 的 x64/x86 Hook 必须作为松散文件随包落地，不能在单文件 exe 内丢失。
foreach ($arch in @("x64", "x86")) {
    $hookSrc = Join-Path $root "native\locale\bin\$arch\gtbox_locale_hook.dll"
    if (-not (Test-Path -LiteralPath $hookSrc)) { throw "缺少自研日区启动组件：$hookSrc" }
    $hookDst = Join-Path $outDir "own-locale\$arch"
    New-Item -ItemType Directory -Force -Path $hookDst | Out-Null
    Copy-Item -LiteralPath $hookSrc -Destination (Join-Path $hookDst "gtbox_locale_hook.dll") -Force
}

Write-Host "== 复制自研 G1 原生 bootstrap DLL ==" -ForegroundColor Cyan
# G1：自研 Rust bootstrap（x64/x86）必须随包落地为松散文件（单文件发布不会把它打进 exe）。
foreach ($arch in @("x64", "x86")) {
    $g1Src = Join-Path $root "native\g1\bin\$arch\gtbox_g1_bootstrap.dll"
    if (-not (Test-Path -LiteralPath $g1Src)) { throw "缺少自研 G1 bootstrap：$g1Src" }
    $g1Dst = Join-Path $outDir "g1\$arch"
    New-Item -ItemType Directory -Force -Path $g1Dst | Out-Null
    Copy-Item -LiteralPath $g1Src -Destination (Join-Path $g1Dst "gtbox_g1_bootstrap.dll") -Force
}

Write-Host "== 附带文档 ==" -ForegroundColor Cyan
Copy-Item "README.md" $outDir -Force
New-Item -ItemType Directory -Force -Path (Join-Path $outDir "docs") | Out-Null
# 开发/验收证据（docs\evidence，含大量真机截图）留在仓库，不进发布包；其余面向用户文档照旧。
Get-ChildItem "docs" -Force | Where-Object { $_.Name -ne "evidence" } | ForEach-Object {
    Copy-Item $_.FullName (Join-Path $outDir "docs") -Recurse -Force
}
if (Test-Path "_analysis") {
    New-Item -ItemType Directory -Force -Path (Join-Path $outDir "_analysis") | Out-Null
    Copy-Item "_analysis\*.md" (Join-Path $outDir "_analysis") -Force
}
New-Item -ItemType Directory -Force -Path (Join-Path $outDir "tests\fixtures") | Out-Null
Get-ChildItem "tests\fixtures" -Directory | ForEach-Object {
    Copy-Item $_.FullName (Join-Path $outDir "tests\fixtures") -Recurse -Force
}

Write-Host "== 生成校验信息 ==" -ForegroundColor Cyan
$files = Get-ChildItem $outDir -Recurse -File | Where-Object { $_.Name -ne "checksums.txt" }
$lines = foreach ($f in $files) {
    $h = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLower()
    $rel = $f.FullName.Substring($outDir.Length + 1)
    "$h  $rel"
}
[IO.File]::WriteAllLines((Join-Path $outDir "checksums.txt"), $lines, (New-Object System.Text.UTF8Encoding($false)))

if (-not $SkipZip) {
    Write-Host "== 打包 zip ==" -ForegroundColor Cyan
    $zip = Join-Path $root "dist\$outName.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path "$outDir\*" -DestinationPath $zip -CompressionLevel Optimal
    $size = [Math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host ("   产物: {0} ({1} MB)" -f $zip, $size) -ForegroundColor Green
}

Write-Host "== 完成 ==" -ForegroundColor Green
Get-ChildItem $outDir | Select-Object Name, @{n = "MB"; e = { [Math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize | Out-Host
