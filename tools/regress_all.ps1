# 一键跑多引擎全链路回归：对每个样本调用 regress_chain.ps1，最后汇总成一张表。
#
# 用法：
#   .\tools\regress_all.ps1                 # 跑全部样本
#   .\tools\regress_all.ps1 -Quick          # 只跑 Godot + Twine（快，约 1 分钟）
#   .\tools\regress_all.ps1 -Samples @()    # 只跑指定的样本名
#
# 设计：
#  * 每个样本都是**真实游戏**，但只在临时副本上动手（regress_chain.ps1 负责）；
#  * 样本目录不存在就跳过（换机器/删了游戏也能跑）；
#  * 任一失败不会中断其它样本，最后统一退出码 = 失败数（0 表示全过）。
param(
    [string]$GtBoxExe = "",
    [switch]$Quick,
    [string[]]$Samples = @()
)

$ErrorActionPreference = 'Continue'
'function Say([string]$m) { Write-Host $m }' | Out-Null
function Say([string]$m) { Write-Host $m }

$chain = Join-Path $PSScriptRoot 'regress_chain.ps1'
if (-not (Test-Path $chain)) { Write-Host "找不到 regress_chain.ps1"; exit 1 }
if (-not $GtBoxExe) {
    $cand = @(
        (Join-Path $PSScriptRoot '..\src\GTBox.App\bin\Debug\net10.0-windows\GTBox.exe'),
        'H:\Game\Other\GTBox\GTBox.exe'
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    $GtBoxExe = $cand
}
if (-not $GtBoxExe) { Write-Host "找不到 GTBox.exe，用 -GtBoxExe 指定"; exit 1 }

# 样本清单：Name 用于筛选，Extra 传给 regress_chain
$all = @(
    @{ Name = 'Godot(pck)';   Engine = 'godot'; Game = 'E:\Other\Game\F95Zon\未玩\ponedec-pinkie';                                          Extra = @();                     Seconds = 8;  Quick = $true  },
    @{ Name = 'Twine(HTML)';  Engine = 'twine'; Game = 'E:\Other\Game\F95Zon\未玩\Ashfall RPG v0.6.4';                                    Extra = @();                     Seconds = 6;  Quick = $true  },
    @{ Name = 'Electron(asar)'; Engine = 'electron'; Game = 'E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64'; Extra = @('-Slim'); Seconds = 8; Quick = $false },
    @{ Name = 'MV(json)';     Engine = 'mv';    Game = 'E:\Other\Game\RPG\[RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3'; Extra = @('-Slim');              Seconds = 8;  Quick = $false },
    @{ Name = 'RenPy(rpy)';   Engine = 'renpy'; Game = (Join-Path $PSScriptRoot 'fixtures\renpy-sample');                                    Extra = @('-SkipLaunch');        Seconds = 0;  Quick = $false },
    @{ Name = 'MZ(json)';     Engine = 'mz';    Game = 'E:\Other\Game\RPG\[RPG.AI汉化.NTR] 樱子被夺走的故事 - 桜子寝取られ譚 Ver2.0';        Extra = @('-Slim');              Seconds = 8;  Quick = $false }
)

# 用 @() 包起来：只筛出一个时它会是单个 hashtable，.Count 会返回"键的个数"而不是 1
$picked = @($all | Where-Object {
    (($Samples.Count -eq 0) -or ($Samples -contains $_.Name)) -and
    ((-not $Quick) -or $_.Quick)
})

$results = @()
$failed = 0
Say ("样本 {0} 个，GTBox: {1}" -f $picked.Count, $GtBoxExe)
Say ("=" * 70)

foreach ($s in $picked) {
    $exists = Test-Path -LiteralPath $s.Game
    if (-not $exists) {
        Say ("-- {0}: 跳过（样本目录不存在）" -f $s.Name)
        $results += [pscustomobject]@{ 样本 = $s.Name; 结果 = '跳过'; 提取 = ''; 回写 = ''; 耗时 = ''; 说明 = '样本不存在' }
        continue
    }
    Say ("-- {0}：{1}" -f $s.Name, $s.Game)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $childArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $chain,
                   '-Game', $s.Game, '-GtBoxExe', $GtBoxExe, '-Engine', $s.Engine,
                   '-LaunchSeconds', "$($s.Seconds)") + $s.Extra
    $out = & powershell @childArgs 2>&1 | ForEach-Object { "$_" }
    $code = $LASTEXITCODE
    $sw.Stop()
    $out | Where-Object { $_ -match '^\s*(==|✅|X |❌|实际被改写|还原后|原游戏目录)' } | ForEach-Object { Say ("     " + $_.Trim()) }

    $extract = ($out | Select-String -Pattern '(?:提取|共) (\d+) 条' | Select-Object -Last 1)
    $seg = if ($extract) { [regex]::Match($extract.Line, '(?:提取|共) (\d+) 条').Groups[1].Value } else { '?' }
    $apply = ($out | Select-String -Pattern '已更新 (\d+) 个文件、(\d+) 处文本' | Select-Object -Last 1)
    $files = if ($apply) { $apply.Matches[0].Groups[1].Value } else { '?' }
    $texts = if ($apply) { $apply.Matches[0].Groups[2].Value } else { '?' }
    $ok = ($code -eq 0)
    if (-not $ok) { $failed++ }
    $note = if ($ok) { '' } else { ($out | Select-String -Pattern '^\s*(X |❌)' | Select-Object -Last 1 | ForEach-Object { $_.Line.Trim() }) }
    $results += [pscustomobject]@{
        样本 = $s.Name; 结果 = $(if ($ok) { '通过' } else { '失败' })
        提取 = $seg; 回写 = "$files 文件/$texts 处"
        耗时 = ('{0:N0}s' -f $sw.Elapsed.TotalSeconds); 说明 = $note
    }
}

Say ("=" * 70)
$results | Format-Table -AutoSize | Out-String | ForEach-Object { Say $_ }
$passed = @($results | Where-Object { $_.结果 -eq '通过' }).Count
Say ("汇总：通过 {0} / 失败 {1} / 跳过 {2}" -f $passed, $failed, ($results.Count - $passed - $failed))
exit $failed
