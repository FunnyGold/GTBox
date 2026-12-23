#requires -Version 5.1
<#
规则层负控自测（不启动 GTBox、不访问网络）。
验证门禁能抓：空白设置页（仅剩4个标题控件）、普通按钮/Edit/ComboBox高度偏离36、卡片/标题栏例外被误用、
非翻译中心多行框、横向溢出；同时验证合法例外可通过。
用法：powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\release-ui-smoke\test-uia-rules.ps1
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'uia-rules.ps1')
$spec = $script:UiaGateSpec
$results = New-Object System.Collections.ArrayList

function Add-Result {
    param([string]$Id, [bool]$Ok, [string]$Detail)
    [void]$results.Add([ordered]@{ id = $Id; ok = $Ok; detail = $Detail })
    if ($Ok) { Write-Host "[PASS] selftest $Id :: $Detail" } else { Write-Host "[FAIL] selftest $Id :: $Detail" }
}
function New-SynthEl {
    param([string]$Ct, [string]$Name = '', [string]$Aid = '', [double]$X = 0, [double]$Y = 0, [double]$W = 0, [double]$H = 0, [bool]$Offscreen = $false, [bool]$Enabled = $true, [string]$Cls = '', $Value = $null)
    return [pscustomobject]@{ ct = $Ct; name = $Name; aid = $Aid; cls = $Cls; enabled = $Enabled; offscreen = $Offscreen; rectValid = $true; x = $X; y = $Y; w = $W; h = $H; value = $Value }
}
function New-SynthSnapshot {
    param([int]$Page, [object[]]$Elements)
    return [pscustomobject]@{
        capturedAt = (Get-Date).ToString('o'); page = $Page; sectionIndex = $null; sectionName = ''; pid = 0; hwnd = '0x0'; title = 'GTBox synthetic'
        windowRect = [ordered]@{ left = 60; top = 60; right = 1160; bottom = 960; width = 1100; height = 900 }
        elementCount = @($Elements).Count; elements = @($Elements)
    }
}
function Get-TitlebarElements {
    return @(
        (New-SynthEl Button '折叠到任务栏' '' 1024 63 40 28),
        (New-SynthEl Button '放大或还原窗口' '' 1068 63 40 28),
        (New-SynthEl Button '关闭窗口' '' 1112 63 40 28)
    )
}
function Find-FailedId {
    param($Checks, [string]$Id)
    foreach ($c in @($Checks)) { if ([string]$c.id -eq $Id -and -not $c.ok) { return $true } }
    return $false
}

# 1) 合法例外：标题栏 40x28、卡片 60x32、滚动条窄按钮 8x29、普通 36px 控件
$els = @(Get-TitlebarElements)
$els += New-SynthEl Button '更多操作' 'CardMoreButton' 224 416 60 32
$els += New-SynthEl Button '收藏' 'CardFavoriteButton' 224 452 60 32
$els += New-SynthEl Button '隐藏' 'CardHideButton' 224 488 60 32
$els += New-SynthEl Button '' 'PageDown' 711 800 8 29
$els += New-SynthEl Button '测试连接' '' 490 796 84 36
$els += New-SynthEl Edit '' '' 490 391 301 36
$els += New-SynthEl ComboBox '' '' 490 304 618 36
$snap = New-SynthSnapshot -Page 0 -Elements $els
$g = Get-UiaSnapshotGeometry -Snapshot $snap
$ok = $g.ok -and $g.violations.Count -eq 0 -and $g.overflow.Count -eq 0 -and $g.exceptionCounts['titlebar-40x28'] -eq 3 -and $g.exceptionCounts['card-60x32'] -eq 3 -and $g.exceptionCounts['scrollbar-narrow'] -eq 1
Add-Result 'valid-exceptions-allowed' $ok ("ok={0} std={1} exceptions={2}" -f $g.ok, $g.standardControls, (($g.exceptionCounts.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ','))

# 2) 翻译中心列表内多行译文 Edit 36..96 合法
$els2 = @(Get-TitlebarElements)
$els2 += New-SynthEl Button '提取文本' '' 318 200 84 36
$els2 += New-SynthEl ListItem '原文' '' 319 779 490 61
$els2 += New-SynthEl ListItem '原文' '' 319 840 490 105
$els2 += New-SynthEl ListItem '原文' '' 319 945 490 108
$els2 += New-SynthEl Edit '' '' 550 785 177 49
$els2 += New-SynthEl Edit '' '' 550 846 177 93
$els2 += New-SynthEl Edit '' '' 550 951 177 96
$snap2 = New-SynthSnapshot -Page 1 -Elements $els2
$g2 = Get-UiaSnapshotGeometry -Snapshot $snap2
Add-Result 'translation-multiline-allowed' ($g2.ok -and [int]$g2.exceptionCounts['translation-multiline-36-96'] -eq 3) ("ok={0} multilineException={1} violations={2}" -f $g2.ok, $g2.exceptionCounts['translation-multiline-36-96'], $g2.violations.Count)

# 3) 普通按钮高度 35 必须 FAIL
$els3 = @(Get-TitlebarElements) + (New-SynthEl Button '普通按钮' '' 490 500 100 35) + (New-SynthEl Edit '' '' 490 600 200 36) + (New-SynthEl ComboBox '' '' 490 650 200 36)
$g3 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 4 -Elements $els3)
Add-Result 'reject-button-height-35' ((-not $g3.ok) -and $g3.violations.Count -eq 1 -and $g3.violations[0].ct -eq 'Button') ("ok={0} violations={1} reason={2}" -f $g3.ok, $g3.violations.Count, $(if ($g3.violations.Count -gt 0) { $g3.violations[0].reason } else { '' }))

# 4) ComboBox 高度 37、Edit 高度 34 必须 FAIL
$els4 = @(Get-TitlebarElements) + (New-SynthEl Button '普通按钮' '' 490 500 100 36) + (New-SynthEl Edit '' '' 490 600 200 34) + (New-SynthEl ComboBox '' '' 490 650 200 37)
$g4 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 4 -Elements $els4)
$badCts = @($g4.violations | ForEach-Object { $_.ct } | Sort-Object)
Add-Result 'reject-edit-34-and-combobox-37' ((-not $g4.ok) -and $g4.violations.Count -eq 2 -and ($badCts -contains 'Edit') -and ($badCts -contains 'ComboBox')) ("ok={0} violations={1} types={2}" -f $g4.ok, $g4.violations.Count, ($badCts -join ','))

# 5) 非翻译中心页的 Edit 高度 60 不属于多行译文例外，必须 FAIL
$els5 = @(Get-TitlebarElements) + (New-SynthEl Edit '术语译文' '' 490 500 200 60) + (New-SynthEl Button '普通按钮' '' 490 500 100 36) + (New-SynthEl ComboBox '' '' 490 600 200 36)
$g5 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 2 -Elements $els5)
Add-Result 'reject-multiline-on-wrong-page' ((-not $g5.ok) -and $g5.violations.Count -eq 1 -and $g5.violations[0].ct -eq 'Edit') ("ok={0} violations={1}" -f $g5.ok, $g5.violations.Count)

# 6) 翻译中心搜索框（不在列表行内）高度 60 不合法
$els6 = @(Get-TitlebarElements) + (New-SynthEl Edit '搜索原文或译文' 'TranslateSearchBox' 618 601 200 60) + (New-SynthEl ListItem '原文' '' 319 682 490 48) + (New-SynthEl Edit '' '' 550 689 177 36) + (New-SynthEl ComboBox '' '' 490 300 112 36)
$snap6 = New-SynthSnapshot -Page 1 -Elements $els6
$g6 = Get-UiaSnapshotGeometry -Snapshot $snap6
Add-Result 'reject-multiline-outside-list' ((-not $g6.ok) -and $g6.violations.Count -eq 1 -and $g6.violations[0].aid -eq 'TranslateSearchBox') ("ok={0} violations={1}" -f $g6.ok, $g6.violations.Count)

# 7) 卡片按钮高度 31 即使 Aid 正确也必须 FAIL（必须60x32）
$els7 = @(Get-TitlebarElements) + (New-SynthEl Button '更多操作' 'CardMoreButton' 224 416 60 31) + (New-SynthEl Button '普通按钮' '' 490 500 100 36) + (New-SynthEl Edit '' '' 490 600 200 36) + (New-SynthEl ComboBox '' '' 490 650 200 36)
$g7 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 0 -Elements $els7)
Add-Result 'reject-card-60x31' ((-not $g7.ok) -and $g7.violations.Count -eq 1 -and $g7.violations[0].aid -eq 'CardMoreButton') ("ok={0} violations={1}" -f $g7.ok, $g7.violations.Count)

# 8) 标题栏名字正确但 40x29 不是合法例外
$els8 = @(
    (New-SynthEl Button '折叠到任务栏' '' 1024 63 40 28),
    (New-SynthEl Button '放大或还原窗口' '' 1068 63 40 28),
    (New-SynthEl Button '关闭窗口' '' 1112 63 40 29),
    (New-SynthEl Button '普通按钮' '' 490 500 100 36),
    (New-SynthEl Edit '' '' 490 600 200 36),
    (New-SynthEl ComboBox '' '' 490 650 200 36)
)
$g8 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 0 -Elements $els8)
Add-Result 'reject-titlebar-40x29' ((-not $g8.ok) -and $g8.violations.Count -eq 1 -and $g8.violations[0].name -eq '关闭窗口') ("ok={0} violations={1}" -f $g8.ok, $g8.violations.Count)

# 9) 横向越界必须 FAIL，并打印 x+w 与窗口右缘
$els9 = @(Get-TitlebarElements) + (New-SynthEl Button '贴边按钮' '' 1060 500 100 36) + (New-SynthEl Button '越界按钮' 'OverflowBtn' 1063 600 100 36) + (New-SynthEl Edit '' '' 490 650 200 36) + (New-SynthEl ComboBox '' '' 490 700 200 36)
$g9 = Get-UiaSnapshotGeometry -Snapshot (New-SynthSnapshot -Page 0 -Elements $els9)
$overIds = @($g9.overflow | ForEach-Object { $_.aid })
Add-Result 'reject-horizontal-overflow' ((-not $g9.ok) -and $g9.overflow.Count -eq 1 -and $overIds -contains 'OverflowBtn' -and $g9.violations.Count -eq 0) ("ok={0} overflow={1} ids={2} atRightEdgeW1060Passed={3}" -f $g9.ok, $g9.overflow.Count, ($overIds -join ','), ($overIds -notcontains ''))

# 10) 回归模型：页面4仅剩 4 个标题栏/命令面板控件（1.87.17 空白设置事故），页面门槛必须 FAIL
$els10 = @(Get-TitlebarElements) + (New-SynthEl Button '命令面板 Ctrl+K' '' 84 904 130 36)
$snap10 = New-SynthSnapshot -Page 4 -Elements $els10
$g10 = Get-UiaSnapshotGeometry -Snapshot $snap10
$p10 = Test-UiaPageGate -Snapshot $snap10 -Geometry $g10 -PageNumber 4 -Spec $spec -VersionText '1.87.18'
$s10 = Test-UiaSectionGate -Snapshot $snap10 -Geometry $g10 -Index 0 -Invoked $true -Spec $spec -ExpectedDataDir 'C:\Temp\iso'
$countFail = Find-FailedId -Checks $p10.checks -Id 'visible-count'
$keyFail = Find-FailedId -Checks $p10.checks -Id 'key-texts'
$paneFail = Find-FailedId -Checks $s10.checks -Id 'pane-ops'
$nonNavFail = Find-FailedId -Checks $s10.checks -Id 'non-nav-ops'
Add-Result 'blank-settings-4-controls-rejected' ((-not $p10.ok) -and $countFail -and $keyFail -and (-not $s10.ok) -and $paneFail -and $nonNavFail) ("page4Ok={0} visibleCount={1} visible-check-failed={2} keyTextCheck-failed={3} section0Ok={4} paneOps={5} paneOpsCheck-failed={6}" -f $p10.ok, $g10.visibleCount, $countFail, $keyFail, $s10.ok, $s10.stats.paneInteractiveCount, $paneFail)

# 11) 更隐蔽回归模型：侧栏/标题栏仍完整存在，但设置内容区为空；必须由内容门槛抓住
$els11 = @(Get-TitlebarElements)
$els11 += New-SynthEl Button '命令面板 Ctrl+K' '' 84 904 130 36
$si = 0
foreach ($nm in @('翻译引擎', '运行参数', '数据与备份', '外观与字体', '本地服务')) {
    $els11 += New-SynthEl Button $nm '' 318 (239 + $si * 42) 132 36
    $si++
}
$els11 += New-SynthEl Text 'SETTINGS · 设置' '' 318 120 812 13
$els11 += New-SynthEl Text '设置' '' 318 137 812 50
$els11 += New-SynthEl Text '翻译引擎、运行参数、数据与备份、外观字体、本地服务。' '' 318 189 812 16
$snap11 = New-SynthSnapshot -Page 4 -Elements $els11
$g11 = Get-UiaSnapshotGeometry -Snapshot $snap11
$p11 = Test-UiaPageGate -Snapshot $snap11 -Geometry $g11 -PageNumber 4 -Spec $spec -VersionText '1.87.18'
$s11 = Test-UiaSectionGate -Snapshot $snap11 -Geometry $g11 -Index 0 -Invoked $true -Spec $spec -ExpectedDataDir 'C:\Temp\iso'
Add-Result 'sidebar-only-settings-rejected' ((-not $p11.ok) -and (-not $s11.ok) -and (Find-FailedId -Checks $p11.checks -Id 'key-texts') -and (Find-FailedId -Checks $s11.checks -Id 'pane-ops')) ("page4Ok={0} keyTextCheck-failed={1}; section0Ok={2} paneOps={3} paneCheck-failed={4} nonNav={5}" -f $p11.ok, (Find-FailedId -Checks $p11.checks -Id 'key-texts'), $s11.ok, $s11.stats.paneInteractiveCount, (Find-FailedId -Checks $s11.checks -Id 'pane-ops'), $s11.stats.nonNavInteractiveCount)

# 12) 合法最小设置页4初始（50+ 可见元素、五节按钮、默认引擎字段）应通过页面门槛
$els12 = @(Get-TitlebarElements)
$els12 += New-SynthEl Button '命令面板 Ctrl+K' '' 84 904 130 36
$si = 0
foreach ($nm in @('翻译引擎', '运行参数', '数据与备份', '外观与字体', '本地服务')) {
    $els12 += New-SynthEl Button $nm '' 318 (239 + $si * 42) 132 36
    $si++
}
foreach ($tx in @('SETTINGS · 设置', '设置', '翻译引擎、运行参数、数据与备份、外观字体、本地服务。', '翻译引擎', 'API Key', '接口地址（Base URL）', '测试连接', '获取模型', '检查主备连通性')) {
    $els12 += New-SynthEl Text $tx '' 490 257 618 16
}
$els12 += New-SynthEl ComboBox '' '' 490 304 618 36
for ($i = 0; $i -lt 8; $i++) { $els12 += New-SynthEl Edit '' '' 490 (345 + $i * 40) 301 36 }
foreach ($bn in @('测试连接', '获取模型', '检查主备连通性', '局域网预设', '恢复默认参数')) { $els12 += New-SynthEl Button $bn '' 490 796 84 36 }
$els12 += New-SynthEl CheckBox '关闭模型的思考过程（并非所有模型都支持）' '' 490 573 618 16
$els12 += New-SynthEl CheckBox '允许此引擎参与备用回退链（取消勾选则回退时跳过它）' '' 490 596 618 17
$els12 += New-SynthEl CheckBox '允许回退到可能产生额外费用的引擎（默认关）' '' 490 748 618 16
for ($i = 0; $i -lt 20; $i++) { $els12 += New-SynthEl Text '填充可见文本' '' 490 (830 + $i * 15) 618 14 }
$snap12 = New-SynthSnapshot -Page 4 -Elements $els12
$g12 = Get-UiaSnapshotGeometry -Snapshot $snap12
$p12 = Test-UiaPageGate -Snapshot $snap12 -Geometry $g12 -PageNumber 4 -Spec $spec -VersionText '1.87.18'
$fails12 = @($p12.checks | Where-Object { -not $_.ok } | ForEach-Object { "$($_.id):$($_.detail)" })
Add-Result 'complete-settings-page-accepted' ($p12.ok -and $g12.ok) ("visible={0} pageGateOk={1} fails={2}" -f $g12.visibleCount, $p12.ok, ($fails12 -join ' | '))

# 13) 翻译中心新规则：统一导入译文/导出译文必需；旧格式快捷入口、四步流水线与翻译并导出 JSON 禁用。
$basePage1 = @(Get-TitlebarElements)
$basePage1 += New-SynthEl Text 'TRANSLATION · 翻译' '' 318 120 492 15
$basePage1 += New-SynthEl Text '翻译中心' '' 318 139 492 15
$basePage1 += New-SynthEl Button '提取文本' '' 318 218 84 36
$basePage1 += New-SynthEl Button '开始翻译' '' 410 218 84 36
$basePage1 += New-SynthEl Button '导入译文' '' 900 150 96 36
$basePage1 += New-SynthEl Button '导出译文' '' 1004 150 96 36
$basePage1 += New-SynthEl Edit '搜索原文或译文' '' 318 560 280 36
$basePage1 += New-SynthEl ComboBox 'OCR语言' '' 700 560 180 36
for ($li = 0; $li -lt 3; $li++) {
    $ly = 779 + $li * 61
    $basePage1 += New-SynthEl ListItem '原文' '' 319 $ly 490 61
    $basePage1 += New-SynthEl Edit '' '' 550 ($ly + 6) 177 49
}
$snapP1 = New-SynthSnapshot -Page 1 -Elements $basePage1
$gP1 = Get-UiaSnapshotGeometry -Snapshot $snapP1
$pP1 = Test-UiaPageGate -Snapshot $snapP1 -Geometry $gP1 -PageNumber 1 -Spec $spec
$failsP1 = @($pP1.checks | Where-Object { -not $_.ok } | ForEach-Object { "$($_.id):$($_.detail)" })
Add-Result 'page1-unified-transfer-accepted' ($pP1.ok -and (@($pP1.checks | Where-Object { $_.id -eq 'legacy-export-entries-absent' }).Count -eq 1) -and (@($pP1.checks | Where-Object { $_.id -eq 'legacy-steps-and-translate-export-absent' }).Count -eq 1)) ("checks={0} visible={1} fails={2}" -f @($pP1.checks).Count, $gP1.visibleCount, ($failsP1 -join ' | '))

$legacyEntriesEls = @($basePage1) + (New-SynthEl Button '导出CSV' '' 318 430 88 36) + (New-SynthEl Button '导出完整JSON' '' 410 430 110 36) + (New-SynthEl Button '导出翻译记忆术语资产包' '' 530 430 150 36) + (New-SynthEl Text '导出资产包…' '' 530 440 100 16) + (New-SynthEl Button '仅导出已译 JSON' '' 700 430 110 36) + (New-SynthEl Text '导入译文…' '' 700 470 96 16)
$snapLegacyEntries = New-SynthSnapshot -Page 1 -Elements $legacyEntriesEls
$pLegacyEntries = Test-UiaPageGate -Snapshot $snapLegacyEntries -Geometry (Get-UiaSnapshotGeometry -Snapshot $snapLegacyEntries) -PageNumber 1 -Spec $spec
$entryCheck = @($pLegacyEntries.checks | Where-Object { $_.id -eq 'legacy-export-entries-absent' })[0]
Add-Result 'page1-legacy-export-entries-rejected' ((-not $pLegacyEntries.ok) -and $null -ne $entryCheck -and (-not $entryCheck.ok) -and ($entryCheck.detail -match '导出CSV') -and ($entryCheck.detail -match '导出完整JSON') -and ($entryCheck.detail -match '导出资产包') -and ($entryCheck.detail -match '仅导出已译JSON') -and ($entryCheck.detail -match '导入译文…')) ("ok={0} detail={1}" -f $pLegacyEntries.ok, $(if ($entryCheck) { $entryCheck.detail } else { '<missing>' }))

$legacyFlowEls = @($basePage1) + (New-SynthEl Button '翻译并导出 JSON' '' 994 150 136 36) + (New-SynthEl Text '01 提取' '' 332 466 167 21) + (New-SynthEl Text '02 翻译' '' 535 466 167 21) + (New-SynthEl Text '03 导出 JSON' '' 740 468 163 21) + (New-SynthEl Text '04 运行（注入）' '' 943 468 171 21)
$snapLegacyFlow = New-SynthSnapshot -Page 1 -Elements $legacyFlowEls
$pLegacyFlow = Test-UiaPageGate -Snapshot $snapLegacyFlow -Geometry (Get-UiaSnapshotGeometry -Snapshot $snapLegacyFlow) -PageNumber 1 -Spec $spec
$flowCheck = @($pLegacyFlow.checks | Where-Object { $_.id -eq 'legacy-steps-and-translate-export-absent' })[0]
Add-Result 'page1-legacy-flow-steps-rejected' ((-not $pLegacyFlow.ok) -and $null -ne $flowCheck -and (-not $flowCheck.ok) -and ($flowCheck.detail -match '翻译并导出JSON') -and ($flowCheck.detail -match '01提取') -and ($flowCheck.detail -match '02翻译') -and ($flowCheck.detail -match '03导出JSON') -and ($flowCheck.detail -match '04运行')) ("ok={0} detail={1}" -f $pLegacyFlow.ok, $(if ($flowCheck) { $flowCheck.detail } else { '<missing>' }))

$oldPage1 = @(Get-TitlebarElements) + (New-SynthEl Button '提取文本' '' 318 218 84 36) + (New-SynthEl Button '开始翻译' '' 410 218 84 36) + (New-SynthEl Button '导入译文' '' 719 218 96 36) + (New-SynthEl Text '导入译文…' '' 735 228 64 16) + (New-SynthEl Button '导出CSV' '' 823 218 88 36) + (New-SynthEl Edit '搜索原文或译文' '' 318 560 280 36) + (New-SynthEl ComboBox 'OCR语言' '' 700 560 180 36) + (New-SynthEl ListItem '原文' '' 319 779 490 61) + (New-SynthEl Edit '' '' 550 785 177 49)
$snapOldP1 = New-SynthSnapshot -Page 1 -Elements $oldPage1
$pOldP1 = Test-UiaPageGate -Snapshot $snapOldP1 -Geometry (Get-UiaSnapshotGeometry -Snapshot $snapOldP1) -PageNumber 1 -Spec $spec
Add-Result 'old-page1-without-export-translation-rejected' ((-not $pOldP1.ok) -and (Find-FailedId -Checks $pOldP1.checks -Id 'key-texts') -and (Find-FailedId -Checks $pOldP1.checks -Id 'legacy-export-entries-absent')) ("page1Ok={0} keyTextsFailed={1} legacyEntriesFailed={2}" -f $pOldP1.ok, (Find-FailedId -Checks $pOldP1.checks -Id 'key-texts'), (Find-FailedId -Checks $pOldP1.checks -Id 'legacy-export-entries-absent'))

$failed = @($results | Where-Object { -not $_.ok })
$total = $results.Count; $passed = $total - $failed.Count
Write-Host ("SELFTEST RESULT: {0} ({1}/{2} passed)" -f $(if ($failed.Count -eq 0) { 'PASS' } else { 'FAIL' }), $passed, $total)
if ($failed.Count -gt 0) { exit 1 } else { exit 0 }
