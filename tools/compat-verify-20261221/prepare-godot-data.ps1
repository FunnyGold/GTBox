#requires -Version 5.1
# 准备 Godot GUI 安全运行副本验收用隔离数据（只写 main-gui-godot；不碰原游戏/原件/H 数据）。
param(
    [string]$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221'
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$mg = Join-Path $Base 'main-gui-godot'
$data = Join-Path $mg 'data'
$src = Join-Path $Base 'godot\data-runcopy'
if (-not (Test-Path -LiteralPath $data)) {
    [void](New-Item -ItemType Directory -Force -Path $mg)
    Copy-Item -LiteralPath $src -Destination $data -Recurse -Force
}
# 强制重建：清掉复制的旧 godot-run 子目录内容
$runRoot = Join-Path $data 'godot-run'
if (Test-Path -LiteralPath $runRoot) {
    $full = [IO.Path]::GetFullPath($runRoot)
    if ($full -ne [IO.Path]::GetFullPath((Join-Path $mg 'data\godot-run'))) { throw "意外目录 $full" }
    Get-ChildItem -LiteralPath $full -Force | Remove-Item -Recurse -Force
}
foreach ($d in @('runtime\appdata', 'runtime\localappdata', 'evidence')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $mg $d)) }

$gameId = '661cf2e5d3e0c701fb960fe09d6e1469'
$pristine = Join-Path $Base 'godot\work\pone-pristine'
$exe = Join-Path $pristine 'pone.exe'
# 单条 library.json（与现有 library 结构一致）
$lib = @([ordered]@{
    Id = $gameId; ExePath = $exe; RootDir = $pristine; EngineId = 'godot'; EngineName = 'Godot'
    Title = 'Pone 安全副本验证'; TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
    Notes = 'compat-integration-verify isolated fixture'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
})
[IO.File]::WriteAllText((Join-Path $data 'library.json'), ((ConvertTo-Json -InputObject $lib -Depth 10) + "`n"), $utf8)

$sPath = Join-Path $data 'settings.json'
$s = Get-Content -Raw -Encoding UTF8 -LiteralPath $sPath | ConvertFrom-Json
$s.UpdateAutoCheck = $false
$s.UpdateFeedUrl = ''
$s.ProviderId = 'echo'
$s.LastGameId = $gameId
$s.LastHostGameId = $gameId
$s.AutoCoverOnLaunch = $false
[IO.File]::WriteAllText($sPath, ((ConvertTo-Json -InputObject $s -Depth 20) + "`n"), $utf8)
Write-Host "隔离数据就绪：$data"
Write-Host "library.json 条数：$((Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $data 'library.json') | ConvertFrom-Json).Count)"
