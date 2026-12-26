param(
    [Parameter(Mandatory = $true)][ValidateSet('kingdom', 'cavesntr')][string]$Sample,
    [Parameter(Mandatory = $true)][ValidateRange(1024, 65535)][int]$Port,
    [string[]]$ExtraArgs = @()
)

# G2.2 read-only pilot helper: launches only the audit copy with isolated user dirs.
$ErrorActionPreference = 'Stop'
$audit = 'H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp'
$copy = Join-Path $audit "copies\$Sample"
$exe = Join-Path $copy 'Game.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "audit copy exe missing: $exe" }
if ($exe -notlike "$audit\copies\*") { throw "refusing to launch outside audit copies: $exe" }
$envRoot = Join-Path $audit "env\$Sample"
foreach ($d in @('profile', 'appdata\Roaming', 'appdata\Local', 'temp', 'gtbox-data', 'nw-userdata')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $envRoot $d) | Out-Null
}

# Isolate every user-writable location we know NW.js/Chromium/GTBox may consult.
$env:USERPROFILE = Join-Path $envRoot 'profile'
$env:HOME = $env:USERPROFILE
$env:APPDATA = Join-Path $envRoot 'appdata\Roaming'
$env:LOCALAPPDATA = Join-Path $envRoot 'appdata\Local'
$env:TEMP = Join-Path $envRoot 'temp'
$env:TMP = $env:TEMP
$env:GTBOX_DATA_DIR = Join-Path $envRoot 'gtbox-data'
foreach ($k in @('ELECTRON_RUN_AS_NODE', 'NW_JS_AS_NODE', 'CHROME_CRASHPAD_PIPE_NAME')) {
    Remove-Item -LiteralPath "Env:$k" -ErrorAction SilentlyContinue
}

$argList = @(
    "--remote-debugging-port=$Port",
    '--remote-debugging-address=127.0.0.1',
    "--user-data-dir=$envRoot\nw-userdata",
    '--no-sandbox',
    '--no-first-run',
    '--no-default-browser-check',
    '--enable-logging=stderr',
    "--log-file=$audit\logs\$Sample-chromium.log"
) + $ExtraArgs

$stdout = Join-Path $audit "logs\$Sample-stdout.log"
$stderr = Join-Path $audit "logs\$Sample-stderr.log"
$p = Start-Process -FilePath $exe -ArgumentList $argList -WorkingDirectory $copy `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
Start-Sleep -Milliseconds 350
$proc = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)"
$rec = [ordered]@{
    sample           = $Sample
    port             = $Port
    rootPid          = $p.Id
    startedAt        = (Get-Date).ToString('o')
    exePath          = $exe
    workingDirectory = $copy
    cmdLine          = $proc.CommandLine
    args             = $argList
    launcherPid      = $PID
    env              = [ordered]@{
        USERPROFILE     = $env:USERPROFILE
        APPDATA         = $env:APPDATA
        LOCALAPPDATA    = $env:LOCALAPPDATA
        TEMP            = $env:TEMP
        TMP             = $env:TMP
        GTBOX_DATA_DIR  = $env:GTBOX_DATA_DIR
        removedNodeMode = @('ELECTRON_RUN_AS_NODE', 'NW_JS_AS_NODE')
    }
}
$rec | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $audit "logs\$Sample-launch.json") -Encoding UTF8
$rec | ConvertTo-Json -Depth 6
