#requires -Version 5.1
# 独立验收 XUnity：Debug CLI `--cli xunity --install --from <离线>` 写出的配置 + xunity-serve Custom 协议回环命中。
# 只写 main-gui-godot\xunity 隔离夹具/数据；不启动游戏、不联网、不碰原件。
param(
    [string]$ExePath = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe',
    [string]$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221'
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$repo = 'E:\Downloads\DeepSeek\GTBox'
$mg = Join-Path $Base 'main-gui-godot'
$xroot = Join-Path $mg 'xunity'
$game = Join-Path $xroot 'game'
$data = Join-Path $xroot 'data'
$ev = Join-Path $xroot 'evidence'
if (Test-Path -LiteralPath $xroot) {
    $full = [IO.Path]::GetFullPath($xroot)
    if ($full -ne [IO.Path]::GetFullPath((Join-Path $mg 'xunity'))) { throw "意外目录 $full" }
    Remove-Item -LiteralPath $xroot -Recurse -Force
}
[void](New-Item -ItemType Directory -Force -Path "$game\A Small Village_Data\Managed", $data, $ev)
$srcUnity = Join-Path $Base 'other\unity\A Small Village_v0.7'
Copy-Item -LiteralPath (Join-Path $srcUnity 'A Small Village.exe') -Destination "$game\A Small Village.exe" -Force
Copy-Item -LiteralPath (Join-Path $srcUnity 'UnityPlayer.dll') -Destination "$game\UnityPlayer.dll" -Force
$offline = Join-Path $Base 'other\offline\xunity-bepinex5'
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Get-Date -Format 'HH:mm:ss.fff') $m"); Write-Host "  $m" }

# 隔离项目数据：复制 other\data-unity 的 settings + project，并给新夹具 exe 路径计算出的 GameId 造项目副本（内容不变，仅 GameId 字段）
Copy-Item -LiteralPath (Join-Path $Base 'other\data-unity\settings.json') -Destination "$data\settings.json" -Force
foreach ($d in @('projects', 'logs', 'tmp', 'backups')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $data $d)) }
$exeInGame = Join-Path $game 'A Small Village.exe'
$md5 = [System.Security.Cryptography.MD5]::Create()
$gameId = ([BitConverter]::ToString($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($exeInGame.ToLowerInvariant())))).Replace('-', '').ToLowerInvariant()
$srcProject = Join-Path $Base 'other\data-unity\projects\ce617950e3bba9181c19c7a7132d8972.project.json'
$rawProject = [IO.File]::ReadAllText($srcProject, [Text.Encoding]::UTF8)
$patched = $rawProject.Replace('ce617950e3bba9181c19c7a7132d8972', $gameId)
[IO.File]::WriteAllText((Join-Path $data "projects\$gameId.project.json"), $patched, $utf8)
Note "夹具 game=$exeInGame；GameId=$gameId（MD5 of lower exe path）；项目副本 $(Join-Path $data "projects\$gameId.project.json")"

$oldData = $env:GTBOX_DATA_DIR; $oldApp = $env:APPDATA; $oldLocal = $env:LOCALAPPDATA
$env:GTBOX_DATA_DIR = $data
$env:APPDATA = (Join-Path $mg 'runtime\appdata')
$env:LOCALAPPDATA = (Join-Path $mg 'runtime\localappdata')
$cfg = Join-Path $game 'BepInEx\config\AutoTranslatorConfig.ini'
$result = [ordered]@{ at = (Get-Date).ToString('o'); exe = $ExePath; game = $game; data = $data; gameId = $gameId; offline = $offline; port = 18731 }

function Run-Install([string]$tag) {
    $so = Join-Path $ev "$tag.out.txt"; $se = Join-Path $ev "$tag.err.txt"
    $argsList = @('--cli', 'xunity', '--install', '--game', "`"$game`"", '--from', "`"$offline`"", '--port', '18731')
    $p = Start-Process -FilePath $ExePath -ArgumentList $argsList -Wait -PassThru -RedirectStandardOutput $so -RedirectStandardError $se -WindowStyle Hidden
    return [ordered]@{ exitCode = $p.ExitCode; stdout = (Get-Content -Raw -Encoding UTF8 -LiteralPath $so -ErrorAction SilentlyContinue); stderr = (Get-Content -Raw -Encoding UTF8 -LiteralPath $se -ErrorAction SilentlyContinue); stdoutFile = $so; stderrFile = $se }
}
function Get-IniInteresting([string]$path) {
    $lines = Get-Content -Encoding UTF8 -LiteralPath $path
    $sec = ''
    foreach ($l in $lines) {
        if ($l -match '^\[(.+)\]$') { $sec = $Matches[1] }
        if ($l -match '^(Endpoint|ServiceUrl|Url|Language|FromLanguage|FallbackEndpoint)=') { "$sec.$l" }
    }
}

try {
    Note '=== 场景 A：全新夹具（无 BepInEx/无配置）运行 Debug CLI --cli xunity --install --from 离线源 --port 18731 ==='
    $resA = Run-Install 'install-fresh'
    $result.fresh = $resA
    Note ("exit=" + $resA.exitCode + "；输出：" + (($resA.stdout -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 14) -join ' / '))
    if ($resA.stderr) { Note ("stderr: " + $resA.stderr.Trim()) }
    $exists = Test-Path -LiteralPath $cfg
    $result.fresh.cfgExists = $exists
    if ($exists) {
        Copy-Item -LiteralPath $cfg -Destination "$ev\AutoTranslatorConfig.fresh.ini" -Force
        $iniA = @(Get-IniInteresting $cfg); $result.fresh.ini = $iniA
        Note ("新配置关键项：" + ($iniA -join ' ; '))
    } else { Note '配置未生成！' }
    $result.fresh.bepinexFiles = @(Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx') -Recurse -File -ErrorAction SilentlyContinue | Measure-Object).Count
    $result.fresh.rootFiles = @(Get-ChildItem -LiteralPath $game -File | ForEach-Object { $_.Name })

    Note '=== 场景 B：已有配置为旧值（Endpoint=GoogleTranslateCompat + 旧端口 8771 + Language=en），重跑安装器（不带 --force）==='
    $legacy = "[Service]`r`nEndpoint=GoogleTranslateCompat`r`nFallbackEndpoint=`r`n`r`n[General]`r`nLanguage=en`r`nFromLanguage=ja`r`n`r`n[Google]`r`nServiceUrl=http://127.0.0.1:8771/`r`n`r`n[Custom]`r`nUrl=http://127.0.0.1:8771/`r`n`r`n[Behaviour]`r`nOverrideFont=Microsoft YaHei`r`nFallbackFont=Microsoft YaHei`r`n"
    [IO.File]::WriteAllText($cfg, $legacy, $utf8)
    $resB = Run-Install 'install-existing-legacy'
    $result.existing = $resB
    Note ("exit=" + $resB.exitCode + "；输出：" + (($resB.stdout -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 18) -join ' / '))
    if ($resB.stderr) { Note ("stderr: " + $resB.stderr.Trim()) }
    Copy-Item -LiteralPath $cfg -Destination "$ev\AutoTranslatorConfig.existing-legacy-updated.ini" -Force
    $iniB = @(Get-IniInteresting $cfg); $result.existing.ini = $iniB
    Note ("改写后配置关键项：" + ($iniB -join ' ; '))
    $result.existing.behaviourPreserved = ((Get-Content -Raw -Encoding UTF8 -LiteralPath $cfg).Contains('OverrideFont=Microsoft YaHei'))

    Note '=== 场景 C：起 xunity-serve（回环 18731，miss-status 503），用 Custom 协议 GET /?from=en&to=zh&text=... 验证一次命中 ==='
    $serveOut = Join-Path $ev 'xunity-serve.out.txt'; $serveErr = Join-Path $ev 'xunity-serve.err.txt'
    $sp = Start-Process -FilePath $ExePath -ArgumentList @('--cli', 'xunity-serve', '--game', "`"$game`"", '--port', '18731', '--miss-status', '503') -PassThru -RedirectStandardOutput $serveOut -RedirectStandardError $serveErr -WindowStyle Hidden
    $result.servePid = $sp.Id
    $ready = $false
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 250
        try { $tc = New-Object System.Net.Sockets.TcpClient; $tc.Connect('127.0.0.1', 18731); $tc.Close(); $ready = $true; break } catch { }
        if ($sp.HasExited) { break }
    }
    Note ("后端端口就绪=$ready；serve pid=$($sp.Id) HasExited=$($sp.HasExited)")
    $wc = New-Object System.Net.WebClient
    $wc.Encoding = [Text.Encoding]::UTF8
    $orig = 'Font Material'; $expect = '【GT译】Font Material'
    $url = 'http://127.0.0.1:18731/?from=en&to=zh&text=' + [Uri]::EscapeDataString($orig)
    $hit = [ordered]@{ url = $url; original = $orig; expected = $expect }
    try { $hit.body = $wc.DownloadString($url); $hit.ok = ($hit.body -ceq $expect) } catch { $hit.error = $_.Exception.Message; $hit.ok = $false }
    $result.customHit = $hit
    Note ("Custom 请求：$url → body='$($hit.body)' 与期望一致=$($hit.ok)")
    try {
        $missUrl = 'http://127.0.0.1:18731/?from=en&to=zh&text=' + [Uri]::EscapeDataString('__gtbox_verify_miss__')
        $miss = [ordered]@{ url = $missUrl }
        try { $miss.body = $wc.DownloadString($missUrl); $miss.status = 200 } catch [System.Net.WebException] { $miss.status = [int]$_.Exception.Response.StatusCode; $miss.error = $_.Exception.Message }
        $result.customMiss = $miss
        Note ("未命中探针：HTTP $($miss.status)（期望 503，证明 miss-status 生效且不缓存）")
    } catch { }
    Start-Sleep -Milliseconds 900
    try { if (-not $sp.HasExited) { Stop-Process -Id $sp.Id -Force -ErrorAction SilentlyContinue } } catch { }
    Start-Sleep -Milliseconds 300
    $result.serveStdout = Get-Content -Raw -Encoding UTF8 -LiteralPath $serveOut -ErrorAction SilentlyContinue
    $result.serveStderr = Get-Content -Raw -Encoding UTF8 -LiteralPath $serveErr -ErrorAction SilentlyContinue
    Note ("后端 stdout：" + (($result.serveStdout -split "`r?`n" | Where-Object { $_.Trim() }) -join ' / '))
    if ($result.serveStderr) { Note ("后端 stderr：" + $result.serveStderr.Trim()) }
    # 夹具 config 保留服务实际写回的端口状态（如 xunity-serve 自动写回）
    Copy-Item -LiteralPath $cfg -Destination "$ev\AutoTranslatorConfig.final.ini" -Force
    $result.finalIni = @(Get-IniInteresting $cfg)
}
catch { Note ("异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage); $result.error = $_.Exception.Message }
finally {
    if ($result.servePid) { Stop-Process -Id $result.servePid -Force -ErrorAction SilentlyContinue }
    $env:GTBOX_DATA_DIR = $oldData; $env:APPDATA = $oldApp; $env:LOCALAPPDATA = $oldLocal
    $result.finishedAt = (Get-Date).ToString('o')
    [IO.File]::WriteAllText((Join-Path $ev 'timeline.txt'), (($timeline -join "`n") + "`n"), $utf8)
    [IO.File]::WriteAllText((Join-Path $ev 'summary.json'), ((ConvertTo-Json -InputObject $result -Depth 12) + "`n"), $utf8)
}
Write-Host '=== XUNITY SUMMARY ==='
[ordered]@{ freshExit = $result.fresh.exitCode; freshIni = $result.fresh.ini; existingExit = $result.existing.exitCode; existingIni = $result.existing.ini; behaviourPreserved = $result.existing.behaviourPreserved; customHitOk = $result.customHit.ok; customHitBody = $result.customHit.body; missStatus = $result.customMiss.status; serveStdout = $result.serveStdout } | ConvertTo-Json -Depth 6
