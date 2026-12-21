#requires -Version 5.1
# 只读源库/源游戏，复制到本工具目录 games\<key> 作为隔离副本；不写原件。
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$gamesDir = Join-Path $here 'games'
$lib = Get-Content 'E:\Downloads\DeepSeek\gtbox-audit-20261218\newgames-scan-sandbox\library.json' -Raw -Encoding UTF8 | ConvertFrom-Json
$map = [ordered]@{
    'abyssal'      = 'Abyssal_Erosion_v0\.2\.4'
    'princess'     = '连公主大人也能做到'
    'goddess'      = 'This goddess corrupted our horny world 0\.3'
    'milkmaid'     = 'The_MilkmaidV0\.9\.1\.6'
    'whispers'     = 'Whispers of the Dark Elf'
    'garden'       = 'Garden of Glass'
    'ntrhunter'    = 'NTR_Hunter-1\.4\.0'
    'lioras'       = 'lioras-price-of-dignity'
    'anamnesis'    = 'NTR_fates_Anamnesis'
    'pokebreeder'  = 'pokebreeder-update1-windows'
    'rj01534777'   = 'RJ01534777-An_NTR_Plan'
    'elf'          = 'Elf of Hypnolust ver2\.0'
    'rabbits'      = 'Naughty Tales of Rabbits'
    'familylegacy' = 'Family_Legacy_DLC'
    'bastion'      = 'Bastion v6d - Win'
    'gals'         = 'GALs_Naughty_Room_v1\.1\.0'
}
$only = @($args)
foreach ($key in $map.Keys) {
    if ($only.Count -gt 0 -and ($only -notcontains $key)) { continue }
    $e = $lib | Where-Object { $_.Title -match $map[$key] -or $_.ExePath -match $map[$key] } | Select-Object -First 1
    if (-not $e) { Write-Output "[$key] library entry not found"; continue }
    $src = $e.RootDir
    $dst = Join-Path $gamesDir $key
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if (-not (Test-Path -LiteralPath $dst)) {
        & robocopy $src $dst /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /NFL /NDL /NJH /NJS /NP | Out-Null
        $rc = $LASTEXITCODE
    } else { $rc = 0 }
    $n = @(Get-ChildItem -LiteralPath $dst -Recurse -File -Force -ErrorAction SilentlyContinue).Count
    Write-Output ("[{0}] rc={1} files={2} sec={3:0.0} dst='{4}'" -f $key, $rc, $n, $sw.Elapsed.TotalSeconds, $dst)
}
Write-Output 'COPY-DONE'
