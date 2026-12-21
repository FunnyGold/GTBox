#requires -Version 5.1
# 隔离 Debug 构建 --selftest：数据/APPDATA/TEMP 全在外部 lonarpg\selftest-fix；tests 只读 junction 到仓库。
param([string]$OutName = 'selftest-fix', [string]$AppLeaf = 'fix-debug')
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg'
$fx = Join-Path $root ("app\" + $AppLeaf)
$st = Join-Path $root $OutName
$logs = Join-Path $root 'evidence'
if (Test-Path -LiteralPath $st) { Remove-Item -LiteralPath $st -Recurse -Force }
foreach ($d in @('data', 'home\AppData\Roaming', 'home\AppData\Local', 'home\Temp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $st $d)) }
$testsLink = Join-Path $fx 'tests'
if (-not (Test-Path -LiteralPath $testsLink)) { [void](New-Item -ItemType Junction -Path $testsLink -Target (Join-Path $repoRoot 'tests')) }
$env:GTBOX_DATA_DIR = Join-Path $st 'data'
$env:APPDATA = Join-Path $st 'home\AppData\Roaming'
$env:LOCALAPPDATA = Join-Path $st 'home\AppData\Local'
$env:TEMP = Join-Path $st 'home\Temp'
$env:TMP = Join-Path $st 'home\Temp'
$env:USERPROFILE = Join-Path $st 'home'
Remove-Item Env:GTBOX_RGSS_INJECT -ErrorAction SilentlyContinue
$outFile = Join-Path $logs "$OutName.out.txt"
$errFile = Join-Path $logs "$OutName.err.txt"
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath (Join-Path $fx 'GTBox.exe') -ArgumentList '--selftest' -WorkingDirectory $fx -RedirectStandardOutput $outFile -RedirectStandardError $errFile -PassThru -WindowStyle Hidden
$p.WaitForExit(600000) | Out-Null
$el = [math]::Round($sw.Elapsed.TotalSeconds, 1)
if (-not $p.HasExited) { try { $p.Kill() } catch { } }
"exit=$($p.ExitCode) elapsed=${el}s" | Set-Content -LiteralPath (Join-Path $logs "$OutName.summary.txt") -Encoding UTF8
$txt = ''
foreach ($enc in @('UTF8', 'Default')) { try { $txt = [IO.File]::ReadAllText($outFile, [Text.Encoding]::GetEncoding([Globalization.CultureInfo]::CurrentCulture.TextInfo.ANSICodePage)); if ($txt -match '结果：') { break } } catch { } }
$resLine = @($txt -split "`r?`n" | Where-Object { $_ -match '结果：通过|失败' } | Select-Object -Last 2)
$tail = @($txt -split "`r?`n" | Select-Object -Last 12)
"exit=$($p.ExitCode) elapsed=${el}s" | Write-Host
$resLine | ForEach-Object { Write-Host $_ }
$tail | ForEach-Object { Write-Host $_ }
