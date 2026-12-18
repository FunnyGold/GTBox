param(
    [string]$Version = "1.85.34",
    [switch]$SkipZip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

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
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -p:EnableCompressionInSingleFile=true -o $outDir | Out-Host
if ($LASTEXITCODE -ne 0) { throw "GUI dotnet publish 失败，退出码 $LASTEXITCODE" }

Write-Host "== 构建并发布 CLI ==" -ForegroundColor Cyan
$cliDir = Join-Path $root "dist\_cli"
dotnet publish "src\GTBox.Cli\GTBox.Cli.csproj" -c Release -r win-x64 --self-contained true -p:Version=$Version `
    -p:PublishSingleFile=true -p:DebugType=none -o $cliDir | Out-Host
if ($LASTEXITCODE -ne 0) { throw "CLI dotnet publish 失败，退出码 $LASTEXITCODE" }
Copy-Item (Join-Path $cliDir "gtbox-cli.exe") $outDir -Force
Remove-Item $cliDir -Recurse -Force

Write-Host "== 复制自研日区启动 Hook DLL ==" -ForegroundColor Cyan
# P0-1：自研 GTBox.Locale 的 x64/x86 Hook 必须作为松散文件随包落地，不能在单文件 exe 内丢失。
foreach ($arch in @("x64", "x86")) {
    $hookSrc = Join-Path $root "native\locale\bin\$arch\gtbox_locale_hook.dll"
    if (-not (Test-Path -LiteralPath $hookSrc)) { throw "缺少自研日区启动组件：$hookSrc" }
    $hookDst = Join-Path $outDir "own-locale\$arch"
    New-Item -ItemType Directory -Force -Path $hookDst | Out-Null
    Copy-Item -LiteralPath $hookSrc -Destination (Join-Path $hookDst "gtbox_locale_hook.dll") -Force
}

Write-Host "== 附带文档 ==" -ForegroundColor Cyan
Copy-Item "README.md" $outDir -Force
New-Item -ItemType Directory -Force -Path (Join-Path $outDir "docs") | Out-Null
Copy-Item "docs\*" (Join-Path $outDir "docs") -Recurse -Force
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
