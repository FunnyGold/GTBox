# 本地正例/篡改例：在隔离临时 git 仓库里构建一个只打印文本的极小 EXE（不是 GTBox App），
# 用同一 commit 写入 ProductVersion/build-info.json，验证 release_github.py --dry-run 可走通，
# 并验证篡改 build-info.json 的 sourceCommit 后必须拒绝。不访问网络、不发布、不改仓库工件。
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-trace-positive-' + [guid]::NewGuid().ToString('N'))
$utf8 = New-Object System.Text.UTF8Encoding($false)
New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'tools'), (Join-Path $tmp 'docs'), (Join-Path $tmp 'dist'), (Join-Path $tmp 'app') | Out-Null
try {
    [IO.File]::WriteAllText((Join-Path $tmp '.gitignore'), "dist/`nstage/`napp/bin/`napp/obj/`napp/out/`n", $utf8)
    Copy-Item (Join-Path $repo 'tools\release_github.py') (Join-Path $tmp 'tools\release_github.py') -Force
    New-Item -ItemType Directory -Force -Path (Join-Path $tmp 'dist\setup_pkg') | Out-Null
    Copy-Item (Join-Path $repo 'dist\setup_pkg\publish_release.ps1') (Join-Path $tmp 'dist\setup_pkg\publish_release.ps1') -Force
    [IO.File]::WriteAllText((Join-Path $tmp 'docs\release-notes-1.85.35.md'), "# GTBox 1.85.35 更新说明`n`n- 隔离正例夹具（非真实发布说明）`n", $utf8)
    [IO.File]::WriteAllText((Join-Path $tmp 'app\Tiny.csproj'), @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>GTBox</AssemblyName>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <Version>1.85.35</Version>
    <FileVersion>1.85.35.0</FileVersion>
  </PropertyGroup>
</Project>
'@, $utf8)
    [IO.File]::WriteAllText((Join-Path $tmp 'app\Program.cs'), 'Console.WriteLine("GTBox traceability fixture (not the App)");', $utf8)
    & git -C $tmp init -q
    & git -C $tmp config user.email 'trace-fixture@example.invalid'
    & git -C $tmp config user.name 'GTBox Trace Fixture'
    & git -C $tmp add -A
    & git -C $tmp commit -q -m 'fixture: canonical notes + script before build'
    if ($LASTEXITCODE -ne 0) { throw 'fixture git commit failed' }
    $commit = [string](& git -C $tmp rev-parse HEAD).Trim()
    $out = Join-Path $tmp 'app\out'
    & dotnet publish (Join-Path $tmp 'app\Tiny.csproj') -c Release --nologo -v:q `
        -p:Version=1.85.35 -p:FileVersion=1.85.35.0 -p:SourceRevisionId=$commit -p:IncludeSourceRevisionInInformationalVersion=true `
        -o $out | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "fixture dotnet publish failed: $LASTEXITCODE" }
    $exe = Join-Path $out 'GTBox.exe'
    $pv = ([string]([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion)).Trim()
    Write-Host "fixture exe ProductVersion=$pv; target commit=$commit"
    if ($pv -ne "1.85.35+$commit") { throw "fixture exe ProductVersion 未包含目标 commit：$pv" }
    Copy-Item $exe (Join-Path $tmp 'dist\GTBox-1.85.35-Setup.exe') -Force
    $stage = Join-Path $tmp 'stage'
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item $exe (Join-Path $stage 'GTBox.exe') -Force
    Copy-Item $exe (Join-Path $stage 'gtbox-cli.exe') -Force
    $bi = [ordered]@{ schemaVersion = 1; product = 'GTBox'; version = '1.85.35'; sourceCommit = $commit; sourceTreeClean = $true; builtAtUtc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ') }
    [IO.File]::WriteAllText((Join-Path $stage 'build-info.json'), (($bi | ConvertTo-Json) + "`n"), $utf8)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $tmp 'dist\GTBox-1.85.35-win-x64.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    $dryDir = Join-Path $tmp 'dist\_dryrun'
    New-Item -ItemType Directory -Force -Path $dryDir | Out-Null
    $pyManifest = Join-Path $dryDir 'py-manifest.json'
    $psManifest = Join-Path $dryDir 'ps-manifest.json'
    $env:PYTHONIOENCODING = 'utf-8'
    Push-Location $tmp
    try {
        python tools\release_github.py 1.85.35 --dry-run --manifest-out $pyManifest
        $goodExit = $LASTEXITCODE
    } finally { Pop-Location }
    if ($goodExit -ne 0) { throw "positive fixture dry-run rejected: exit $goodExit" }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tmp 'dist\setup_pkg\publish_release.ps1') -Version 1.85.35 -DryRun -ManifestOut $psManifest
    $psGoodExit = $LASTEXITCODE
    if ($psGoodExit -ne 0) { throw "PowerShell positive fixture dry-run rejected: exit $psGoodExit" }
    $pyHash = (Get-FileHash -LiteralPath $pyManifest -Algorithm SHA256).Hash.ToLowerInvariant()
    $psHash = (Get-FileHash -LiteralPath $psManifest -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($pyHash -ne $psHash) { throw "Python/PowerShell manifest bytes differ: $pyHash != $psHash" }
    Write-Host "POSITIVE_FIXTURE_OK: matching-commit artifacts pass both dry-runs; manifest bytes identical sha256=$pyHash"
    # 篡改 build-info.json 的 sourceCommit（模拟旧提交产物），同版本号也必须被拒绝。
    # 重新构造完整对象（Windows PowerShell 5.1 下直接改写 OrderedDictionary 属性不可靠）。
    $bi = [ordered]@{
        schemaVersion = 1; product = 'GTBox'; version = '1.85.35'; sourceCommit = (-join (@('d') * 40))
        sourceTreeClean = $true; builtAtUtc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    }
    $tamperedInfo = ($bi | ConvertTo-Json) + "`n"
    [IO.File]::WriteAllText((Join-Path $stage 'build-info.json'), $tamperedInfo, $utf8)
    Write-Host ("tampered build-info sourceCommit=" + $bi.sourceCommit)
    Remove-Item -LiteralPath $zip -Force
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
    Push-Location $tmp
    try {
        python tools\release_github.py 1.85.35 --dry-run
        $badExit = $LASTEXITCODE
    } finally { Pop-Location }
    if ($badExit -eq 0) { throw 'tampered build-info.json was accepted' }
    Write-Host "TAMPER_FIXTURE_REJECTED_OK: exit $badExit"
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tmp 'dist\setup_pkg\publish_release.ps1') -Version 1.85.35 -DryRun
    $psBadExit = $LASTEXITCODE
    if ($psBadExit -eq 0) { throw 'PowerShell release script accepted tampered build-info.json' }
    Write-Host "POWERSHELL_TAMPER_FIXTURE_REJECTED_OK: exit $psBadExit"
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
}
