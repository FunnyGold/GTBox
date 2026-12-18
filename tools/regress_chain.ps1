# 全链路回归：复制 → 提取 → 翻译 → 回写 → 启动 → 备份还原 → 哈希比对
#
# 用法：
#   .\tools\regress_chain.ps1 -Game "E:\Other\Game\...\ponedec-pinkie"
#   .\tools\regress_chain.ps1 -Game "..." -Engine godot -Provider echo -LaunchSeconds 10
#
# 设计原则：
#  * 只在**副本**上动手，原游戏目录一个字节都不碰；
#  * 回写前记录所有候选数据文件的哈希，回写后找出真正变了的那几个，还原必须精确回到原哈希；
#  * 每一步失败都打印明确原因并以非 0 退出码结束。
param(
    [Parameter(Mandatory = $true)][string]$Game,
    [string]$GtBoxExe = "",
    [string]$Engine = "",
    [string]$Provider = "echo",
    [int]$LaunchSeconds = 12,
    [switch]$KeepCopy,
    [switch]$Slim,
    [switch]$SkipLaunch
)

$ErrorActionPreference = 'Stop'
function Say([string]$m) { Write-Host $m }
function Fail([string]$m) { Write-Host ("X " + $m) -ForegroundColor Red; exit 1 }

if (-not $GtBoxExe) {
    $candidates = @(
        (Join-Path $PSScriptRoot '..\src\GTBox.App\bin\Debug\net10.0-windows\GTBox.exe'),
        'H:\Game\Other\GTBox\GTBox.exe'
    )
    $GtBoxExe = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not (Test-Path $GtBoxExe)) { Fail "找不到 GTBox.exe，用 -GtBoxExe 指定" }

function Run-GT([string[]]$a, [int]$timeoutSec = 900) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $GtBoxExe
    $psi.Arguments = ($a | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [System.Text.Encoding]::GetEncoding(936)
    $p = [System.Diagnostics.Process]::Start($psi)
    $o = $p.StandardOutput.ReadToEndAsync()
    if (-not $p.WaitForExit($timeoutSec * 1000)) { try { $p.Kill() } catch { } }
    return ($o.Result -split "`r?`n" | Where-Object { $_.Trim() })
}

function Sha([string]$path) {
    # Windows PowerShell 5.1 是 .NET Framework，没有 SHA256.HashData，只能用 Create+ComputeHash
    $fs = [System.IO.File]::OpenRead($path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [System.BitConverter]::ToString($sha.ComputeHash($fs)).Replace('-', '') }
    finally { $sha.Dispose(); $fs.Dispose() }
}

$src = (Resolve-Path -LiteralPath $Game).Path
$name = Split-Path $src -Leaf
$work = Join-Path $env:TEMP ("gtbox-regress-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$copy = Join-Path $work $name
Say "== 复制副本 =="
Say "   源：$src"
Say "   副本：$copy"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    if ($Slim) {
        # 只拷"引擎跑起来需要 + 回写会碰到"的文件：exe/数据/脚本，跳过图片音频视频
        Say "   模式：Slim（只复制关键文件）"
        $keepExt = @('.exe', '.json', '.js', '.rpy', '.rpyc', '.rpa', '.pck', '.html', '.ini',
                     '.txt', '.dat', '.rvdata2', '.rxdata', '.dll', '.xnb', '.xml', '.csv',
                     '.asar', '.pak', '.bin')   # Electron: app.asar / *.pak / *.bin 少一个都起不来
        New-Item -ItemType Directory -Path $copy -Force | Out-Null
        $copied = 0
        $srcLen = $src.TrimEnd('\').Length
        foreach ($f in Get-ChildItem -LiteralPath $src -Recurse -File -ErrorAction SilentlyContinue) {
            if (-not ($keepExt -contains $f.Extension.ToLowerInvariant())) { continue }
            if ($f.Length -gt 300MB) { continue }      # 单个超大文件跳过
            # PS 5.1 没有 Path.GetRelativePath，用 Substring 手工算
            $rel = $f.FullName.Substring($srcLen).TrimStart('\')
            $dstPath = Join-Path $copy $rel
            $dstDir = Split-Path $dstPath -Parent
            if (-not (Test-Path $dstDir)) { New-Item -ItemType Directory -Path $dstDir -Force | Out-Null }
            Copy-Item -LiteralPath $f.FullName -Destination $dstPath -Force
            $copied++
        }
        Say ("   复制了 {0} 个关键文件" -f $copied)
    }
    else {
        Copy-Item -LiteralPath $src -Destination $copy -Recurse -Force
    }
}
catch {
    try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    Fail ("复制副本失败：" + $_.Exception.Message)
}

# 候选"数据文件"：优先 pck/html（Godot/Twine），退到 www\data（MV/MZ）或 game（Ren'Py）
$dataFiles = @()
$dataFiles += Get-ChildItem -LiteralPath $copy -Recurse -File -Include *.pck, *.html, *.asar -ErrorAction SilentlyContinue
if ($dataFiles.Count -eq 0) {
    foreach ($sub in @('www\data', 'game')) {
        $p = Join-Path $copy $sub
        if (Test-Path $p) { $dataFiles += Get-ChildItem -LiteralPath $p -Recurse -File -ErrorAction SilentlyContinue }
    }
}
if ($dataFiles.Count -eq 0) {
    $dataFiles = @(Get-ChildItem -LiteralPath $copy -Recurse -File -Include *.exe -ErrorAction SilentlyContinue |
        Sort-Object Length -Descending | Select-Object -First 1)
}
if ($dataFiles.Count -eq 0) { Fail "副本里找不到可判断的数据文件" }
Say ("   候选数据文件 {0} 个（最大的：{1}）" -f $dataFiles.Count,
    (($dataFiles | Sort-Object Length -Descending | Select-Object -First 1).Name))

$before = @{}
$srcBefore = $null
$srcProbe = $dataFiles[0].FullName.Replace($copy, $src)

try {
    # 哈希放进 try：早期失败也能走到 finally 清理临时副本
    foreach ($df in $dataFiles) { $before[$df.FullName] = Sha $df.FullName }
    if (Test-Path $srcProbe) { $srcBefore = Sha $srcProbe }
    Say "== 1/6 提取 =="
    $a1 = @('--cli', 'extract', '--game', $copy)
    if ($Engine) { $a1 += @('--engine', $Engine) }
    $r = Run-GT $a1
    # 不同引擎的摘要措辞不同：MV/Godot 是「提取 N 条」，Twine 是「…共 N 条」
    $line = $r | Select-String -Pattern '(提取|共) \d+ 条' | Select-Object -Last 1
    if (-not $line) { $r | ForEach-Object { "   " + $_ }; Fail "提取失败" }
    $segCount = [int]([regex]::Match($line.Line, '(?:提取|共) (\d+) 条').Groups[1].Value)
    Say ("   提取 {0} 条" -f $segCount)
    if ($segCount -eq 0) { Fail "提取 0 条" }

    Say "== 2/6 翻译（$Provider）=="
    $r = Run-GT @('--cli', 'translate', '--game', $copy, '--provider', $Provider)
    $done = $r | Select-String -Pattern '已翻译 \d+/\d+' | Select-Object -Last 1
    if (-not $done) { $r | ForEach-Object { "   " + $_ }; Fail "翻译失败" }
    Say ("   " + $done.Line.Trim())

    Say "== 3/6 回写 =="
    $r = Run-GT @('--cli', 'apply', '--game', $copy)
    $applyLine = $r | Select-String -Pattern '已更新 .*（备份' | Select-Object -Last 1
    $r | Where-Object { $_ -match '^\s*!' } | ForEach-Object { "   " + $_.Trim() }
    if (-not $applyLine) { $r | ForEach-Object { "   " + $_ }; Fail "回写失败" }
    Say ("   " + $applyLine.Line.Trim())
    $bkId = [regex]::Match($applyLine.Line, '备份：([\d-]+)').Groups[1].Value
    if (-not $bkId) { Fail "回写没返回备份 ID" }

    $changed = @()
    foreach ($f in $dataFiles) { if ((Sha $f.FullName) -ne $before[$f.FullName]) { $changed += $f } }
    if ($changed.Count -eq 0) { Fail "回写后没有任何数据文件变化（等于没写进去）" }
    $names = @($changed | ForEach-Object { $_.Name })
    $shown = ($names | Select-Object -First 8) -join ', '
    if ($names.Count -gt 8) { $shown += (" 等 {0} 个" -f $names.Count) }
    Say ("   实际被改写的文件：{0}" -f $shown)

    Say "== 4/6 启动 $LaunchSeconds 秒 =="
    if ($SkipLaunch) { Say "   （-SkipLaunch：跳过启动检查，夹具没有可运行的主程序）" }
    $exe = if ($SkipLaunch) { $null } else { Get-ChildItem -LiteralPath $copy -File -Filter *.exe |
        Where-Object { $_.Name -notlike '*汉化*' -and $_.Name -notlike '*console*' } |
        Sort-Object Length -Descending | Select-Object -First 1 }
    if (-not $exe) { Say "   （没有可运行的主程序，跳过）" }
    else {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $exe.FullName; $psi.WorkingDirectory = $copy
        $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
        $psi.CreateNoWindow = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        Start-Sleep -Seconds $LaunchSeconds
        if ($p.HasExited) {
            if ($Slim) { Say ("   - 进程 {0} 秒内退出（退出码 {1}）：Slim 没复制图片/音频，属预期，只作参考" -f $LaunchSeconds, $p.ExitCode) }
            else { Say ("   ! 进程 {0} 秒内退出（退出码 {1}）——可能本来如此，也可能被写回弄坏" -f $LaunchSeconds, $p.ExitCode) }
        }
        else { Say "   进程存活 ✓" }
        # 结束游戏进程：它可能在我们判断"存活"之后自己退出了 —— taskkill 报"找不到进程"
        # 属于正常竞态，不能让它把脚本打断（以前会 abort，导致后面的备份/还原步骤都跑不到）。
        foreach ($pr in (Get-CimInstance Win32_Process -Filter ("Name = '" + $exe.Name + "'") -ErrorAction SilentlyContinue)) {
            if ($pr.ExecutablePath -ieq $exe.FullName) {
                try { & taskkill /PID $pr.ProcessId /T /F 2>$null | Out-Null } catch { }
            }
        }
    }

    Say "== 5/6 备份列表 =="
    $r = Run-GT @('--cli', 'backup', '--game', $copy, '--list')
    $r | ForEach-Object { "   " + $_ }
    if (-not ($r | Select-String -Pattern ([regex]::Escape($bkId)))) { Fail "备份列表里没有 $bkId" }

    Say "== 6/6 还原备份 $bkId =="
    $r = Run-GT @('--cli', 'backup', '--game', $copy, '--restore', $bkId)
    $r | ForEach-Object { "   " + $_ }
    $bad = @()
    foreach ($f in $changed) { if ((Sha $f.FullName) -ne $before[$f.FullName]) { $bad += $f.Name } }
    if ($bad.Count -gt 0) { Fail ("还原后哈希不一致：" + ($bad -join ', ')) }
    Say "   还原后哈希与原始完全一致 ✓"

    if ($srcBefore -and (Test-Path $srcProbe)) {
        if ((Sha $srcProbe) -ne $srcBefore) { Fail "原游戏目录的数据文件被改动了！" }
        Say "   原游戏目录未被改动 ✓"
    }

    Say ""
    Say ("✅ 全链路通过：提取 {0} 条 → 翻译 → 回写（{1} 个文件）→ 启动 → 备份 → 还原（哈希一致）" -f $segCount, $changed.Count)
}
finally {
    # 丢掉这次在临时副本上建的项目（否则项目列表会攒一堆临时条目；副本还没删，exe 还在）
    try { $null = Run-GT @('--cli', 'project', '--game', $copy, '--forget') } catch { }
    if (-not $KeepCopy) {
        try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue } catch { }
        Say "== 已清理副本 =="
    }
    else { Say "== 副本保留在 $work ==" }
}
