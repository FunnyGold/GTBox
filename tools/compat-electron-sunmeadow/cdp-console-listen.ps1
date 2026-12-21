#requires -Version 5.1
# 仅只读监听 CDP console/exception/Log/Page 事件（Runtime.enable/Log.enable/Page.enable），把原始换行分隔 JSON 写入文件。
param([Parameter(Mandatory=$true)][string]$WsUrl, [int]$Seconds = 35, [Parameter(Mandatory=$true)][string]$OutFile)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
$msgs = @('{"id":1,"method":"Runtime.enable"}', '{"id":2,"method":"Log.enable"}', '{"id":3,"method":"Page.enable"}')
try {
    $raw = [ElectronProbe.Cdp2]::Exchange($WsUrl, [string[]]$msgs, ($Seconds * 1000))
    [IO.File]::WriteAllText($OutFile, $raw, (New-Object System.Text.UTF8Encoding($false)))
} catch {
    [IO.File]::WriteAllText($OutFile, ('{"listenerError":' + (ConvertTo-Json -InputObject $_.Exception.Message) + '}' + "`n"), (New-Object System.Text.UTF8Encoding($false)))
}
