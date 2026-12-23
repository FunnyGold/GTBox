#requires -Version 5.1
<#
GTBox 发布质量门禁：纯规则评估层（只根据 UIA 快照判断，不启动进程、不访问网络）。
由 run-release-ui-smoke.ps1 点源加载，也可被 test-uia-rules.ps1 用于负控自测。
#>

$script:UiaGateSpec = [ordered]@{
    standardHeight      = 36.0
    heightTolerance     = 0.6
    overflowTolerance   = 2.0
    titleBarWidth       = 40.0
    titleBarHeight      = 28.0
    titleBarNames       = @('折叠到任务栏', '放大或还原窗口', '关闭窗口')
    cardWidth           = 60.0
    cardHeight          = 32.0
    cardAids            = @('CardMoreButton', 'CardFavoriteButton', 'CardHideButton')
    scrollbarMaxWidth   = 15.0
    scrollbarGutter     = 24.0
    # 翻译中心只保留统一的「导入译文」「导出译文」；旧格式快捷入口/四步流水线/翻译并导出 JSON 不得再出现在可见文字里。
    translationForbiddenEntries = @(
        '导出CSV', '导出JSONL', '导出分片', '导出完整JSON', '导出资产包', '导入资产包',
        '导出汉化补丁', '导入汉化补丁', '仅导出已译JSON', '导入译文…'
    )
    translationForbiddenFlow = @(
        '翻译并导出JSON', '01提取', '02翻译', '03导出JSON', '04运行'
    )
    multilinePage       = 1
    multilineMinHeight  = 36.0
    multilineMaxHeight  = 96.0
    settingsMinVisible  = 50
    updateMinVisible    = 80
    # 左栏五节：门槛同时检查“仅内容面板内操作控件”和“非左栏全部在屏操作控件（含标题栏）”。
    # 这样既满足任务示例（>=15/30/8/8/6），也能在页面仍保留侧栏/标题栏但内容区变空时 FAIL。
    sections = @(
        [ordered]@{
            key = 'engine'; name = '翻译引擎'; paneMinOps = 15; nonNavMinOps = 15
            textGroups = @(
                @('翻译引擎'), @('API Key'), @('接口地址（Base URL）'), @('测试连接'), @('获取模型'), @('检查主备连通性')
            )
            controlMins = [ordered]@{ ComboBox = 1; Edit = 6; Button = 5; CheckBox = 2 }
        },
        [ordered]@{
            key = 'runtime'; name = '运行参数'; paneMinOps = 30; nonNavMinOps = 30
            textGroups = @(
                @('运行参数'), @('并发请求数'), @('请求超时'), @('失败重试次数'), @('每批条数'),
                @('提取与导出选项'), @('Unity / XUnity 安装选项'), @('悬浮面板快捷键')
            )
            controlMins = [ordered]@{ ComboBox = 1; Edit = 10; Button = 10; CheckBox = 10 }
        },
        [ordered]@{
            key = 'data'; name = '数据与备份'; paneMinOps = 6; nonNavMinOps = 8
            textGroups = @(
                @('数据与备份'), @('数据目录'), @('回写前自动备份'), @('备份保留份数'), @('清空缓存')
            )
            controlMins = [ordered]@{ Edit = 2; Button = 3; CheckBox = 1 }
        },
        [ordered]@{
            key = 'appearance'; name = '外观与字体'; paneMinOps = 7; nonNavMinOps = 8
            textGroups = @(
                @('外观与字体'), @('MV/MZ 字体修复'), @('字号'), @('应用字体修复'), @('还原字体'), @('重新检测'), @('游戏库封面')
            )
            controlMins = [ordered]@{ Edit = 2; Button = 4; CheckBox = 1 }
        },
        [ordered]@{
            key = 'server'; name = '本地服务'; paneMinOps = 4; nonNavMinOps = 6
            textGroups = @(
                @('本地服务'), @('端口'), @('启动服务', '停止服务'), @('实时补译'), @('127.0.0.1')
            )
            controlMins = [ordered]@{ Edit = 1; Button = 2; CheckBox = 1 }
        }
    )
}

function New-UiaCheck {
    param([string]$Id, [bool]$Ok, [string]$Detail = '')
    return [ordered]@{ id = $Id; ok = $Ok; detail = $Detail }
}

function Test-UiaApprox {
    param([double]$Value, [double]$Target, [double]$Tolerance)
    return ([math]::Abs($Value - $Target) -le $Tolerance)
}

function Get-UiaVisibleElements {
    param($Snapshot)
    $visible = @($Snapshot.elements | Where-Object {
        $e = $_
        (-not [bool]$e.offscreen) -and ([double]$e.w -gt 0) -and ([double]$e.h -gt 0) -and
        (-not [double]::IsInfinity([double]$e.x)) -and (-not [double]::IsNaN([double]$e.x))
    })
    # Windows 原生 ToolTip/Popup 是独立顶层窗口，不属于 GTBox 布局；鼠标停留时会临时出现在快照里，排除它及其同名文本子节点。
    $tooltipNames = @($visible | Where-Object { [string]$_.ct -eq 'ToolTip' } | ForEach-Object { [string]$_.name })
    return @($visible | Where-Object {
        $ct = [string]$_.ct
        if ($ct -eq 'ToolTip' -or ($ct -eq 'Window' -and [string]$_.cls -eq 'Popup')) { return $false }
        if ($ct -eq 'Text' -and ([string]$_.name -in $tooltipNames)) { return $false }
        return $true
    })
}

function Test-UiaIsSidebarZone {
    param($Element, $WindowRect)
    return (([double]$Element.x -lt ([double]$WindowRect.left + 240.0)) -and ([double]$Element.y -gt ([double]$WindowRect.top + 100.0)))
}

function Test-UiaIsSectionPaneZone {
    param($Element, $WindowRect)
    return (([double]$Element.x -ge ([double]$WindowRect.left + 400.0)) -and ([double]$Element.y -ge ([double]$WindowRect.top + 160.0)))
}

function Test-UiaIsScrollbarLike {
    param($Element, $WindowRect)
    $ct = [string]$Element.ct
    if ($ct -eq 'ScrollBar' -or $ct -eq 'Thumb') { return $true }
    # 规格例外：滚动条窄滑块/翻页 RepeatButton 宽度 <15px（按任务门槛以宽度<15 判定，不要求贴右缘）。
    if ($ct -eq 'Button' -and [double]$Element.w -lt 15.0) { return $true }
    if (([string]$Element.cls -match 'ScrollBar|Thumb') -and [double]$Element.w -lt 15.0) { return $true }
    return $false
}

function Get-UiaInteractiveElements {
    # 真正的操作控件：Button / Edit / ComboBox / CheckBox。
    # 窄于 15px 的滚动条 RepeatButton（UIA 常报 ControlType=Button, AutomationId=PageUp/PageDown）不当作操作控件。
    param($VisibleElements, $WindowRect)
    $out = New-Object System.Collections.ArrayList
    foreach ($e in $VisibleElements) {
        if ([string]$e.ct -notin @('Button', 'Edit', 'ComboBox', 'CheckBox')) { continue }
        if ([string]$e.ct -eq 'Button' -and [double]$e.w -lt 15.0) { continue }
        [void]$out.Add($e)
    }
    return @($out.ToArray())
}

function Get-UiaEditByName {
    param($Elements, [string]$Name)
    foreach ($e in $Elements) {
        if ([string]$e.ct -eq 'Edit' -and [string]$e.name -eq $Name) { return $e }
    }
    return $null
}

function Test-UiaEditInTranslationList {
    param($Element, $Snapshot, $Spec, $WindowRect)
    if ([int]$Snapshot.page -ne [int]$Spec.multilinePage) { return $false }
    if ([string]$Element.ct -ne 'Edit') { return $false }
    $cx = [double]$Element.x + ([double]$Element.w / 2.0)
    $cy = [double]$Element.y + ([double]$Element.h / 2.0)
    foreach ($li in $Snapshot.elements) {
        if ([string]$li.ct -ne 'ListItem') { continue }
        if ([double]$li.x -lt ([double]$WindowRect.left + 240.0)) { continue } # 排除左侧全局导航
        if ([double]$li.w -lt 300.0 -or [double]$li.w -gt 900.0) { continue }
        if ([double]$li.h -lt 36.0) { continue }
        $lx = [double]$li.x; $ly = [double]$li.y; $lw = [double]$li.w; $lh = [double]$li.h
        if ($cx -ge ($lx - 2.0) -and $cx -le ($lx + $lw + 2.0) -and $cy -ge ($ly - 3.0) -and $cy -le ($ly + $lh + 3.0)) { return $true }
    }
    return $false
}

function Get-UiaSnapshotGeometry {
    param($Snapshot)
    $spec = $script:UiaGateSpec
    $win = $Snapshot.windowRect
    $tolerance = [double]$spec.heightTolerance
    $visible = @(Get-UiaVisibleElements -Snapshot $Snapshot)
    $violations = New-Object System.Collections.ArrayList
    $overflow = New-Object System.Collections.ArrayList
    $exceptionCounts = [ordered]@{}
    $byType = [ordered]@{}
    $standardControls = 0
    $standardByType = [ordered]@{ Button = 0; Edit = 0; ComboBox = 0 }
    $checkedControls = 0
    $scrollbarComponentsExcluded = 0

    foreach ($e in $visible) {
        $ct = [string]$e.ct
        if (-not $byType.Contains($ct)) { $byType[$ct] = 0 }
        $byType[$ct] = [int]$byType[$ct] + 1
    }

    foreach ($e in $visible) {
        $ct = [string]$e.ct
        $w = [double]$e.w; $h = [double]$e.h
        if ($ct -in @('Button', 'Edit', 'ComboBox')) {
            $checkedControls++
            $isStandard = Test-UiaApprox -Value $h -Target ([double]$spec.standardHeight) -Tolerance $tolerance
            $exceptionReason = $null
            if (-not $isStandard -and $ct -eq 'Button') {
                if (([string]$e.name -in $spec.titleBarNames) -and (Test-UiaApprox $w $spec.titleBarWidth $tolerance) -and (Test-UiaApprox $h $spec.titleBarHeight $tolerance)) {
                    $exceptionReason = 'titlebar-40x28'
                } elseif (([string]$e.aid -in $spec.cardAids) -and (Test-UiaApprox $w $spec.cardWidth $tolerance) -and (Test-UiaApprox $h $spec.cardHeight $tolerance)) {
                    $exceptionReason = 'card-60x32'
                } elseif ($w -lt [double]$spec.scrollbarMaxWidth) {
                    $exceptionReason = 'scrollbar-narrow'
                }
            }
            if (-not $isStandard -and -not $exceptionReason -and $ct -eq 'Edit') {
                if (($h -ge ([double]$spec.multilineMinHeight - $tolerance)) -and ($h -le ([double]$spec.multilineMaxHeight + $tolerance)) -and (Test-UiaEditInTranslationList -Element $e -Snapshot $Snapshot -Spec $spec -WindowRect $win)) {
                    $exceptionReason = 'translation-multiline-36-96'
                }
            }
            if ($isStandard) {
                $standardControls++
                $standardByType[$ct] = [int]$standardByType[$ct] + 1
            } elseif ($exceptionReason) {
                if (-not $exceptionCounts.Contains($exceptionReason)) { $exceptionCounts[$exceptionReason] = 0 }
                $exceptionCounts[$exceptionReason] = [int]$exceptionCounts[$exceptionReason] + 1
            } else {
                [void]$violations.Add([ordered]@{
                    ct = $ct; name = [string]$e.name; aid = [string]$e.aid; cls = [string]$e.cls
                    x = [math]::Round([double]$e.x, 2); y = [math]::Round([double]$e.y, 2)
                    w = [math]::Round($w, 2); h = [math]::Round($h, 2)
                    reason = ("height {0}px != {1}px; not an allowed exception" -f ([math]::Round($h, 2)), [double]$spec.standardHeight)
                })
            }
        }
        # 无横向溢出：在屏非滚动条控件必须完全位于窗口左右边界内（右边界容差 +2px）。
        if (Test-UiaIsScrollbarLike -Element $e -WindowRect $win) {
            $scrollbarComponentsExcluded++
            continue
        }
        $left = [double]$e.x; $right = $left + [double]$e.w
        if (($left -lt ([double]$win.left - 0.01)) -or ($right -gt ([double]$win.right + [double]$spec.overflowTolerance))) {
            [void]$overflow.Add([ordered]@{
                ct = $ct; name = [string]$e.name; aid = [string]$e.aid; cls = [string]$e.cls
                x = [math]::Round($left, 2); y = [math]::Round([double]$e.y, 2)
                w = [math]::Round([double]$e.w, 2); h = [math]::Round([double]$e.h, 2)
                right = [math]::Round($right, 2); windowLeft = [double]$win.left; windowRight = [double]$win.right
            })
        }
    }
    $ok = ($violations.Count -eq 0) -and ($overflow.Count -eq 0)
    return [ordered]@{
        ok = $ok
        spec = [ordered]@{
            standardHeight = [double]$spec.standardHeight; heightTolerance = $tolerance
            overflowTolerance = [double]$spec.overflowTolerance
            exceptions = @('titlebar-40x28 (折叠到任务栏/放大或还原窗口/关闭窗口)', 'card-60x32 (CardMoreButton/CardFavoriteButton/CardHideButton)', 'scrollbar-narrow (Button w<15; scrollbar paging/thumbs)', 'translation-multiline-36-96 (Edit only on page 1 translation list)')
        }
        visibleCount = $visible.Count
        byType = $byType
        checkedControls = $checkedControls
        standardControls = $standardControls
        standardByType = $standardByType
        exceptionCounts = $exceptionCounts
        violations = @($violations.ToArray())
        overflow = @($overflow.ToArray())
        scrollbarComponentsExcluded = $scrollbarComponentsExcluded
    }
}

function Get-UiaControlStats {
    param($Snapshot, $Geometry)
    $win = $Snapshot.windowRect
    $spec = $script:UiaGateSpec
    $visible = @(Get-UiaVisibleElements -Snapshot $Snapshot)
    $interactive = @(Get-UiaInteractiveElements -VisibleElements $visible -WindowRect $win)
    $pane = New-Object System.Collections.ArrayList
    $nonNav = New-Object System.Collections.ArrayList
    $nonNavByType = [ordered]@{}
    $paneByType = [ordered]@{}
    foreach ($e in $interactive) {
        $ct = [string]$e.ct
        if (Test-UiaIsSectionPaneZone -Element $e -WindowRect $win) {
            [void]$pane.Add($e)
            if (-not $paneByType.Contains($ct)) { $paneByType[$ct] = 0 }
            $paneByType[$ct] = [int]$paneByType[$ct] + 1
        }
        if (-not (Test-UiaIsSidebarZone -Element $e -WindowRect $win)) {
            [void]$nonNav.Add($e)
            if (-not $nonNavByType.Contains($ct)) { $nonNavByType[$ct] = 0 }
            $nonNavByType[$ct] = [int]$nonNavByType[$ct] + 1
        }
    }
    $paneAll = @($visible | Where-Object { Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win })
    return [ordered]@{
        visibleCount = $visible.Count
        paneVisibleCount = $paneAll.Count
        interactiveCount = $interactive.Count
        nonNavInteractiveCount = $nonNav.Count
        paneInteractiveCount = $pane.Count
        nonNavByType = $nonNavByType
        paneByType = $paneByType
    }
}

function Get-UiaTextIndex {
    param($Snapshot)
    # 只索引在屏元素的 UIA Name；Edit 的 Name 是 AutomationProperties.Name（如“本地服务端口”）。
    $parts = New-Object System.Collections.ArrayList
    foreach ($e in @(Get-UiaVisibleElements -Snapshot $Snapshot)) {
        if ($e.name) { [void]$parts.Add([string]$e.name) }
    }
    return [ordered]@{ joined = ($parts.ToArray() -join "`n"); parts = @($parts.ToArray()) }
}

function Test-UiaTextGroup {
    param($TextIndex, $Group)
    foreach ($needle in @($Group)) {
        if ($TextIndex.joined.IndexOf([string]$needle, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
    }
    return $false
}

function ConvertTo-UiaNormalizedText {
    param([string]$Text)
    # 仅移除空白并统一中英文括号；UIA Name 与可见 Text 可能一个带空格、一个不带，需要同口径检查旧文案。
    if ($null -eq $Text) { return '' }
    return (($Text -replace '\s+', '') -replace '（', '(' -replace '）', ')').ToLowerInvariant()
}

function Find-UiaForbiddenTexts {
    param($VisibleElements, $Needles)
    $hits = New-Object System.Collections.ArrayList
    foreach ($needle in @($Needles)) {
        $normNeedle = ConvertTo-UiaNormalizedText ([string]$needle)
        if (-not $normNeedle) { continue }
        foreach ($e in @($VisibleElements)) {
            $name = [string]$e.name
            if (-not $name) { continue }
            if ((ConvertTo-UiaNormalizedText $name).IndexOf($normNeedle, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
                [void]$hits.Add([string]$needle)
                break
            }
        }
    }
    return @($hits.ToArray())
}

function Test-UiaPageGate {
    param(
        $Snapshot, $Geometry, [int]$PageNumber, $Spec, [string]$VersionText = '', [string]$ExpectedDataDir = ''
    )
    $checks = New-Object System.Collections.ArrayList
    $win = $Snapshot.windowRect
    $visible = @(Get-UiaVisibleElements -Snapshot $Snapshot)
    $text = Get-UiaTextIndex -Snapshot $Snapshot
    $stats = Get-UiaControlStats -Snapshot $Snapshot -Geometry $Geometry
    $byType = $Geometry.byType
    $groups = @()
    $controlMins = [ordered]@{}
    $minVisible = 0
    switch ($PageNumber) {
        0 {
            $groups = @(
                @('LIBRARY · 游戏库'), @('游戏库'), @('搜索游戏名或引擎'), @('＋ 添加游戏', '添加游戏')
            )
            $controlMins = [ordered]@{ Edit = 1; ComboBox = 1 }
        }
        1 {
            $groups = @(
                @('TRANSLATION · 翻译'), @('翻译中心'), @('提取文本'), @('开始翻译'),
                @('导入译文'), @('导出译文'),
                @('搜索原文或译文')
            )
            $controlMins = [ordered]@{ Edit = 1; ComboBox = 1 }
        }
        2 {
            $groups = @(
                @('GLOSSARY · 术语表'), @('术语表'), @('搜索术语原文或译文'), @('新增术语'), @('扫描名词'), @('本游戏术语'), @('通用术语')
            )
            $controlMins = [ordered]@{ Edit = 1 }
        }
        3 {
            $groups = @(
                @('TOOLBOX · 工具箱'), @('工具箱'), @('外部文件'), @('存档修改'), @('pck 工具'),
                @('Unity 汉化包'), @('译文清洗'), @('原生内存'), @('应用清洗'), @('重新扫描'), @('恢复备份')
            )
            $controlMins = [ordered]@{ Button = 6 }
        }
        4 {
            $minVisible = [int]$Spec.settingsMinVisible
            $groups = @(
                @('SETTINGS · 设置'), @('设置'), @('翻译引擎、运行参数、数据与备份、外观字体、本地服务。'),
                @('翻译引擎'), @('运行参数'), @('数据与备份'), @('外观与字体'), @('本地服务'),
                @('API Key'), @('接口地址（Base URL）'), @('测试连接'), @('获取模型'), @('检查主备连通性')
            )
            $controlMins = [ordered]@{ ComboBox = 1; Edit = 6; Button = 5; CheckBox = 2 }
        }
        5 {
            $minVisible = [int]$Spec.updateMinVisible
            $groups = @(
                @('UPDATE · ABOUT'), @('更新与关于'),
                @('GTBox 是一个本地优先的游戏翻译与运行时运行工作台'),
                @('WE WORK · 我们怎么做'), @('KNOWN LIMITS · 已知边界'), @('ROLLBACK · 恢复上次版本'),
                @('恢复上次版本'), @('检查更新'), @('CURRENT BUILD · 当前版本'),
                @('打开数据目录'), @('复制诊断信息'), @('GitHub 仓库'), @('问题反馈'),
                @('更新源（留空 = 用 GitHub 官方清单）')
            )
            if ($VersionText) { $groups += , @("v$VersionText", "1.$($VersionText.Substring(2))") }
            $controlMins = [ordered]@{ Button = 6; Edit = 1; CheckBox = 1 }
        }
        default { throw "unsupported page $PageNumber" }
    }
    $missing = New-Object System.Collections.ArrayList
    foreach ($g in $groups) {
        if (-not (Test-UiaTextGroup -TextIndex $text -Group $g)) { [void]$missing.Add((@($g) -join ' / ')) }
    }
    [void]$checks.Add((New-UiaCheck -Id 'key-texts' -Ok ($missing.Count -eq 0) -Detail $(if ($missing.Count -eq 0) { "all $($groups.Count) key text groups present" } else { 'missing: ' + ($missing -join '; ') })))
    if ($PageNumber -eq 1) {
        # 旧导出格式快捷入口/独立导入导出按钮必须消失；新统一按钮的可见名称已由上方必需文本检查。
        $legacyEntries = @($Spec.translationForbiddenEntries)
        $legacyEntryHits = @(Find-UiaForbiddenTexts -VisibleElements $visible -Needles $legacyEntries)
        [void]$checks.Add((New-UiaCheck -Id 'legacy-export-entries-absent' -Ok ($legacyEntryHits.Count -eq 0) -Detail $(if ($legacyEntryHits.Count -eq 0) { "no legacy export/import-format entries among $($legacyEntries.Count) forbidden groups" } else { 'legacy visible entries still present: ' + ($legacyEntryHits -join '; ') })))
        $legacyFlow = @($Spec.translationForbiddenFlow)
        $legacyFlowHits = @(Find-UiaForbiddenTexts -VisibleElements $visible -Needles $legacyFlow)
        [void]$checks.Add((New-UiaCheck -Id 'legacy-steps-and-translate-export-absent' -Ok ($legacyFlowHits.Count -eq 0) -Detail $(if ($legacyFlowHits.Count -eq 0) { "no 01-04 pipeline / translate-and-export JSON among $($legacyFlow.Count) forbidden groups" } else { 'legacy pipeline/translate-export still present: ' + ($legacyFlowHits -join '; ') })))
    }
    $missingCtl = New-Object System.Collections.ArrayList
    foreach ($key in $controlMins.Keys) {
        $have = 0
        if ($byType.Contains($key)) { $have = [int]$byType[$key] }
        if ($have -lt [int]$controlMins[$key]) { [void]$missingCtl.Add("$key=$have<$($controlMins[$key])") }
    }
    [void]$checks.Add((New-UiaCheck -Id 'control-minimums' -Ok ($missingCtl.Count -eq 0) -Detail $(if ($missingCtl.Count -eq 0) { 'control type minimums satisfied' } else { $missingCtl -join '; ' })))
    if ($minVisible -gt 0) {
        [void]$checks.Add((New-UiaCheck -Id 'visible-count' -Ok ($visible.Count -ge $minVisible) -Detail ("visible UIA elements {0} (min {1})" -f $visible.Count, $minVisible)))
    }
    # 页面专属的结构化断言
    if ($PageNumber -eq 0) {
        $more = @($Snapshot.elements | Where-Object { [string]$_.aid -eq 'CardMoreButton' -and -not [bool]$_.offscreen })
        if ($more.Count -gt 0) {
            $fav = @($Snapshot.elements | Where-Object { [string]$_.aid -eq 'CardFavoriteButton' -and -not [bool]$_.offscreen }).Count
            $hide = @($Snapshot.elements | Where-Object { [string]$_.aid -eq 'CardHideButton' -and -not [bool]$_.offscreen }).Count
            $okCards = ($more.Count -gt 0 -and $more.Count -eq $fav -and $fav -eq $hide)
            [void]$checks.Add((New-UiaCheck -Id 'library-card-buttons' -Ok $okCards -Detail ("cards: more={0}, favorite={1}, hide={2}" -f $more.Count, $fav, $hide)))
            $textOk = (Test-UiaTextGroup $text @('注入运行')) -and (Test-UiaTextGroup $text @('开始翻译'))
            [void]$checks.Add((New-UiaCheck -Id 'library-card-actions' -Ok $textOk -Detail '注入运行 / 开始翻译 actions visible on library cards'))
        } else {
            $emptyOk = (Test-UiaTextGroup $text @('还没有游戏', '暂无游戏', '拖入游戏文件夹', '空库'))
            [void]$checks.Add((New-UiaCheck -Id 'library-empty-or-cards' -Ok $emptyOk -Detail 'no cards; empty-state text must be visible'))
        }
        [void]$checks.Add((New-UiaCheck -Id 'library-search-and-add' -Ok (((Test-UiaTextGroup $text @('搜索游戏名或引擎'))) -and (Test-UiaTextGroup $text @('＋ 添加游戏', '添加游戏'))) -Detail 'search box + add-game button visible'))
    }
    if ($PageNumber -eq 1) {
        $listRows = @($Snapshot.elements | Where-Object { [string]$_.ct -eq 'ListItem' -and [double]$_.x -ge ([double]$win.left + 240) -and [double]$_.w -ge 300 -and [double]$_.w -le 900 -and [double]$_.h -ge 36 }).Count
        [void]$checks.Add((New-UiaCheck -Id 'translation-list-rows' -Ok ($listRows -gt 0) -Detail ("visible translation list rows: {0}" -f $listRows)))
        $ml = @($visible | Where-Object { [string]$_.ct -eq 'Edit' -and [double]$_.h -gt 36.6 -and [double]$_.h -le 96.6 -and (Test-UiaEditInTranslationList -Element $_ -Snapshot $Snapshot -Spec $Spec -WindowRect $win) })
        [void]$checks.Add((New-UiaCheck -Id 'translation-multiline-exception-exercised' -Ok ($ml.Count -ge 1) -Detail ("translation-list multi-line Edits: {0}; heights={1}" -f $ml.Count, ((@($ml | ForEach-Object { [math]::Round([double]$_.h, 0) }) | Sort-Object -Unique) -join ','))))
        $searchEdit = @($visible | Where-Object { [string]$_.ct -eq 'Edit' -and [string]$_.name -eq '搜索原文或译文' -and (Test-UiaApprox ([double]$_.h) 36 ([double]$Spec.heightTolerance)) })
        [void]$checks.Add((New-UiaCheck -Id 'translation-search-edit' -Ok ($searchEdit.Count -eq 1) -Detail ("search Edit named 搜索原文或译文 at 36px: {0}" -f $searchEdit.Count)))
    }
    if ($PageNumber -eq 2) {
        $searchEdit = @($visible | Where-Object { [string]$_.ct -eq 'Edit' -and [string]$_.name -eq '搜索术语原文或译文' })
        [void]$checks.Add((New-UiaCheck -Id 'glossary-search-edit' -Ok ($searchEdit.Count -eq 1) -Detail ("search Edit named 搜索术语原文或译文: {0}" -f $searchEdit.Count)))
    }
    if ($PageNumber -eq 3) {
        $distinctTabs = 0
        foreach ($tab in @('外部文件', '存档修改', 'pck 工具', 'Unity 汉化包', '译文清洗', '原生内存')) {
            $hit = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and [string]$_.name -like "*$tab*" }).Count
            if ($hit -ge 1) { $distinctTabs++ }
        }
        [void]$checks.Add((New-UiaCheck -Id 'toolbox-tabs' -Ok ($distinctTabs -eq 6) -Detail ("visible toolbox tab buttons: {0}/6" -f $distinctTabs)))
    }
    if ($PageNumber -eq 4) {
        $sectionBtns = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and ([string]$_.name -in @('翻译引擎', '运行参数', '数据与备份', '外观与字体', '本地服务')) -and [double]$_.x -lt ([double]$win.left + 400) -and [double]$_.y -gt ([double]$win.top + 160) })
        $enabledSections = @($sectionBtns | Where-Object { [bool]$_.enabled })
        [void]$checks.Add((New-UiaCheck -Id 'settings-five-section-buttons' -Ok ($sectionBtns.Count -eq 5 -and $enabledSections.Count -eq 5) -Detail ("left section buttons: {0}, enabled: {1}" -f $sectionBtns.Count, $enabledSections.Count)))
        $combos = @($visible | Where-Object { [string]$_.ct -eq 'ComboBox' -and (Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win) })
        $edits = @($visible | Where-Object { [string]$_.ct -eq 'Edit' -and (Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win) })
        $btns = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and (Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win) -and [double]$_.w -ge 15 })
        $defaultOk = ($combos.Count -ge 1) -and ($edits.Count -ge 8) -and ($btns.Count -ge 5)
        [void]$checks.Add((New-UiaCheck -Id 'settings-default-engine-rendered' -Ok $defaultOk -Detail ("pane default section: combo={0}, edit={1}, button={2}; expected combo>=1 edit>=8 button>=5" -f $combos.Count, $edits.Count, $btns.Count)))
        $visibleAndStats = New-UiaCheck -Id 'settings-visible-elements' -Ok ($visible.Count -ge [int]$Spec.settingsMinVisible) -Detail ("visible UIA elements {0} (min {1}); pane interactive={2}" -f $visible.Count, [int]$Spec.settingsMinVisible, $stats.paneInteractiveCount)
        [void]$checks.Add($visibleAndStats)
    }
    if ($PageNumber -eq 5) {
        $needBtns = @('恢复上次版本', '检查更新')
        $missBtn = @()
        foreach ($bn in $needBtns) {
            $n = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and [string]$_.name -eq $bn }).Count
            if ($n -lt 1) { $missBtn += $bn }
        }
        [void]$checks.Add((New-UiaCheck -Id 'update-about-buttons' -Ok ($missBtn.Count -eq 0) -Detail $(if ($missBtn.Count -eq 0) { '恢复上次版本 + 检查更新 visible' } else { 'missing buttons: ' + ($missBtn -join ', ') })))
        $verOk = $false
        if ($VersionText) { $verOk = Test-UiaTextGroup $text @("v$VersionText") }
        [void]$checks.Add((New-UiaCheck -Id 'update-about-version' -Ok $verOk -Detail ("version label v{0} visible: {1}" -f $VersionText, $verOk)))
    }
    $ok = $true
    foreach ($c in $checks) { if (-not $c.ok) { $ok = $false } }
    return [ordered]@{ ok = $ok; checks = @($checks.ToArray()); stats = $stats }
}

function Test-UiaSectionGate {
    param(
        $Snapshot, $Geometry, [int]$Index, [bool]$Invoked, $Spec, [string]$ExpectedDataDir = ''
    )
    $checks = New-Object System.Collections.ArrayList
    $win = $Snapshot.windowRect
    if ($Index -lt 0 -or $Index -ge $Spec.sections.Count) { throw "bad section index $Index" }
    $rule = $Spec.sections[$Index]
    $visible = @(Get-UiaVisibleElements -Snapshot $Snapshot)
    $text = Get-UiaTextIndex -Snapshot $Snapshot
    $stats = Get-UiaControlStats -Snapshot $Snapshot -Geometry $Geometry
    [void]$checks.Add((New-UiaCheck -Id 'invoked' -Ok $Invoked -Detail ("real UIA InvokePattern on left button «{0}»" -f $rule.name)))
    [void]$checks.Add((New-UiaCheck -Id 'non-nav-ops' -Ok ($stats.nonNavInteractiveCount -ge [int]$rule.nonNavMinOps) -Detail ("in-window interactive controls excluding global sidebar={0} (min {1}; includes 3 titlebar buttons and 5 left settings-section buttons)" -f $stats.nonNavInteractiveCount, [int]$rule.nonNavMinOps)))
    [void]$checks.Add((New-UiaCheck -Id 'pane-ops' -Ok ($stats.paneInteractiveCount -ge [int]$rule.paneMinOps) -Detail ("settings content-pane interactive controls={0} (min {1}; excludes sidebar/titlebar)" -f $stats.paneInteractiveCount, [int]$rule.paneMinOps)))
    $missing = New-Object System.Collections.ArrayList
    foreach ($g in $rule.textGroups) {
        if (-not (Test-UiaTextGroup -TextIndex $text -Group $g)) { [void]$missing.Add((@($g) -join ' / ')) }
    }
    [void]$checks.Add((New-UiaCheck -Id 'section-texts' -Ok ($missing.Count -eq 0) -Detail $(if ($missing.Count -eq 0) { "all $($rule.textGroups.Count) section text groups present" } else { 'missing: ' + ($missing -join '; ') })))
    $missingCtl = New-Object System.Collections.ArrayList
    foreach ($key in $rule.controlMins.Keys) {
        $have = 0
        if ($stats.paneByType.Contains($key)) { $have = [int]$stats.paneByType[$key] }
        if ($have -lt [int]$rule.controlMins[$key]) { [void]$missingCtl.Add("$key=$have<$($rule.controlMins[$key])") }
    }
    [void]$checks.Add((New-UiaCheck -Id 'pane-control-mins' -Ok ($missingCtl.Count -eq 0) -Detail $(if ($missingCtl.Count -eq 0) { 'pane control minimums satisfied: ' + ((@($rule.controlMins.Keys | ForEach-Object { "{0}>={1}" -f $_, $rule.controlMins[$_] })) -join ', ') } else { $missingCtl -join '; ' })))

    if ($rule.key -eq 'engine') {
        $combos = @($visible | Where-Object { [string]$_.ct -eq 'ComboBox' -and (Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win) })
        $fb = Get-UiaEditByName -Elements $visible -Name '备用引擎回退链'
        $ok = ($combos.Count -ge 1) -and ($null -ne $fb)
        $dt = ("provider ComboBox={0}; fallback Edit present={1}; fallback value='{2}'" -f $combos.Count, ($null -ne $fb), $(if ($fb) { [string]$fb.value } else { '' }))
        [void]$checks.Add((New-UiaCheck -Id 'engine-default-fields' -Ok $ok -Detail $dt))
    } elseif ($rule.key -eq 'runtime') {
        $paneEdits = @($visible | Where-Object { [string]$_.ct -eq 'Edit' -and (Test-UiaIsSectionPaneZone -Element $_ -WindowRect $win) })
        $numeric = @($paneEdits | Where-Object { [string]$_.value -match '^[0-9]+$' }).Count
        $ok = ($paneEdits.Count -ge 10 -and $numeric -ge 6)
        [void]$checks.Add((New-UiaCheck -Id 'runtime-numeric-fields' -Ok $ok -Detail ("pane Edits={0}, numeric-valued>=6 observed={1}" -f $paneEdits.Count, $numeric)))
    } elseif ($rule.key -eq 'data') {
        $dir = Get-UiaEditByName -Elements $visible -Name '数据目录'
        $keep = Get-UiaEditByName -Elements $visible -Name '备份保留份数'
        $dirVal = if ($dir) { ([string]$dir.value).TrimEnd('\') } else { '' }
        $exp = ([string]$ExpectedDataDir).TrimEnd('\')
        $isoOk = ($null -ne $dir) -and ($dirVal.Equals($exp, [System.StringComparison]::OrdinalIgnoreCase))
        $keepOk = ($null -ne $keep) -and ([string]$keep.value -match '^[0-9]+$')
        [void]$checks.Add((New-UiaCheck -Id 'data-dir-isolated' -Ok $isoOk -Detail ("数据目录 Edit value='{0}' equals isolated temp copy='{1}': {2}" -f $dirVal, $exp, $isoOk)))
        [void]$checks.Add((New-UiaCheck -Id 'data-backup-retention-field' -Ok $keepOk -Detail ("备份保留份数 value='{0}'" -f $(if ($keep) { [string]$keep.value } else { '<missing>' }))))
    } elseif ($rule.key -eq 'appearance') {
        $font = Get-UiaEditByName -Elements $visible -Name '选中的字体文件'
        $size = Get-UiaEditByName -Elements $visible -Name '字体字号'
        $ok = ($null -ne $font) -and ($null -ne $size)
        [void]$checks.Add((New-UiaCheck -Id 'appearance-font-fields' -Ok $ok -Detail ("选中的字体文件={0}; 字体字号={1} (value='{2}')" -f ($null -ne $font), ($null -ne $size), $(if ($size) { [string]$size.value } else { '' }))))
    } elseif ($rule.key -eq 'server') {
        $port = Get-UiaEditByName -Elements $visible -Name '本地服务端口'
        $pv = if ($port) { [string]$port.value } else { '' }
        $num = 0; $isNum = [int]::TryParse($pv, [ref]$num)
        $ok = ($null -ne $port) -and $isNum -and ($num -ge 1024) -and ($num -le 65535)
        [void]$checks.Add((New-UiaCheck -Id 'server-port-field' -Ok $ok -Detail ("本地服务端口 value='{0}' in [1024,65535]: {1}" -f $pv, $ok)))
    }
    $ok = $true
    foreach ($c in $checks) { if (-not $c.ok) { $ok = $false } }
    return [ordered]@{ ok = $ok; checks = @($checks.ToArray()); stats = $stats }
}
