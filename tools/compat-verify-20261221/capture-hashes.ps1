#requires -Version 5.1
# 捕获参与验收的关键文件 SHA-256；保存为 JSON（前后各跑一次做对照）。
param(
    [Parameter(Mandatory = $true)][string]$OutFile,
    [string]$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221',
    [string]$Repo = 'E:\Downloads\DeepSeek\GTBox'
)
$ErrorActionPreference = 'Stop'
$mg = Join-Path $Base 'main-gui-godot'
$data = Join-Path $mg 'data'
$gameId = '661cf2e5d3e0c701fb960fe09d6e1469'
$paths = [ordered]@{
    'pristine_exe' = (Join-Path $Base 'godot\work\pone-pristine\pone.exe')
    'pristine_pck' = (Join-Path $Base 'godot\work\pone-pristine\pone.pck')
    'runcopy_project_json' = (Join-Path $data "projects\$gameId.project.json")
    'runcopy_settings_json' = (Join-Path $data 'settings.json')
    'runcopy_library_json' = (Join-Path $data 'library.json')
    'original_data_runcopy_meta' = (Join-Path $Base "godot\data-runcopy\godot-run\$gameId\gtbox-run-copy.json")
    'original_data_runcopy_pck' = (Join-Path $Base "godot\data-runcopy\godot-run\$gameId\pone.pck")
    'run_exe' = (Join-Path $data "godot-run\$gameId\pone.exe")
    'run_pck' = (Join-Path $data "godot-run\$gameId\pone.pck")
    'run_meta' = (Join-Path $data "godot-run\$gameId\gtbox-run-copy.json")
    'debug_gtbox_exe' = (Join-Path $Repo 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe')
    'debug_gtbox_dll' = (Join-Path $Repo 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.dll')
    'debug_core_dll' = (Join-Path $Repo 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.Core.dll')
}
$rows = [ordered]@{ at = (Get-Date).ToString('o'); files = [ordered]@{} }
foreach ($k in $paths.Keys) {
    $p = $paths[$k]
    if (Test-Path -LiteralPath $p) {
        $fi = Get-Item -LiteralPath $p
        $rows.files[$k] = [ordered]@{
            path = $p; exists = $true; length = $fi.Length; lastWriteTime = $fi.LastWriteTime.ToString('o')
            sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $p).Hash
            productVersion = if ($p -like '*.exe') { $fi.VersionInfo.ProductVersion } else { $null }
        }
    } else {
        $rows.files[$k] = [ordered]@{ path = $p; exists = $false }
    }
}
# 目录清单（只用于证明原目录/隔离项目目录无新增或被改）
$rows.pristine_dir_files = @(Get-ChildItem -LiteralPath (Join-Path $Base 'godot\work\pone-pristine') -Force | Select-Object Name, Length)
$rows.original_runcopy_godot_run = @(Get-ChildItem -LiteralPath (Join-Path $Base 'godot\data-runcopy\godot-run') -Force -Recurse | Select-Object FullName, Length)
$rows.original_data_godot_run = @(if (Test-Path -LiteralPath (Join-Path $Base 'godot\data\godot-run')) { Get-ChildItem -LiteralPath (Join-Path $Base 'godot\data\godot-run') -Force -Recurse | Select-Object FullName, Length })
$dir = Split-Path -Parent $OutFile
if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
[IO.File]::WriteAllText($OutFile, ((ConvertTo-Json -InputObject $rows -Depth 10) + "`n"), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "已写 $OutFile"
$rows.files.Keys | ForEach-Object { "{0,-30} {1}" -f $_, $(if ($rows.files[$_].exists) { "$($rows.files[$_].sha256.Substring(0,16))…  len=$($rows.files[$_].length)" } else { 'ABSENT' }) }
