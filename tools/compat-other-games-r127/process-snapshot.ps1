param(
    [Parameter(Mandatory = $true)][ValidateSet('kingdom', 'cavesntr')][string]$Sample,
    [Parameter(Mandatory = $true)][ValidateSet('before', 'after')][string]$Phase
)

# Read-only snapshot of processes that run THIS audit copy's exe (never touches other agents' processes).
$ErrorActionPreference = 'Stop'
$audit = 'H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp'
$rec = Get-Content -LiteralPath (Join-Path $audit "logs\$Sample-launch.json") -Raw | ConvertFrom-Json
$ownExe = $rec.exePath
$rows = @(Get-CimInstance Win32_Process -Filter "Name='Game.exe'" | Where-Object { $_.ExecutablePath -eq $ownExe } | ForEach-Object {
    [ordered]@{
        pid = [int]$_.ProcessId
        parentPid = [int]$_.ParentProcessId
        creationDate = if ($_.CreationDate) { $_.CreationDate.ToString('o') } else { $null }
        exePath = $_.ExecutablePath
        type = if ($_.CommandLine -match '--type=([^\s"]+)') { $Matches[1] } else { 'browser(root)' }
        commandLine = $_.CommandLine
    }
})
$out = [ordered]@{
    capturedAt = (Get-Date).ToString('o')
    sample = $Sample
    ownExe = $ownExe
    recordedRootPid = $rec.rootPid
    processCount = $rows.Count
    processes = $rows
}
$json = $out | ConvertTo-Json -Depth 6
Set-Content -LiteralPath (Join-Path $audit "logs\$Sample-processes-$Phase.json") -Value $json -Encoding UTF8
"[$Sample/$Phase] ownExe processes=$($rows.Count): " + (($rows | ForEach-Object { "$($_.pid)[$($_.type)]<-$($_.parentPid)" }) -join ', ')
