#requires -Version 5.1
# 用隔离副本 Debug 构建跑 --selftest（tests/fixtures 只读 junction 到仓库 tests；全部运行产物在外部 vxace-black\selftest-1440）
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vxace-black'
$fx = Join-Path $root 'app\fixed-debug'
$st = Join-Path $root 'selftest-1440'
$logs = Join-Path $root 'logs'
if (Test-Path -LiteralPath $st) { Remove-Item -LiteralPath $st -Recurse -Force }
foreach ($d in @('data', 'home\AppData\Roaming', 'home\AppData\Local', 'home\Temp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $st $d)) }
$testsLink = Join-Path $fx 'tests'
if (-not (Test-Path -LiteralPath $testsLink)) { [void](New-Item -ItemType Junction -Path $testsLink -Target 'E:\Downloads\DeepSeek\GTBox\tests') }
$env:GTBOX_DATA_DIR = Join-Path $st 'data'
$env:APPDATA = Join-Path $st 'home\AppData\Roaming'
$env:LOCALAPPDATA = Join-Path $st 'home\AppData\Local'
$env:TEMP = Join-Path $st 'home\Temp'
$env:TMP = Join-Path $st 'home\Temp'
$env:USERPROFILE = Join-Path $st 'home'
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath (Join-Path $fx 'GTBox.exe') -ArgumentList '--selftest' -WorkingDirectory $fx -RedirectStandardOutput (Join-Path $logs 'selftest-1440.out.txt') -RedirectStandardError (Join-Path $logs 'selftest-1440.err.txt') -PassThru -WindowStyle Hidden
$p.WaitForExit(600000) | Out-Null
"exit=$($p.ExitCode) elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s" | Set-Content -LiteralPath (Join-Path $logs 'selftest-1440.summary.txt') -Encoding UTF8
