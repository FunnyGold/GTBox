param(
    [Parameter(Mandatory = $true)][ValidateSet('kingdom', 'cavesntr')][string]$Sample
)

# Kills ONLY processes whose ExecutablePath equals this round's unique audit copy exe.
$ErrorActionPreference = 'Stop'
$audit = 'H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp'
$rec = Get-Content -LiteralPath (Join-Path $audit "logs\$Sample-launch.json") -Raw | ConvertFrom-Json
$ownExe = $rec.exePath
if ($ownExe -notlike "$audit\copies\*") { throw "refusing cleanup: executable is not this round's audit copy: $ownExe" }
$notBefore = ([datetime]$rec.startedAt).AddSeconds(-5)
$killed = @()
for ($round = 1; $round -le 4; $round++) {
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='Game.exe'" | Where-Object { $_.ExecutablePath -eq $ownExe })
    if ($procs.Count -eq 0) { break }
    foreach ($p in $procs) {
        $gp = Get-Process -Id ([int]$p.ProcessId) -ErrorAction SilentlyContinue
        if (-not $gp) { continue }
        $pathOk = $false
        try { $pathOk = ($gp.Path -eq $ownExe) } catch { }
        $timeOk = $false
        try { $timeOk = ($gp.StartTime -ge $notBefore) } catch { }
        if (-not ($pathOk -and $timeOk)) { continue }
        try {
            # Windows PowerShell 5.1 / .NET Framework has no Process.Kill(bool);
            # terminate each verified member of this round's own exe set instead.
            Stop-Process -Id $gp.Id -Force -ErrorAction Stop
            $killed += [ordered]@{ pid = $gp.Id; exe = $ownExe; startedAt = $gp.StartTime.ToString('o'); round = $round }
        } catch {
            $killed += [ordered]@{ pid = $gp.Id; error = $_.Exception.Message; round = $round }
        }
    }
    Start-Sleep -Milliseconds 600
}
$remaining = @(Get-CimInstance Win32_Process -Filter "Name='Game.exe'" | Where-Object { $_.ExecutablePath -eq $ownExe } | ForEach-Object { [int]$_.ProcessId })
$out = [ordered]@{
    cleanedAt = (Get-Date).ToString('o')
    sample = $Sample
    ownExe = $ownExe
    actions = $killed
    remainingOwnPids = $remaining
}
$json = $out | ConvertTo-Json -Depth 6
Set-Content -LiteralPath (Join-Path $audit "logs\$Sample-cleanup.json") -Value $json -Encoding UTF8
$json
if ($remaining.Count -gt 0) { exit 3 }
